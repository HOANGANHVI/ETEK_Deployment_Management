using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Security;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;
using Xunit;
using static ETEK.DeploymentManagement.IntegrationTests.ScriptedClient;

namespace ETEK.DeploymentManagement.IntegrationTests;

// ---------------- scheduling (D-011) ----------------
public class SchedulerTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Never_run_datasets_are_due_in_dependency_order()
    {
        var due = SyncScheduler.Due(Now, new Dictionary<string, DateTime?>(), new SyncScheduleOptions { DailyAt = "" });
        Assert.Equal(["project", "solution", "customer_requirement", "yckh_funnel", "employee", "employee_group", "project_employee", "project_plan", "project_payment"], due);
    }

    [Fact]
    public void Default_interval_is_30_minutes()
    {
        var last = new Dictionary<string, DateTime?> { ["project"] = Now.AddMinutes(-29), ["solution"] = Now.AddMinutes(-30), ["customer_requirement"] = Now.AddMinutes(-5), ["yckh_funnel"] = Now.AddMinutes(-1), ["employee"] = Now.AddMinutes(-1), ["employee_group"] = Now.AddMinutes(-1), ["project_employee"] = Now.AddMinutes(-1), ["project_plan"] = Now.AddHours(-3), ["project_payment"] = Now.AddMinutes(-1) };
        Assert.Equal(["solution", "project_plan"], SyncScheduler.Due(Now, last, new SyncScheduleOptions { DailyAt = "" }));
    }

    [Fact]
    public void Each_dataset_can_have_its_own_interval()
    {
        var o = new SyncScheduleOptions { DailyAt = "", DatasetIntervalMinutes = { ["customer_requirement"] = 240, ["project"] = 5 } };
        var last = new Dictionary<string, DateTime?> { ["project"] = Now.AddMinutes(-6), ["solution"] = Now.AddMinutes(-6), ["customer_requirement"] = Now.AddMinutes(-100), ["yckh_funnel"] = Now.AddMinutes(-1), ["employee"] = Now.AddMinutes(-6), ["employee_group"] = Now.AddMinutes(-1), ["project_employee"] = Now.AddMinutes(-1), ["project_plan"] = Now.AddMinutes(-6), ["project_payment"] = Now.AddMinutes(-1) };
        Assert.Equal(["project"], SyncScheduler.Due(Now, last, o));
    }

    [Fact]
    public void A_failed_attempt_counts_as_an_attempt_so_it_is_not_retried_in_a_tight_loop()
    {
        // lastStarted is the START of the latest attempt regardless of outcome.
        var last = new Dictionary<string, DateTime?> { ["project"] = Now.AddMinutes(-1), ["solution"] = Now.AddMinutes(-1), ["customer_requirement"] = Now.AddMinutes(-1), ["yckh_funnel"] = Now.AddMinutes(-1), ["employee"] = Now.AddMinutes(-1), ["employee_group"] = Now.AddMinutes(-1), ["project_employee"] = Now.AddMinutes(-1), ["project_plan"] = Now.AddMinutes(-1), ["project_payment"] = Now.AddMinutes(-1) };
        Assert.Empty(SyncScheduler.Due(Now, last, new SyncScheduleOptions { DailyAt = "" }));
    }

    [Fact]
    public void Employee_groups_default_to_a_6_hour_interval_because_each_group_costs_one_read()
    {
        var o = new SyncScheduleOptions { DailyAt = "" };
        Assert.Equal(TimeSpan.FromHours(6), o.IntervalFor("employee_group"));
        var last = new Dictionary<string, DateTime?> { ["employee_group"] = Now.AddHours(-5) };
        Assert.DoesNotContain("employee_group", SyncScheduler.Due(Now, last, o));
        last["employee_group"] = Now.AddHours(-6);
        Assert.Contains("employee_group", SyncScheduler.Due(Now, last, o));
    }

    [Fact]
    public void Project_employees_default_to_a_2_hour_interval_because_each_project_costs_one_read()
    {
        var o = new SyncScheduleOptions { DailyAt = "" };
        Assert.Equal(TimeSpan.FromHours(2), o.IntervalFor("project_employee"));
        var last = new Dictionary<string, DateTime?> { ["project_employee"] = Now.AddMinutes(-119) };
        Assert.DoesNotContain("project_employee", SyncScheduler.Due(Now, last, o));
        last["project_employee"] = Now.AddHours(-2);
        Assert.Contains("project_employee", SyncScheduler.Due(Now, last, o));
    }

    [Fact]
    public void Interval_is_bound_from_configuration()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Sync:IntervalMinutes"] = "45", ["Sync:DatasetIntervalMinutes:solution"] = "10" }).Build();
        var o = cfg.GetSection("Sync").Get<SyncScheduleOptions>()!;
        Assert.Equal(TimeSpan.FromMinutes(45), o.IntervalFor("project"));
        Assert.Equal(TimeSpan.FromMinutes(10), o.IntervalFor("solution"));
    }
}

// ---------------- sync: overlap across instances, TotalItem completeness ----------------
[Collection("sync-serial")]
public class SyncGuardTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero));
    public void Dispose() => _db.Dispose();

    private SysSyncService Svc(ISysReadClient c) =>
        new(_db.NewContext(), c, _clock, Options.Create(Fake.Options()), NullLogger<SysSyncService>.Instance, Options.Create(new SyncScheduleOptions { DailyAt = "" }));

    [Fact]
    public async Task A_fresh_Running_row_from_another_instance_blocks_a_new_run_without_calling_SYS()
    {
        using (var c = _db.NewContext())
        { c.SyncRuns.Add(new SyncRun { Dataset = "project", Trigger = "schedule", Status = "Running", StartedAt = _clock.UtcNow.UtcDateTime.AddMinutes(-2) }); c.SaveChanges(); }
        var client = new ScriptedClient { Pages = (_, n) => new SysPage([Rec("a")], n, 2) };
        var r = await Svc(client).SyncDatasetAsync("project", "schedule", default);
        Assert.Equal(SyncStatuses.Skipped, r.Status);
        Assert.Equal("AlreadyRunning", r.ErrorCode);
        Assert.Equal(0, client.Calls);
    }

    [Fact]
    public async Task A_stale_Running_row_is_marked_Abandoned_and_does_not_block_forever()
    {
        using (var c = _db.NewContext())
        { c.SyncRuns.Add(new SyncRun { Dataset = "project", Trigger = "schedule", Status = "Running", StartedAt = _clock.UtcNow.UtcDateTime.AddHours(-2) }); c.SaveChanges(); }
        var r = await Svc(new ScriptedClient { Pages = (_, n) => new SysPage(n == 1 ? [Rec("a")] : [], n, 2) }).SyncDatasetAsync("project", "schedule", default);
        Assert.Equal(SyncStatuses.Succeeded, r.Status);
        using var db = _db.NewContext();
        Assert.Contains(db.SyncRuns.ToList(), x => x.ErrorCode == "Abandoned" && x.Status == SyncStatuses.Failed);
    }

    [Fact]
    public async Task Running_row_of_another_dataset_does_not_block()
    {
        using (var c = _db.NewContext())
        { c.SyncRuns.Add(new SyncRun { Dataset = "solution", Trigger = "schedule", Status = "Running", StartedAt = _clock.UtcNow.UtcDateTime }); c.SaveChanges(); }
        var r = await Svc(new ScriptedClient { Pages = (_, n) => new SysPage([], n, 2) }).SyncDatasetAsync("project", "schedule", default);
        Assert.Equal(SyncStatuses.Succeeded, r.Status);
    }

    [Fact]
    public async Task Fewer_records_than_SYS_TotalItem_is_reported_as_Partial()
    {
        var client = new ScriptedClient { Pages = (_, n) => n == 1 ? new SysPage([Rec("a"), Rec("b")], 1, 2, TotalItems: 7) : new SysPage([], n, 2, 7) };
        var r = await Svc(client).SyncDatasetAsync("project", "test", default);
        Assert.Equal(SyncStatuses.Partial, r.Status);
        Assert.Equal("IncompleteVsTotal", r.ErrorCode);
    }

    [Fact]
    public async Task Matching_TotalItem_is_a_clean_success()
    {
        var client = new ScriptedClient { Pages = (_, n) => n == 1 ? new SysPage([Rec("a"), Rec("b")], 1, 2, 2) : new SysPage([], n, 2, 2) };
        Assert.Equal(SyncStatuses.Succeeded, (await Svc(client).SyncDatasetAsync("project", "test", default)).Status);
    }

    [Fact]
    public async Task The_real_client_surfaces_the_TotalItem_envelope_value()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = _ => FakeSysHandler.Json("""{"ListResult":[{"Id":"p1"}],"TotalItem":34,"Status1":18}""");
        var page = await h.Client.SearchProjectsAsync(1, default);
        Assert.Equal(34, page.TotalItems);
    }

    [Fact]
    public async Task Missing_TotalItem_is_null_not_zero()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/Project/SearchProject"] = _ => FakeSysHandler.Json("""{"ListResult":[]}""");
        Assert.Null((await h.Client.SearchProjectsAsync(1, default)).TotalItems);
    }
}

// ---------------- authorization model (D-008, D-014) ----------------
public class AccessScopeTests
{
    private sealed class Dir(IReadOnlySet<string>? managed) : IOrgDirectory
    {
        public Task<IReadOnlySet<string>?> GetManagedEmployeeIdsAsync(string id, CancellationToken ct) => Task.FromResult(managed);
    }
    private static Task<AccessScope> Resolve(string[] roles, string? emp, IReadOnlySet<string>? managed = null) =>
        AccessScopeResolver.ResolveAsync(roles, emp, new Dir(managed), default);

    [Fact] public async Task Department_head_sees_the_whole_department() => Assert.Equal(ScopeKind.Department, (await Resolve([AppRoles.DepartmentHead], null)).Kind);

    [Fact]
    public async Task Team_lead_without_a_trusted_mapping_is_denied_not_guessed()
    {
        var s = await Resolve([AppRoles.TeamLead], "E1", null);
        Assert.Equal(ScopeKind.None, s.Kind);
        Assert.Contains("BLOCKED", s.Reason);
    }

    [Fact]
    public async Task Team_lead_with_a_mapping_sees_exactly_the_managed_ids_plus_self()
    {
        var s = await Resolve([AppRoles.TeamLead], "E1", new HashSet<string> { "E2", "E3" });
        Assert.Equal(ScopeKind.Team, s.Kind);
        Assert.Equal(new[] { "E1", "E2", "E3" }, s.EmployeeIds.OrderBy(x => x));
    }

    [Fact]
    public async Task Employee_sees_only_self()
    {
        var s = await Resolve([AppRoles.Employee], "E7");
        Assert.Equal(ScopeKind.Self, s.Kind);
        Assert.Equal(["E7"], s.EmployeeIds);
    }

    [Theory]
    [InlineData(AppRoles.Employee)]
    [InlineData(AppRoles.TeamLead)]
    public async Task Unmapped_identity_is_denied(string role) => Assert.Equal(ScopeKind.None, (await Resolve([role], null)).Kind);

    [Fact] public async Task Unknown_or_missing_role_is_denied() => Assert.Equal(ScopeKind.None, (await Resolve(["Intern"], "E1")).Kind);

    [Fact] public async Task Highest_role_wins_when_several_are_present() => Assert.Equal(ScopeKind.Department, (await Resolve([AppRoles.Employee, AppRoles.DepartmentHead], "E1")).Kind);
}

// ---------------- API: authentication, authorization, audit, sorting ----------------
public sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-Role", out var role)) return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new List<Claim> { new("etek_role", role.ToString()) };
        if (Request.Headers.TryGetValue("X-Test-Employee", out var emp)) claims.Add(new Claim("etek_employee_id", emp.ToString()));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")), "Test")));
    }
}

public class AuthorizationApiTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private WebApplicationFactory<Program> Factory(bool anonymous = false, string? adminKey = null, string env = "Testing") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment(env);
            b.UseSetting("Database:MigrateOnStartup", "false");
            b.UseSetting("AllowedHosts", "*");
            b.UseSetting("Access:AllowAnonymousRead", anonymous.ToString());
            if (adminKey is not null) b.UseSetting("Admin:ApiKey", adminKey);
            b.ConfigureServices(s =>
            {
                s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>();
                s.AddScoped(_ => _db.NewContext());
                s.RemoveAll<ISysReadClient>(); s.AddSingleton<ISysReadClient>(new NoSys());
                s.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
            });
        });

    private static HttpClient As(WebApplicationFactory<Program> f, string? role, string? emp = null)
    {
        var c = f.CreateClient();
        if (role is not null) c.DefaultRequestHeaders.Add("X-Test-Role", role);
        if (emp is not null) c.DefaultRequestHeaders.Add("X-Test-Employee", emp);
        return c;
    }

    private void Seed()
    {
        using var c = _db.NewContext();
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        SysRecord R(string id, string json) => new() { Dataset = "project", SysId = id, PayloadJson = json, PayloadHash = id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t };
        c.SysRecords.AddRange(R("p1", """{"Id":"p1","Code":"B-2","Name":"Zeta","DateTo":"2026-12-31T00:00:00"}"""),
            R("p2", """{"Id":"p2","Code":"A-1","Name":"Alpha","DateTo":"2026-03-01T00:00:00"}"""),
            R("p3", """{"Id":"p3","Code":"C-3","Name":"Mid"}"""));
        c.SaveChanges();
    }

    [Fact]
    public async Task Unauthenticated_is_401()
    {
        Seed(); using var f = Factory();
        Assert.Equal(HttpStatusCode.Unauthorized, (await As(f, null).GetAsync("/api/sys/projects")).StatusCode);
    }

    [Fact]
    public async Task Department_head_can_read()
    {
        Seed(); using var f = Factory();
        var r = await As(f, AppRoles.DepartmentHead).GetAsync("/api/sys/projects");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(3, (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Employee_is_forbidden_and_cannot_widen_scope_with_ids_in_the_request()
    {
        Seed(); using var f = Factory();
        var c = As(f, AppRoles.Employee, "E7");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/sys/projects")).StatusCode);
        foreach (var url in new[] { "/api/sys/projects?employeeId=E1", "/api/sys/projects?employeeId=E7&teamId=ALL", "/api/sys/projects/p1", "/api/sys/projects/p1/plan", "/api/source", "/api/sync/runs" })
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(url)).StatusCode);
        // a forged header claiming another employee is just another Employee identity: still no access
        Assert.Equal(HttpStatusCode.Forbidden, (await As(f, AppRoles.Employee, "E1").GetAsync("/api/sys/projects")).StatusCode);
    }

    [Fact]
    public async Task Team_lead_is_forbidden_while_the_team_mapping_is_blocked()
    {
        Seed(); using var f = Factory();
        var r = await As(f, AppRoles.TeamLead, "E2").GetAsync("/api/sys/projects");
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Contains("BLOCKED", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Unknown_role_is_forbidden()
    {
        Seed(); using var f = Factory();
        Assert.Equal(HttpStatusCode.Forbidden, (await As(f, "Intern", "E1").GetAsync("/api/sys/projects")).StatusCode);
    }

    [Fact]
    public async Task Admin_key_does_not_grant_data_reads()
    {
        Seed(); using var f = Factory(adminKey: "k");
        var c = f.CreateClient(); c.DefaultRequestHeaders.Add("X-Admin-Key", "k");
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/sys/projects")).StatusCode);
    }

    [Fact]
    public async Task Anonymous_read_works_only_when_explicitly_enabled_outside_production()
    {
        Seed();
        using var on = Factory(anonymous: true);
        Assert.Equal(HttpStatusCode.OK, (await As(on, null).GetAsync("/api/sys/projects")).StatusCode);
        using var off = Factory(anonymous: false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await As(off, null).GetAsync("/api/sys/projects")).StatusCode);
    }

    [Fact]
    public void Production_refuses_to_start_with_anonymous_read_enabled()
    {
        using var f = Factory(anonymous: true, env: "Production");
        Assert.ThrowsAny<Exception>(() => f.CreateClient());
    }

    [Fact]
    public async Task Production_with_anonymous_read_off_starts_and_answers_401()
    {
        Seed(); using var f = Factory(anonymous: false, env: "Production");
        Assert.Equal(HttpStatusCode.Unauthorized, (await As(f, null).GetAsync("/api/sys/projects")).StatusCode);
    }

    [Fact]
    public async Task Anonymous_flag_is_ignored_outside_development_and_testing()
    {
        Seed(); using var f = Factory(anonymous: true, env: "Staging");
        Assert.Equal(HttpStatusCode.Unauthorized, (await As(f, null).GetAsync("/api/sys/projects")).StatusCode);
    }

    // ---- audit log ----
    [Fact]
    public async Task Manual_sync_is_audited_and_the_admin_key_is_never_stored()
    {
        using var f = Factory(adminKey: "super-secret-key");
        var c = f.CreateClient(); c.DefaultRequestHeaders.Add("X-Admin-Key", "super-secret-key");
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/sync/run?dataset=project", null)).StatusCode);
        using var db = _db.NewContext();
        var a = Assert.Single(db.AuditLog.ToList());
        Assert.Equal("sync.manual", a.Action);
        Assert.Equal("project", a.Target);
        Assert.DoesNotContain("super-secret-key", $"{a.Actor}{a.Action}{a.Target}{a.Outcome}{a.Detail}");
    }

    [Fact]
    public async Task Denied_sync_attempts_are_audited_without_the_supplied_key()
    {
        using var f = Factory(adminKey: "right");
        var c = f.CreateClient(); c.DefaultRequestHeaders.Add("X-Admin-Key", "wrong-attempt-123");
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/sync/run", null)).StatusCode);
        using var db = _db.NewContext();
        var a = Assert.Single(db.AuditLog.ToList());
        Assert.Equal("sync.denied", a.Action);
        Assert.Equal("401", a.Outcome);
        Assert.DoesNotContain("wrong-attempt-123", $"{a.Actor}{a.Detail}{a.Target}");
    }

    // ---- sorting ----
    [Fact]
    public async Task Sorting_is_server_side_whitelisted_with_nulls_last()
    {
        Seed(); using var f = Factory(anonymous: true);
        var c = f.CreateClient();
        async Task<string[]> Codes(string qs) =>
            (await c.GetFromJsonAsync<JsonElement>("/api/sys/projects" + qs)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("code").GetString()!).ToArray();

        Assert.Equal(["A-1", "B-2", "C-3"], await Codes(""));
        Assert.Equal(["C-3", "B-2", "A-1"], await Codes("?sort=code&dir=desc"));
        Assert.Equal(["A-1", "B-2", "C-3"], await Codes("?sort=dateTo&dir=asc"));        // p3 has no date => last
        Assert.Equal(["B-2", "A-1", "C-3"], await Codes("?sort=dateTo&dir=desc"));       // still last when descending
        Assert.Equal(["A-1", "B-2", "C-3"], await Codes("?sort=DROP_TABLE"));                // unknown key ignored
    }

    private sealed class NoSys : ISysReadClient
    {
        public Task<SysPage> SearchProjectsAsync(int n, CancellationToken ct) => throw new InvalidOperationException("no SYS");
        public Task<SysPage> SearchSolutionsAsync(int n, CancellationToken ct) => throw new InvalidOperationException("no SYS");
        public Task<SysPage> SearchCustomerRequirementsAsync(int n, CancellationToken ct) => throw new InvalidOperationException("no SYS");
        public Task<IReadOnlyList<JsonElement>> SearchEmployeesAsync(int year, CancellationToken ct) => throw new InvalidOperationException("no SYS");
        public Task<IReadOnlyList<JsonElement>> SearchEmployeeGroupsAsync(CancellationToken ct) => throw new InvalidOperationException("no SYS");
        public Task<JsonElement> GetEmployeeGroupMembersAsync(string groupId, CancellationToken ct) => throw new InvalidOperationException("no SYS");
        public Task<IReadOnlyList<JsonElement>> GetProjectEmployeesAsync(string projectId, CancellationToken ct) => throw new InvalidOperationException("no SYS");
        public Task<IReadOnlyList<JsonElement>> GetPlanItemsByProjectAsync(string id, CancellationToken ct) => throw new InvalidOperationException("no SYS");
    }
}
