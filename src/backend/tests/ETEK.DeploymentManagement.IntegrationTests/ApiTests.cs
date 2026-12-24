using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ETEK.DeploymentManagement.IntegrationTests;

public class ApiTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly ThrowingClient _sys = new();

    public void Dispose() => _db.Dispose();

    private WebApplicationFactory<Program> Factory(bool anonymousRead, string? adminKey = null, bool sysEnabled = false) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");   // not Development: its appsettings enable anonymous reads and auto-migrate
            b.UseSetting("Database:MigrateOnStartup", "false");
            b.UseSetting("Access:AllowAnonymousRead", anonymousRead.ToString());
            b.UseSetting("SysIntegration:Enabled", sysEnabled.ToString());
            if (adminKey is not null) b.UseSetting("Admin:ApiKey", adminKey);
            b.ConfigureServices(s =>
            {
                s.RemoveAll<AppDbContext>();
                s.RemoveAll<DbContextOptions<AppDbContext>>();
                s.AddScoped(_ => _db.NewContext());
                // Prove no SYS traffic: the SYS client is replaced by one that fails the test if touched.
                s.RemoveAll<ISysReadClient>();
                s.AddSingleton<ISysReadClient>(_sys);
            });
        });

    private void Seed()
    {
        using var c = _db.NewContext();
        var now = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        SysRecord R(string ds, string id, string payload, string? parent = null) => new()
        { Dataset = ds, SysId = id, ParentSysId = parent, PayloadJson = payload, PayloadHash = Guid.NewGuid().ToString("N"), FirstSeenAt = now, LastSeenAt = now, LastChangedAt = now };
        c.SysRecords.AddRange(
            R("project", "p1", """{"Id":"p1","Code":"PRJ-1","Name":"Alpha line","CustomerName":"Acme","Status":"1","StatusReality":"5","Priority":2,"DateFrom":"2026-07-08T00:00:00","DateTo":"2026-12-31T00:00:00","KickOffDate":"2026-07-10T00:00:00","ManageId":"emp-1","TenNguoiPhutrach":"Manager One","NguoiPhuTrachQLDA":"Qlda One","EmployeeGroupId":null,"ActualStartDate":null,"Progress":null}"""),
            R("project", "p2", """{"Id":"p2","Code":"PRJ-2","Name":"Beta","CustomerName":"Zeta Corp","Status":"4"}"""),
            R("project", "p3", """{"Id":"p3","Code":"PRJ-3","Name":"Gamma","CustomerName":"Acme"}"""),
            R("solution", "s1", """{"Id":"s1","Code":"GP-1","Name":"Sol 1","ProjectId":null,"ProjectCode":null,"Status":3,"StatusLate":false,"ReceiverId":"emp-9","RecieverName":"Recv","PlanDueDate":"2026-05-29T00:00:00","CustomerRequirementId":"r1","CustomerRequirementCode":"YC-1","ListProjectSolution":[{"ProjectId":"p1","ProjectCode":"PRJ-1","ProjectName":"Alpha line","SolutionId":"s1"}]}"""),
            R("solution", "s2", """{"Id":"s2","Code":"GP-2","Name":"Sol 2","ProjectId":null,"ListProjectSolution":null}"""),
            R("customer_requirement", "r1", """{"Id":"r1","Code":"YC-1","Name":"Req","Reciever":"emp-2","RecieverName":"Someone","Status":2,"NgayKHCanBG":"2026-09-29T00:00:00","ListSolution":[{"Id":"s1"},{"Id":"s2"}]}"""),
            R("project_plan", "p1", """[{"Id":"pi-1","ParentId":null,"Level":0,"PlanName":"Plan A","StageName":"S","ResponsiblePersionName":"Alice","MainUserId":"emp-3","DoneRatio":90,"Status":2,"InternalStatus":"OK","PlanStartDate":"2026-07-13T00:00:00","PlanDueDate":"2026-09-29T00:00:00","EstimateTime":296.2}]""", "p1"));
        c.SaveChanges();
        c.SyncRuns.Add(new SyncRun { Dataset = "project", Trigger = "test", Status = "Succeeded", StartedAt = now, FinishedAt = now.AddSeconds(5), Pages = 1, Fetched = 3, Inserted = 3 });
        c.SaveChanges();
    }

    // ---------- interim access control ----------
    [Theory]
    [InlineData("/api/source")]
    [InlineData("/api/sys/projects")]
    [InlineData("/api/sys/solutions")]
    [InlineData("/api/sys/customer-requirements")]
    [InlineData("/api/sys/projects/p1")]
    [InlineData("/api/sys/projects/p1/plan")]
    [InlineData("/api/sync/runs")]
    public async Task Data_reads_are_refused_by_default(string url)
    {
        Seed();
        using var f = Factory(anonymousRead: false);
        var r = await f.CreateClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.DoesNotContain("PRJ-1", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sync_trigger_is_disabled_when_no_admin_key_is_configured()
    {
        using var f = Factory(anonymousRead: true);
        var r = await f.CreateClient().PostAsync("/api/sync/run", null);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Sync_trigger_rejects_missing_and_wrong_key()
    {
        using var f = Factory(anonymousRead: true, adminKey: "right-key");
        var c = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/sync/run", null)).StatusCode);
        c.DefaultRequestHeaders.Add("X-Admin-Key", "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/sync/run", null)).StatusCode);
        Assert.Equal(0, _sys.Touched);
    }

    [Fact]
    public async Task Sync_trigger_with_key_but_integration_disabled_records_failure_and_never_calls_SYS()
    {
        using var f = Factory(anonymousRead: true, adminKey: "k", sysEnabled: false);
        var c = f.CreateClient();
        c.DefaultRequestHeaders.Add("X-Admin-Key", "k");
        var r = await c.PostAsync("/api/sync/run?dataset=project", null);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var runs = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Failed", runs[0].GetProperty("status").GetString());
        Assert.Equal("Disabled", runs[0].GetProperty("errorCode").GetString());
        Assert.Equal(0, _sys.Touched);
    }

    [Fact]
    public async Task Sync_trigger_rejects_unknown_dataset()
    {
        using var f = Factory(anonymousRead: true, adminKey: "k");
        var c = f.CreateClient();
        c.DefaultRequestHeaders.Add("X-Admin-Key", "k");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/sync/run?dataset=employees", null)).StatusCode);
    }

    [Fact]
    public async Task The_only_write_routes_are_local_ones_none_of_which_changes_SYS_data()
    {
        using var f = Factory(anonymousRead: true);
        var routes = f.Services.GetServices<Microsoft.AspNetCore.Routing.EndpointDataSource>().SelectMany(d => d.Endpoints)
            .OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Select(e => (Path: e.RoutePattern.RawText ?? "", Methods: e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? []))
            .Where(r => r.Path.StartsWith("/api")).ToList();
        var writes = routes.Where(r => r.Methods.Any(m => m != "GET")).ToList();
        // manual sync needs the admin key or the same access as reading; page refresh only reads SYS into the local mirror;
        // /api/hrm/employee-links only edit the LOCAL HRM↔SYS employee mapping (D-026) and never call SYS or HRM
        Assert.Equal(["/api/hrm/employee-links/import-from-hrm", "/api/hrm/employee-links/propose", "/api/hrm/employee-links/{hrmId}/approve", "/api/hrm/employee-links/{hrmId}/reject", "/api/hrm/meetings/import", "/api/hrm/tasks/import", "/api/hrm/token", "/api/hrm/workspaces/import", "/api/sync/run", "/api/sys-account", "/api/sys/refresh", "/api/sys/sync-now"], writes.Select(w => w.Path.TrimEnd('/')).OrderBy(p => p, StringComparer.Ordinal));
    }

    // ---------- reads ----------
    [Fact]
    public async Task Source_status_reports_unconfigured_integration_by_setting_name_only()
    {
        Seed();
        using var f = Factory(anonymousRead: true);
        var json = await f.CreateClient().GetStringAsync("/api/source");
        var doc = JsonDocument.Parse(json).RootElement;
        Assert.Equal("SYS", doc.GetProperty("source").GetString());
        Assert.False(doc.GetProperty("configured").GetBoolean());
        Assert.Contains("SysIntegration__Password", json);
        var proj = doc.GetProperty("datasets").EnumerateArray().Single(d => d.GetProperty("dataset").GetString() == "project");
        Assert.Equal(3, proj.GetProperty("recordCount").GetInt32());
        Assert.Equal("Succeeded", proj.GetProperty("lastRun").GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, proj.GetProperty("lastSuccessAt").ValueKind);
    }

    [Fact]
    public async Task Projects_are_paged_sorted_and_searchable_and_expose_raw_status_values()
    {
        Seed();
        using var f = Factory(anonymousRead: true);
        var c = f.CreateClient();

        var all = await c.GetFromJsonAsync<JsonElement>("/api/sys/projects?pageSize=2&page=1");
        Assert.Equal(3, all.GetProperty("total").GetInt32());
        Assert.Equal(2, all.GetProperty("items").GetArrayLength());
        Assert.Equal("PRJ-1", all.GetProperty("items")[0].GetProperty("code").GetString());
        Assert.Equal("1", all.GetProperty("items")[0].GetProperty("statusRaw").GetString());   // raw, uninterpreted
        Assert.Equal("5", all.GetProperty("items")[0].GetProperty("statusRealityRaw").GetString());
        Assert.Equal("2026-12-31T00:00:00", all.GetProperty("items")[0].GetProperty("dateTo").GetString());   // as given, not converted
        Assert.Equal("Manager One", all.GetProperty("items")[0].GetProperty("managerName").GetString());

        var page2 = await c.GetFromJsonAsync<JsonElement>("/api/sys/projects?pageSize=2&page=2");
        Assert.Equal("PRJ-3", page2.GetProperty("items")[0].GetProperty("code").GetString());

        var q = await c.GetFromJsonAsync<JsonElement>("/api/sys/projects?q=zeta");
        Assert.Equal(1, q.GetProperty("total").GetInt32());
        Assert.Equal("p2", q.GetProperty("items")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Page_size_is_capped()
    {
        Seed();
        using var f = Factory(anonymousRead: true);
        var r = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/projects?pageSize=100000");
        Assert.Equal(200, r.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task Solutions_link_to_projects_through_ListProjectSolution_because_ProjectId_is_empty_in_real_data()
    {
        Seed();
        using var f = Factory(anonymousRead: true);
        var r = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/solutions?projectId=p1");
        Assert.Equal(1, r.GetProperty("total").GetInt32());
        Assert.Equal("s1", r.GetProperty("items")[0].GetProperty("id").GetString());
        var link = r.GetProperty("items")[0].GetProperty("projects")[0];
        Assert.Equal("p1", link.GetProperty("projectId").GetString());
        Assert.Equal("YC-1", r.GetProperty("items")[0].GetProperty("customerRequirementCode").GetString());
        // a solution with no link is simply unlinked, never guessed from names
        Assert.Equal(0, (await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/solutions?projectId=p2")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Project_plan_and_detail_and_requirements_are_served_from_the_mirror()
    {
        Seed();
        using var f = Factory(anonymousRead: true);
        var c = f.CreateClient();
        var plan = await c.GetFromJsonAsync<JsonElement>("/api/sys/projects/p1/plan");
        Assert.Equal("Plan A", plan.GetProperty("items")[0].GetProperty("planName").GetString());
        Assert.Equal("Alice", plan.GetProperty("items")[0].GetProperty("responsiblePersonName").GetString());
        // InternalStatus is passed through raw and never turned into an overdue flag.
        Assert.Equal("OK", plan.GetProperty("items")[0].GetProperty("internalStatusRaw").GetString());
        Assert.Equal("pi-1", plan.GetProperty("items")[0].GetProperty("id").GetString());
        Assert.Equal("90", plan.GetProperty("items")[0].GetProperty("doneRatioRaw").GetString());
        Assert.Equal("emp-3", plan.GetProperty("items")[0].GetProperty("mainUserId").GetString());
        Assert.Equal("296.2", plan.GetProperty("items")[0].GetProperty("estimateTimeRaw").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/sys/projects/nope/plan")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/sys/projects/nope")).StatusCode);
        Assert.Equal("PRJ-1", (await c.GetFromJsonAsync<JsonElement>("/api/sys/projects/p1")).GetProperty("code").GetString());
        Assert.Equal(1, (await c.GetFromJsonAsync<JsonElement>("/api/sys/customer-requirements")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Empty_mirror_returns_an_empty_page_not_demo_data()
    {
        using var f = Factory(anonymousRead: true);
        var r = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/projects");
        Assert.Equal(0, r.GetProperty("total").GetInt32());
        Assert.Equal(0, r.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Read_endpoints_never_touch_SYS()
    {
        Seed();
        using var f = Factory(anonymousRead: true);
        var c = f.CreateClient();
        foreach (var u in new[] { "/api/source", "/api/sys/projects", "/api/sys/solutions", "/api/sys/customer-requirements", "/api/sys/projects/p1/plan" })
            await c.GetAsync(u);
        Assert.Equal(0, _sys.Touched);
    }

    private sealed class ThrowingClient : ISysReadClient
    {
        public int Touched;
        private Exception Hit() { Interlocked.Increment(ref Touched); return new InvalidOperationException("SYS must not be called in this test"); }
        public Task<Application.Sys.SysPage> SearchProjectsAsync(int n, CancellationToken ct) => throw Hit();
        public Task<Application.Sys.SysPage> SearchSolutionsAsync(int n, CancellationToken ct) => throw Hit();
        public Task<Application.Sys.SysPage> SearchCustomerRequirementsAsync(int n, CancellationToken ct) => throw Hit();
        public Task<IReadOnlyList<JsonElement>> SearchEmployeesAsync(int year, CancellationToken ct) => throw Hit();
        public Task<IReadOnlyList<JsonElement>> SearchEmployeeGroupsAsync(CancellationToken ct) => throw Hit();
        public Task<JsonElement> GetEmployeeGroupMembersAsync(string groupId, CancellationToken ct) => throw Hit();
        public Task<IReadOnlyList<JsonElement>> GetProjectEmployeesAsync(string projectId, CancellationToken ct) => throw Hit();
        public Task<IReadOnlyList<JsonElement>> GetPlanItemsByProjectAsync(string id, CancellationToken ct) => throw Hit();
    }
}
