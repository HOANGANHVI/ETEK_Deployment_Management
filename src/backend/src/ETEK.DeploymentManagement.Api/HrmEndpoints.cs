using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Hrm;
using ETEK.DeploymentManagement.Infrastructure.Hrm;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ETEK.DeploymentManagement.Api;

public sealed record HrmEmployeeInput(string? Id, string? Name);
public sealed record HrmProposeInput(IReadOnlyList<HrmEmployeeInput>? Employees);
public sealed record HrmDecisionInput(string? SysEmployeeId);
public sealed record HrmTokenInput(string? Token)
{
    public override string ToString() => "HrmTokenInput";   // never prints the token
}

/// <summary>
/// HRM ↔ SYS employee links (D-026). Local app data only: nothing here calls SYS or HRM, and nothing writes to either.
/// Same access as the other reads (Department Head). Changes need the X-ETEK-UI header (not sendable cross-site) and are audited.
/// </summary>
public static class HrmEndpoints
{
    private const int MaxEmployees = 5000;
    private static string Actor(HttpContext c) => c.User.Identity?.Name ?? "anonymous-dev";

    private static async Task<IResult> Detail(Func<Task<HrmDetail>> read)
    {
        try { return Results.Ok(await read()); }
        catch (HrmFetchException e) { return Results.Json(new { error = e.Error.ToString() }, statusCode: e.Error == HrmFetchError.NotConfigured ? StatusCodes.Status409Conflict : StatusCodes.Status502BadGateway); }
    }

    public static void Map(RouteGroupBuilder reads)
    {
        reads.MapGet("/hrm/token", async (HrmEmployeeClient hrm, CancellationToken ct) => Results.Ok(await hrm.StatusAsync(ct)));
        reads.MapPut("/hrm/token", async (HttpContext ctx, HrmTokenInput input, HrmEmployeeClient hrm, IAuditLog audit, CancellationToken ct) =>
        {
            if (!ctx.Request.Headers.ContainsKey(SysAccountEndpoints.UiHeader)) return Results.BadRequest(new { error = "MissingHeader" });
            if (HrmEmployeeClient.Normalize(input.Token) is null) return Results.BadRequest(new { error = "InvalidToken" });
            try { await hrm.SaveTokenAsync(input.Token!, ct); }
            catch (InvalidOperationException) { return Results.Json(new { error = "CannotStore" }, statusCode: StatusCodes.Status409Conflict); }
            await audit.RecordAsync(Actor(ctx), "hrm.token.save", "hrm", "ok", null, ct);   // the value is never recorded
            return Results.Ok(await hrm.StatusAsync(ct));
        });

        reads.MapGet("/hrm/tasks/summary", async (HrmTaskService tasks, CancellationToken ct) => Results.Ok(await tasks.SummaryAsync(ct)));
        reads.MapGet("/hrm/tasks", async (string? sysEmployeeId, HrmTaskService tasks, CancellationToken ct) =>
            string.IsNullOrWhiteSpace(sysEmployeeId) ? Results.BadRequest(new { error = "SysEmployeeIdRequired" }) : Results.Ok(await tasks.ForEmployeeAsync(sysEmployeeId.Trim(), ct)));
        // Reads HRM tasks (GET only, bounded pages, no retry). A refused token stops at once. Nothing is written to HRM or SYS.
        reads.MapPost("/hrm/tasks/import", async (HttpContext ctx, HrmTaskService tasks, IAuditLog audit, CancellationToken ct) =>
        {
            if (!ctx.Request.Headers.ContainsKey(SysAccountEndpoints.UiHeader)) return Results.BadRequest(new { error = "MissingHeader" });
            try
            {
                var r = await tasks.ImportAsync(ct);
                await audit.RecordAsync(Actor(ctx), "hrm.tasks.import", "hrm", r.StoppedBy is null ? "ok" : "partial", $"pages={r.Pages}, fetched={r.Fetched}, added={r.Added}, updated={r.Updated}, stoppedBy={r.StoppedBy}", ct);
                return r.StoppedBy is "TokenRejected" or "NotConfigured"
                    ? Results.Json(new { error = r.StoppedBy, result = r }, statusCode: r.StoppedBy == "NotConfigured" ? StatusCodes.Status409Conflict : StatusCodes.Status502BadGateway)
                    : Results.Ok(r);
            }
            catch (HrmFetchException e)
            {
                await audit.RecordAsync(Actor(ctx), "hrm.tasks.import", "hrm", "failed", e.Error.ToString(), ct);
                return Results.Json(new { error = e.Error.ToString() }, statusCode: e.Error == HrmFetchError.NotConfigured ? StatusCodes.Status409Conflict : StatusCodes.Status502BadGateway);
            }
        });

        // Content of one task / meeting, read live from HRM (one GET, nothing stored). Only items already in the local mirror can be opened.
        reads.MapGet("/hrm/tasks/{id}/detail", async (string id, AppDbContext db, HrmEmployeeClient hrm, CancellationToken ct) =>
            await db.HrmTasks.AsNoTracking().AnyAsync(t => t.HrmTaskId == id, ct) ? await Detail(() => hrm.GetTaskDetailAsync(id, ct)) : Results.NotFound());
        reads.MapGet("/hrm/meetings/{id}/detail", async (string id, AppDbContext db, HrmEmployeeClient hrm, CancellationToken ct) =>
            await db.HrmMeetings.AsNoTracking().AnyAsync(m => m.HrmMeetingId == id, ct) ? await Detail(() => hrm.GetMeetingDetailAsync(id, ct)) : Results.NotFound());

        // Reads the tasks of every HRM group the account is in (GET only, bounded, no retry; chat messages are never requested).
        reads.MapPost("/hrm/workspaces/import", async (HttpContext ctx, HrmWorkspaceService workspaces, IAuditLog audit, CancellationToken ct) =>
        {
            if (!ctx.Request.Headers.ContainsKey(SysAccountEndpoints.UiHeader)) return Results.BadRequest(new { error = "MissingHeader" });
            var r = await workspaces.ImportAsync(ct);
            await audit.RecordAsync(Actor(ctx), "hrm.workspaces.import", "hrm", r.StoppedBy is null ? "ok" : "partial", $"workspaces={r.Workspaces}, withTasks={r.WithTasks}, skipped={r.Skipped}, pages={r.Pages}, fetched={r.Fetched}, added={r.Added}, updated={r.Updated}, stoppedBy={r.StoppedBy}", ct);
            return r.StoppedBy is "TokenRejected" or "NotConfigured"
                ? Results.Json(new { error = r.StoppedBy, result = r }, statusCode: r.StoppedBy == "NotConfigured" ? StatusCodes.Status409Conflict : StatusCodes.Status502BadGateway)
                : Results.Ok(r);
        });

        reads.MapGet("/hrm/meetings/summary", async (HrmMeetingService meetings, CancellationToken ct) => Results.Ok(await meetings.SummaryAsync(ct)));
        reads.MapGet("/hrm/meetings", async (string? sysEmployeeId, HrmMeetingService meetings, CancellationToken ct) =>
            string.IsNullOrWhiteSpace(sysEmployeeId) ? Results.BadRequest(new { error = "SysEmployeeIdRequired" }) : Results.Ok(await meetings.ForEmployeeAsync(sysEmployeeId.Trim(), ct)));
        // Reads HRM meetings (GET only, bounded pages, no retry). A refused token stops at once. Nothing is written to HRM or SYS.
        reads.MapPost("/hrm/meetings/import", async (HttpContext ctx, HrmMeetingService meetings, IAuditLog audit, CancellationToken ct) =>
        {
            if (!ctx.Request.Headers.ContainsKey(SysAccountEndpoints.UiHeader)) return Results.BadRequest(new { error = "MissingHeader" });
            try
            {
                var r = await meetings.ImportAsync(ct);
                await audit.RecordAsync(Actor(ctx), "hrm.meetings.import", "hrm", r.StoppedBy is null ? "ok" : "partial", $"pages={r.Pages}, fetched={r.Fetched}, added={r.Added}, updated={r.Updated}, stoppedBy={r.StoppedBy}", ct);
                return r.StoppedBy is "TokenRejected" or "NotConfigured"
                    ? Results.Json(new { error = r.StoppedBy, result = r }, statusCode: r.StoppedBy == "NotConfigured" ? StatusCodes.Status409Conflict : StatusCodes.Status502BadGateway)
                    : Results.Ok(r);
            }
            catch (HrmFetchException e)
            {
                await audit.RecordAsync(Actor(ctx), "hrm.meetings.import", "hrm", "failed", e.Error.ToString(), ct);
                return Results.Json(new { error = e.Error.ToString() }, statusCode: e.Error == HrmFetchError.NotConfigured ? StatusCodes.Status409Conflict : StatusCodes.Status502BadGateway);
            }
        });

        var g = reads.MapGroup("/hrm/employee-links");
        g.MapGet("", async (HrmEmployeeLinkService svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)));

        g.MapPost("/propose", async (HttpContext ctx, HrmProposeInput input, HrmEmployeeLinkService svc, IAuditLog audit, CancellationToken ct) =>
        {
            if (!ctx.Request.Headers.ContainsKey(SysAccountEndpoints.UiHeader)) return Results.BadRequest(new { error = "MissingHeader" });
            var list = input.Employees ?? [];
            if (list.Count == 0 || list.Count > MaxEmployees) return Results.BadRequest(new { error = "EmployeesRequired", max = MaxEmployees });
            var summary = await svc.ProposeAsync(list.Where(e => !string.IsNullOrWhiteSpace(e.Id)).Select(e => new PersonRef(e.Id!.Trim(), e.Name)).ToList(), ct);
            await audit.RecordAsync(Actor(ctx), "hrm.links.propose", "hrm", "ok", $"received={list.Count}, proposed={summary.Proposed}, ambiguous={summary.Ambiguous}, unmatched={summary.Unmatched}", ct);
            return Results.Ok(summary);
        });

        // Reads the HRM employee list (GET only, no retry) and proposes links. A rejected token stops at once; nothing is written to HRM or SYS.
        g.MapPost("/import-from-hrm", async (HttpContext ctx, HrmEmployeeClient hrm, HrmEmployeeLinkService svc, IAuditLog audit, CancellationToken ct) =>
        {
            if (!ctx.Request.Headers.ContainsKey(SysAccountEndpoints.UiHeader)) return Results.BadRequest(new { error = "MissingHeader" });
            try
            {
                var people = await hrm.GetEmployeesAsync(ct);
                if (people.Count == 0) return Results.UnprocessableEntity(new { error = "EmptyHrmList" });
                var summary = await svc.ProposeAsync(people.Take(MaxEmployees).ToList(), ct);
                await audit.RecordAsync(Actor(ctx), "hrm.links.import", "hrm", "ok", $"received={people.Count}, proposed={summary.Proposed}, ambiguous={summary.Ambiguous}, unmatched={summary.Unmatched}", ct);
                return Results.Ok(summary);
            }
            catch (HrmFetchException e)
            {
                await audit.RecordAsync(Actor(ctx), "hrm.links.import", "hrm", "failed", e.Error.ToString(), ct);
                var status = e.Error == HrmFetchError.NotConfigured ? StatusCodes.Status409Conflict : StatusCodes.Status502BadGateway;
                return Results.Json(new { error = e.Error.ToString() }, statusCode: status);
            }
        });

        g.MapPost("/{hrmId}/approve", (HttpContext ctx, string hrmId, HrmDecisionInput? input, HrmEmployeeLinkService svc, IAuditLog audit, CancellationToken ct) =>
            Decide(ctx, hrmId, true, input?.SysEmployeeId, svc, audit, ct));
        g.MapPost("/{hrmId}/reject", (HttpContext ctx, string hrmId, HrmEmployeeLinkService svc, IAuditLog audit, CancellationToken ct) =>
            Decide(ctx, hrmId, false, null, svc, audit, ct));
    }

    private static async Task<IResult> Decide(HttpContext ctx, string hrmId, bool approve, string? sysId, HrmEmployeeLinkService svc, IAuditLog audit, CancellationToken ct)
    {
        if (!ctx.Request.Headers.ContainsKey(SysAccountEndpoints.UiHeader)) return Results.BadRequest(new { error = "MissingHeader" });
        try
        {
            if (await svc.DecideAsync(hrmId, approve, sysId, Actor(ctx), ct) is not { } row) return Results.NotFound();
            await audit.RecordAsync(Actor(ctx), approve ? "hrm.links.approve" : "hrm.links.reject", hrmId, "ok", row.SysEmployeeId, ct);
            return Results.Ok(row);
        }
        catch (ArgumentException e) { return Results.BadRequest(new { error = "InvalidSysEmployee", message = e.Message }); }
    }
}
