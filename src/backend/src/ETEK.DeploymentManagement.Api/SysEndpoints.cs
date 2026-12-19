using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Security;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using Microsoft.AspNetCore.Mvc;

namespace ETEK.DeploymentManagement.Api;

/// <summary>
/// Read endpoints over the local SYS mirror + a guarded manual sync trigger. None of these writes to SYS.
///
/// ACCESS MODEL (D-008, D-014, D-015):
///  - Reads need an authenticated caller whose server-derived scope is the whole department (Department Head).
///    Team Lead / Employee are DENIED (403) because per-employee scoping of SYS project/solution data has no verified
///    mapping yet (D-008 BLOCKED); nothing in the request (query/body) can widen a caller's scope.
///  - Unauthenticated callers get 401, except in Development/Testing when Access:AllowAnonymousRead=true (D-015).
///    Program.cs refuses to start in Production with that flag on.
///  - The sync trigger needs header X-Admin-Key == Admin:ApiKey (never exposed to the browser) and is audit-logged.
/// Real authentication (SSO/OIDC) is BLOCKED on a provider; see AddAuthentication in Program.cs.
/// </summary>
public static class SysEndpoints
{
    public static bool AnonymousAllowed(IConfiguration c, IHostEnvironment env) =>
        c.GetValue<bool>("Access:AllowAnonymousRead") && (env.IsDevelopment() || env.IsEnvironment("Testing"));

    public static void MapSysEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");
        var reads = api.MapGroup("").AddEndpointFilter<DepartmentScopeFilter>();

        reads.MapGet("/source", async (ISysDataQueries queries, CancellationToken ct) => Results.Ok(await queries.GetSourceStatusAsync(ct)));
        reads.MapGet("/sync/runs", async (ISysDataQueries queries, int? limit, CancellationToken ct) => Results.Ok(await queries.GetRecentRunsAsync(limit ?? 50, ct)));

        api.MapPost("/sync/run", async (HttpContext ctx, IConfiguration c, ISysSyncService sync, IAuditLog audit, ILoggerFactory lf, string? dataset, CancellationToken ct) =>
        {
            var log = lf.CreateLogger("SyncEndpoint");
            var denied = Admin(ctx, c, out var denyCode);
            if (denied is not null) { await Audit(audit, log, "unauthenticated", "sync.denied", dataset ?? "all", denyCode, null, ct); return denied; }
            if (dataset is not null && !SysDatasets.All.Contains(dataset))
                return Results.BadRequest(new { error = "UnknownDataset", allowed = SysDatasets.All });

            var results = dataset is null ? await sync.SyncAllAsync("manual", ct) : [await sync.SyncDatasetAsync(dataset, "manual", ct)];
            await Audit(audit, log, "admin-key", "sync.manual", dataset ?? "all", "ok", string.Join(", ", results.Select(r => $"{r.Dataset}={r.Status}")), ct);
            return Results.Ok(results);
        });

        SysAccountEndpoints.Map(api, reads);
        HrmEndpoints.Map(reads);

        var sys = reads.MapGroup("/sys");
        sys.MapGet("/projects", async (ISysDataQueries queries, [FromQuery(Name = "q")] string? search, int? page, int? pageSize, string? sort, string? dir, string? status, string? state, CancellationToken ct) =>
            Results.Ok(await queries.ListProjectsAsync(search, page ?? 1, pageSize ?? 25, sort, dir, status, state, ct)));
        sys.MapGet("/projects/{id}", async (ISysDataQueries queries, string id, CancellationToken ct) =>
            await queries.GetProjectAsync(id, ct) is { } p ? Results.Ok(p) : Results.NotFound());
        sys.MapGet("/projects/{id}/members", async (ISysDataQueries queries, string id, CancellationToken ct) =>
            await queries.GetProjectMembersAsync(id, ct) is { } m ? Results.Ok(m) : Results.NotFound());
        sys.MapGet("/projects/{id}/plan", async (ISysDataQueries queries, string id, CancellationToken ct) =>
            await queries.GetProjectPlanAsync(id, ct) is { } p ? Results.Ok(p) : Results.NotFound());
        sys.MapGet("/solutions", async (ISysDataQueries queries, [FromQuery(Name = "q")] string? search, string? projectId, int? page, int? pageSize, string? sort, string? dir, string? status, string? state, CancellationToken ct) =>
            Results.Ok(await queries.ListSolutionsAsync(search, projectId, page ?? 1, pageSize ?? 25, sort, dir, status, state, ct)));
        sys.MapGet("/solutions/{id}", async (ISysDataQueries queries, string id, CancellationToken ct) =>
            await queries.GetSolutionAsync(id, ct) is { } s ? Results.Ok(s) : Results.NotFound());
        sys.MapGet("/customer-requirements/{id}", async (ISysDataQueries queries, string id, CancellationToken ct) =>
            await queries.GetRequirementAsync(id, ct) is { } r ? Results.Ok(r) : Results.NotFound());
        sys.MapGet("/plan-items", async (ISysDataQueries queries, [FromQuery(Name = "q")] string? search, string? state, string? projectId, string? assigneeId, int? page, int? pageSize, string? sort, string? dir, CancellationToken ct) =>
            Results.Ok(await queries.ListPlanItemsAsync(search, state, projectId, assigneeId, page ?? 1, pageSize ?? 25, sort, dir, ct)));
        sys.MapGet("/plan-assignees", async (ISysDataQueries queries, [FromQuery(Name = "q")] string? search, int? page, int? pageSize, string? dir, CancellationToken ct) =>
            Results.Ok(await queries.ListAssigneesAsync(search, page ?? 1, pageSize ?? 25, dir, ct)));
        sys.MapGet("/employees/summary", async (ISysDataQueries queries, CancellationToken ct) => Results.Ok(await queries.GetPeopleSummaryAsync(ct)));
        sys.MapGet("/plan-assignees/summary", async (ISysDataQueries queries, CancellationToken ct) => Results.Ok(await queries.GetAssigneeSummaryAsync(ct)));
        sys.MapGet("/employees", async (ISysDataQueries queries, [FromQuery(Name = "q")] string? search, int? page, int? pageSize, string? dir, bool? roster, CancellationToken ct) =>
            Results.Ok(await queries.ListEmployeesAsync(search, page ?? 1, pageSize ?? 25, dir, roster, ct)));
        sys.MapGet("/employees/{id}", async (ISysDataQueries queries, string id, CancellationToken ct) =>
            await queries.GetEmployeeAsync(id, ct) is { } e ? Results.Ok(e) : Results.NotFound());
        sys.MapGet("/customer-requirements", async (ISysDataQueries queries, [FromQuery(Name = "q")] string? search, int? page, int? pageSize, string? sort, string? dir, string? status, CancellationToken ct) =>
            Results.Ok(await queries.ListRequirementsAsync(search, page ?? 1, pageSize ?? 25, sort, dir, status, ct)));
        sys.MapGet("/workload", async (IWorkloadQueries q, int? weeksBack, int? weeksAhead, CancellationToken ct) =>
            Results.Ok(await q.GetOverviewAsync(weeksBack ?? 8, weeksAhead ?? 16, ct)));
        sys.MapGet("/workload/{accountId}", async (IWorkloadQueries q, string accountId, int? weeksBack, int? weeksAhead, CancellationToken ct) =>
            await q.GetAccountAsync(accountId, weeksBack ?? 8, weeksAhead ?? 16, ct) is { } d ? Results.Ok(d) : Results.NotFound());
        sys.MapGet("/summary", async (ISysDataQueries queries, CancellationToken ct) => Results.Ok(await queries.GetSummaryAsync(ct)));
        sys.MapGet("/report/one-page", async (OnePageReportBuilder report, int? year, string[] receive, CancellationToken ct) =>
            year is < 2000 or > 2100 ? Results.BadRequest(new { error = "Year" }) : Results.Ok(await report.BuildAsync(year, receive, ct)));
        sys.MapGet("/report/one-page.xlsx", async (OnePageReportBuilder report, int? year, string[] receive, CancellationToken ct) =>
        {
            if (year is < 2000 or > 2100) return Results.BadRequest(new { error = "Year" });
            var r = await report.BuildAsync(year, receive, ct);
            return Results.File(OnePageReportExcel.Write(r), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"One-Page-Report-{r.Year}-Tuan-{r.Week}.xlsx");
        });
    }

    private static async Task Audit(IAuditLog audit, ILogger log, string actor, string action, string target, string outcome, string? detail, CancellationToken ct)
    {
        try { await audit.RecordAsync(actor, action, target, outcome, detail, ct); }
        catch (Exception e) { log.LogError("Audit write failed: {Type}", e.GetType().Name); }   // never breaks the request, never logs secrets
    }

    internal static IResult? Admin(HttpContext ctx, IConfiguration c, out string code)
    {
        code = "403";
        var expected = c["Admin:ApiKey"];
        if (string.IsNullOrEmpty(expected))
            return Results.Problem(statusCode: 403, title: "Sync trigger disabled", detail: "Admin:ApiKey is not configured.");
        var given = ctx.Request.Headers["X-Admin-Key"].ToString();
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(given));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        if (CryptographicOperations.FixedTimeEquals(a, b)) return null;
        code = "401";
        return Results.Problem(statusCode: 401, title: "Invalid admin key");
    }
}

/// <summary>
/// Resolves the caller's scope on the server from authenticated claims only. Only Department scope may read SYS data for now.
/// </summary>
public sealed class DepartmentScopeFilter(IOrgDirectory org, IConfiguration cfg, IHostEnvironment env) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var user = ctx.HttpContext.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            var roleClaim = cfg["Auth:RoleClaim"] ?? "etek_role";
            var empClaim = cfg["Auth:EmployeeIdClaim"] ?? "etek_employee_id";
            var roles = user.FindAll(roleClaim).Concat(user.FindAll(ClaimTypes.Role)).Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
            var scope = await AccessScopeResolver.ResolveAsync(roles, user.FindFirst(empClaim)?.Value, org, ctx.HttpContext.RequestAborted);
            if (scope.Kind == ScopeKind.Department) return await next(ctx);
            return Results.Problem(statusCode: 403, title: "Forbidden",
                detail: scope.Reason ?? "Per-employee scoping of SYS project/solution data is not yet verified (D-008 BLOCKED); only Department Head may read.");
        }
        if (SysEndpoints.AnonymousAllowed(cfg, env)) return await next(ctx);   // D-015: dev only
        return Results.Problem(statusCode: 401, title: "Authentication required",
            detail: "Sign-in is required. No identity provider is configured yet (D-014 BLOCKED); Access:AllowAnonymousRead is for local Development only.");
    }
}
