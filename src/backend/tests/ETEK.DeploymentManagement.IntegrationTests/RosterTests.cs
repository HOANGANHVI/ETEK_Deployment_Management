using System.Net.Http.Json;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static ETEK.DeploymentManagement.IntegrationTests.ScriptedClient;

namespace ETEK.DeploymentManagement.IntegrationTests;

/// <summary>Department employee list from POST Employees/CoefficientEmployee (read). The coefficient values are dropped on purpose.</summary>
public class RosterClientTests
{
    private const string Row = """{"Id":null,"EmployeeId":"e-1","EmployeeName":"Nguyen Van A","EmployeeCode":"NV001","Month":12,"Year":null,"Coefficient":1.25,"ListCoefficient":[{"Coefficient":1.0},{"Coefficient":1.5}]}""";

    [Fact]
    public async Task Request_body_matches_the_fields_the_SYS_web_app_sends_and_the_list_is_read_from_ListData()
    {
        var h = new ClientHarness();
        h.Handler.Routes[SysReadClient.EmployeeCoefficientPath] = _ => FakeSysHandler.Json("{\"ListData\":[" + Row + "]}");
        var list = await h.Client.SearchEmployeesAsync(2026, default);
        Assert.Single(list);

        var req = Assert.Single(h.Handler.ApiCalls);
        Assert.Equal("POST", req.Method);
        Assert.Equal("/api/Employees/CoefficientEmployee", req.Path);
        var b = JsonDocument.Parse(req.Body).RootElement;
        Assert.Equal(["Code", "Date", "DepartmentId", "ModuleGroupId", "ProjectId", "SBUId", "Year"], b.EnumerateObject().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal(2026, b.GetProperty("Year").GetInt32());
        Assert.Equal(Fake.DepartmentId, b.GetProperty("DepartmentId").GetString());
        Assert.Equal(Fake.SbuId, b.GetProperty("SBUId").GetString());
    }

    [Fact]
    public async Task A_response_without_ListData_is_a_visible_contract_error()
    {
        var h = new ClientHarness();
        h.Handler.Routes[SysReadClient.EmployeeCoefficientPath] = _ => FakeSysHandler.Json("""{"ListResult":[]}""");
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchEmployeesAsync(2026, default));
        Assert.Equal(SysIntegrationException.Contract, ex.Code);
    }

    [Fact]
    public void The_WRITE_endpoint_UpdateCoefficientEmployee_is_not_reachable()
    {
        Assert.DoesNotContain(SysReadClient.AllowedPaths, p => p.Contains("Update", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("/api/Employees/UpdateCoefficientEmployee", SysReadClient.AllowedPaths);
        // nothing in the read-only interface can express an update
        Assert.DoesNotContain(typeof(Application.Abstractions.ISysReadClient).GetMethods(), m => m.Name.Contains("Update", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Employee_calls_are_POST_to_the_allow_listed_read_path_only()
    {
        var h = new ClientHarness();
        h.Handler.Routes[SysReadClient.EmployeeCoefficientPath] = _ => FakeSysHandler.Json("{\"ListData\":[]}");
        await h.Client.SearchEmployeesAsync(2026, default);
        Assert.All(h.Handler.Requests, r => Assert.Equal("POST", r.Method));
        Assert.DoesNotContain(h.Handler.Requests, r => r.Path.Contains("Update", StringComparison.OrdinalIgnoreCase));
    }
}

[Collection("sync-serial")]
public class RosterSyncTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero));
    public void Dispose() => _db.Dispose();

    private SysSyncService Svc(ScriptedClient c) =>
        new(_db.NewContext(), c, _clock, Microsoft.Extensions.Options.Options.Create(Fake.Options()), NullLogger<SysSyncService>.Instance);

    private static JsonElement Emp(string id, string? name, string? code) =>
        Obj($$"""{"EmployeeId":"{{id}}","EmployeeName":{{(name is null ? "null" : "\"" + name + "\"")}},"EmployeeCode":"{{code}}","Month":12,"Coefficient":1.7,"ListCoefficient":[{"Coefficient":1.1}]}""");

    [Fact]
    public async Task Coefficients_are_never_stored_only_id_name_and_code()
    {
        var c = new ScriptedClient { Employees = _ => [Emp("e-1", "Nguyen Van A", "NV001"), Emp("e-2", "Tran Thi B", "NV002")] };
        var r = await Svc(c).SyncDatasetAsync("employee", "test", default);
        Assert.Equal((SyncStatuses.Succeeded, 2, 1), (r.Status, r.Inserted, r.Pages));
        using var db = _db.NewContext();
        foreach (var rec in db.SysRecords.Where(x => x.Dataset == "employee").ToList())
        {
            Assert.DoesNotContain("Coefficient", rec.PayloadJson);
            Assert.DoesNotContain("1.7", rec.PayloadJson);
            Assert.Equal(["EmployeeCode", "EmployeeId", "EmployeeName"], JsonDocument.Parse(rec.PayloadJson).RootElement.EnumerateObject().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        }
        Assert.Equal(2, db.SysRecordRevisions.Count());
    }

    [Fact]
    public async Task A_changed_coefficient_alone_does_not_create_a_new_revision_because_it_is_not_stored()
    {
        var c = new ScriptedClient { Employees = _ => [Emp("e-1", "Nguyen Van A", "NV001")] };
        await Svc(c).SyncDatasetAsync("employee", "test", default);
        var c2 = new ScriptedClient { Employees = _ => [Obj("""{"EmployeeId":"e-1","EmployeeName":"Nguyen Van A","EmployeeCode":"NV001","Month":12,"Coefficient":9.9,"ListCoefficient":[{"Coefficient":9.9}]}""")] };
        var r = await Svc(c2).SyncDatasetAsync("employee", "test", default);
        Assert.Equal((0, 0, 1), (r.Inserted, r.Updated, r.Unchanged));
    }

    [Fact]
    public async Task Rerun_is_idempotent_missing_people_are_never_deleted_and_bad_rows_are_counted()
    {
        var first = new ScriptedClient { Employees = _ => [Emp("e-1", "A", "1"), Emp("e-2", "B", "2")] };
        await Svc(first).SyncDatasetAsync("employee", "test", default);
        var second = new ScriptedClient { Employees = _ => [Emp("e-1", "A", "1"), Emp("e-1", "A", "1"), Obj("""{"EmployeeName":"no id"}""")] };
        var r = await Svc(second).SyncDatasetAsync("employee", "test", default);
        Assert.Equal((0, 1, 1, 1), (r.Inserted, r.Unchanged, r.Duplicates, r.SkippedNoId));
        using var db = _db.NewContext();
        Assert.Equal(2, db.SysRecords.Count(x => x.Dataset == "employee"));   // e-2 absent from the response but kept
    }

    [Fact]
    public async Task Year_defaults_to_the_current_year_in_Vietnam_time()
    {
        var c = new ScriptedClient { Employees = _ => [] };
        await Svc(c).SyncDatasetAsync("employee", "test", default);
        Assert.Equal(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Year, c.EmployeeYearRequested);
    }

    [Fact]
    public async Task SyncAll_includes_the_employee_dataset_and_isolates_its_failure()
    {
        var c = new ScriptedClient
        {
            Pages = (_, n) => new SysPage([], n, 2),
            Employees = _ => throw new SysIntegrationException(SysIntegrationException.HttpError, "HTTP 500"),
        };
        var results = await Svc(c).SyncAllAsync("test", default);
        Assert.Equal(SyncStatuses.Failed, results.Single(x => x.Dataset == "employee").Status);
        Assert.Equal(SyncStatuses.Succeeded, results.Single(x => x.Dataset == "project").Status);
    }
}

public class RosterApiTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private WebApplicationFactory<Program> Factory() => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Testing");
        b.UseSetting("Database:MigrateOnStartup", "false");
        b.UseSetting("Access:AllowAnonymousRead", "true");
        b.ConfigureServices(s => { s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext()); });
    });

    private void Seed()
    {
        using var c = _db.NewContext();
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        SysRecord R(string ds, string id, string json) => new() { Dataset = ds, SysId = id, PayloadJson = json, PayloadHash = ds + id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t };
        c.SysRecords.AddRange(
            // roster: e-1 (works on a project), e-2 (no linked work at all)
            R("employee", "e-1", """{"EmployeeId":"e-1","EmployeeName":"Nguyễn Văn An","EmployeeCode":"NV001"}"""),
            R("employee", "e-2", """{"EmployeeId":"e-2","EmployeeName":"Trần Thị Bình","EmployeeCode":"NV002"}"""),
            // e-1 appears under a different spelling in project data; e-7 is NOT in the roster (e.g. another department)
            R("project", "p1", """{"Id":"p1","Code":"P-1","Name":"One","ManageId":"e-1","TenNguoiPhutrach":"an.nv"}"""),
            R("customer_requirement", "r1", """{"Id":"r1","Code":"Y-1","Name":"req","Reciever":"e-7","RecieverName":"Outside Person"}"""));
        c.SaveChanges();
    }

    [Fact]
    public async Task Roster_people_appear_even_without_any_linked_work_and_the_roster_spelling_wins()
    {
        Seed(); using var f = Factory();
        var l = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/employees?roster=true&pageSize=50");
        Assert.Equal(2, l.GetProperty("total").GetInt32());
        var byId = l.GetProperty("items").EnumerateArray().ToDictionary(e => e.GetProperty("id").GetString()!);
        Assert.Equal("Nguyễn Văn An", byId["e-1"].GetProperty("name").GetString());     // not "an.nv"
        Assert.Equal("NV001", byId["e-1"].GetProperty("code").GetString());
        Assert.True(byId["e-1"].GetProperty("inRoster").GetBoolean());
        Assert.Equal(0, byId["e-2"].GetProperty("load").GetProperty("projects").GetInt32());   // listed, no linked work
        Assert.Contains("employee.roster", byId["e-2"].GetProperty("sources").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact]
    public async Task People_outside_the_roster_are_flagged_and_can_be_listed_separately()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var all = await c.GetFromJsonAsync<JsonElement>("/api/sys/employees?pageSize=50");
        Assert.Equal(3, all.GetProperty("total").GetInt32());
        var outside = await c.GetFromJsonAsync<JsonElement>("/api/sys/employees?roster=false");
        Assert.Equal(["e-7"], outside.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()!).ToArray());
        Assert.False(outside.GetProperty("items")[0].GetProperty("inRoster").GetBoolean());
    }

    [Fact]
    public async Task Search_matches_the_employee_code_and_detail_works_for_a_roster_person_with_no_work()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        Assert.Equal(["e-2"], (await c.GetFromJsonAsync<JsonElement>("/api/sys/employees?q=NV002")).GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()!).ToArray());
        var d = await c.GetFromJsonAsync<JsonElement>("/api/sys/employees/e-2");
        Assert.Equal("Trần Thị Bình", d.GetProperty("employee").GetProperty("name").GetString());
        Assert.Equal(0, d.GetProperty("projects").GetArrayLength());
    }

    [Fact]
    public async Task No_coefficient_value_can_ever_reach_the_API_output()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        foreach (var url in new[] { "/api/sys/employees?pageSize=50", "/api/sys/employees/e-1" })
            Assert.DoesNotContain("oefficient", await c.GetStringAsync(url));
    }
}
