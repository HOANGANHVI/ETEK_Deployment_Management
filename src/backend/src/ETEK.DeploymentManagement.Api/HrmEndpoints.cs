using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Hrm;
using ETEK.DeploymentManagement.Infrastructure.Hrm;

namespace ETEK.DeploymentManagement.Api;

public sealed record HrmEmployeeInput(string? Id, string? Name);
public sealed record HrmProposeInput(IReadOnlyList<HrmEmployeeInput>? Employees);
public sealed record HrmDecisionInput(string? SysEmployeeId);

/// <summary>
/// HRM ↔ SYS employee links (D-026). Local app data only: nothing here calls SYS or HRM, and nothing writes to either.
/// Same access as the other reads (Department Head). Changes need the X-ETEK-UI header (not sendable cross-site) and are audited.
/// </summary>
public static class HrmEndpoints
{
    private const int MaxEmployees = 5000;
    private static string Actor(HttpContext c) => c.User.Identity?.Name ?? "anonymous-dev";

    public static void Map(RouteGroupBuilder reads)
    {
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
