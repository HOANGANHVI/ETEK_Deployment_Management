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

public class GroupMemberClientTests
{
    private const string G1 = "fc8450b0-0ada-4bd0-a88a-675517401c8e";

    [Fact]
    public async Task Group_members_use_the_read_endpoint_with_a_guid_suffix_and_return_the_whole_object()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/PersonnelGroup/GetEmployeesByGroup/" + G1] = _ => FakeSysHandler.Json($$"""{"EmployeeGroupId":"{{G1}}","GroupName":"G","Capacity":3,"Employees":[{"EmployeeId":"e1","EmployeeName":"A","EmployeeCode":"NV1"}]}""");
        var d = await h.Client.GetEmployeeGroupMembersAsync(G1, default);
        Assert.Equal(1, d.GetProperty("Employees").GetArrayLength());
        var call = Assert.Single(h.Handler.ApiCalls);
        Assert.Equal("POST", call.Method);
        Assert.Equal("/api/PersonnelGroup/GetEmployeesByGroup/" + G1, call.Path);
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("../Employees/UpdateCoefficientEmployee")]
    [InlineData("")]
    public async Task A_non_guid_group_id_is_refused_before_any_network_call(string id)
    {
        var h = new ClientHarness();
        await Assert.ThrowsAsync<ArgumentException>(() => h.Client.GetEmployeeGroupMembersAsync(id, default));
        Assert.Empty(h.Handler.ApiCalls);
    }

    [Fact]
    public async Task A_response_without_an_Employees_array_is_a_visible_contract_error()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/PersonnelGroup/GetEmployeesByGroup/" + G1] = _ => FakeSysHandler.Json("""{"GroupName":"G"}""");
        var e = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.GetEmployeeGroupMembersAsync(G1, default));
        Assert.Equal(SysIntegrationException.Contract, e.Code);
    }

    [Fact]
    public async Task The_group_list_accepts_a_bare_array_response()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/api/ComboboxCommon/EmployeeGroup"] = _ => FakeSysHandler.Json("""[{"Id":"g1","Code":"J03","Name":"N"}]""");
        Assert.Single(await h.Client.SearchEmployeeGroupsAsync(default));
    }
}

[Collection("sync-serial")]
public class GroupMemberSyncTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero));
    public void Dispose() => _db.Dispose();

    private SysSyncService Svc(ScriptedClient c) =>
        new(_db.NewContext(), c, _clock, Microsoft.Extensions.Options.Options.Create(Fake.Options()), NullLogger<SysSyncService>.Instance);

    private static JsonElement Grp(string id, string name) => Obj($$"""{"Id":"{{id}}","Code":"C-{{id}}","Name":"{{name}}","Index":1,"PhanLoai":false}""");

    private static JsonElement Detail(string id, params string[] employees)
    {
        var rows = employees.Select(e => "{\"EmployeeId\":\"" + e + "\",\"EmployeeName\":\"Name " + e + "\",\"EmployeeCode\":\"NV-" + e + "\",\"TotalCount\":9,\"Applications\":{\"X\":1}}");
        return Obj("{\"EmployeeGroupId\":\"" + id + "\",\"Capacity\":5,\"Employees\":[" + string.Join(",", rows) + "]}");
    }

    [Fact]
    public async Task Members_are_stored_slim_and_the_run_is_idempotent()
    {
        var c = new ScriptedClient { Groups = () => [Grp("g1", "Nhom 1"), Grp("g2", "Nhom 2")], GroupMembers = id => id == "g1" ? Detail(id, "e1", "e2", "e1") : Detail(id, "e3") };
        var r = await Svc(c).SyncDatasetAsync("employee_group", "test", default);
        Assert.Equal((SyncStatuses.Succeeded, 2), (r.Status, r.Inserted));
        using (var db = _db.NewContext())
        {
            var g1 = JsonDocument.Parse(db.SysRecords.Single(x => x.Dataset == "employee_group" && x.SysId == "g1").PayloadJson).RootElement;
            Assert.Equal(2, g1.GetProperty("Members").GetArrayLength());                    // duplicate member dropped
            Assert.DoesNotContain("Applications", g1.ToString());                           // skills / experience are not stored
            Assert.DoesNotContain("TotalCount", g1.ToString());
        }
        var again = await Svc(c).SyncDatasetAsync("employee_group", "test", default);
        Assert.Equal((0, 0, 2), (again.Inserted, again.Updated, again.Unchanged));
    }

    [Fact]
    public async Task One_failing_group_is_partial_and_keeps_that_groups_previous_members()
    {
        var ok = new ScriptedClient { Groups = () => [Grp("g1", "N1"), Grp("g2", "N2")], GroupMembers = id => Detail(id, "e-" + id) };
        await Svc(ok).SyncDatasetAsync("employee_group", "test", default);
        var bad = new ScriptedClient
        {
            Groups = () => [Grp("g1", "N1"), Grp("g2", "N2")],
            GroupMembers = id => id == "g2" ? throw new SysIntegrationException(SysIntegrationException.Transient, "boom") : Detail(id, "e-new"),
        };
        var r = await Svc(bad).SyncDatasetAsync("employee_group", "test", default);
        Assert.Equal(SyncStatuses.Partial, r.Status);
        using var db = _db.NewContext();
        Assert.Contains("e-g2", db.SysRecords.Single(x => x.SysId == "g2" && x.Dataset == "employee_group").PayloadJson);   // untouched
        Assert.Contains("e-new", db.SysRecords.Single(x => x.SysId == "g1" && x.Dataset == "employee_group").PayloadJson);
    }
}

public class ProjectMemberApiTests : IDisposable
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
            R("employee", "e-1", """{"EmployeeId":"e-1","EmployeeName":"An","EmployeeCode":"NV1"}"""),
            R("employee_group", "g1", """{"Id":"g1","Code":"J03","Name":"NHÓM 1","Capacity":"5","Members":[{"EmployeeId":"e-1","EmployeeName":"An","EmployeeCode":"NV1"},{"EmployeeId":"e-7","EmployeeName":"Bao","EmployeeCode":"NV7"}]}"""),
            R("project", "p1", """{"Id":"p1","Code":"P-1","Name":"One","ManageId":"e-1","TenNguoiPhutrach":"An","EmployeeGroupId":"g1"}"""),
            R("project", "p2", """{"Id":"p2","Code":"P-2","Name":"Two","ManageId":"e-9","TenNguoiPhutrach":"Chi"}"""));
        c.SaveChanges();
    }

    [Fact]
    public async Task Group_members_are_not_project_participants_only_the_QLDA_and_the_people_SYS_lists_are()
    {
        Seed(); using var f = Factory();
        var m = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/projects/p1/members");
        Assert.Equal("NHÓM 1", m.GetProperty("groupName").GetString());          // the group is still shown as context
        var only = Assert.Single(m.GetProperty("members").EnumerateArray());      // e-7 (group member only) is not a participant
        Assert.Equal(("e-1", "Quản lý dự án"), (only.GetProperty("employeeId").GetString(), only.GetProperty("role").GetString()));
        Assert.Equal(0, m.GetProperty("sysListed").GetInt32());
    }

    [Fact]
    public async Task A_project_without_a_group_lists_only_its_manager_and_an_unknown_project_is_404()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var m = await c.GetFromJsonAsync<JsonElement>("/api/sys/projects/p2/members");
        Assert.Equal(1, m.GetProperty("members").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, m.GetProperty("groupName").ValueKind);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await c.GetAsync("/api/sys/projects/nope/members")).StatusCode);
    }

    [Fact]
    public async Task The_employee_page_lists_groups_but_a_group_never_adds_projects_and_outside_group_members_are_not_people()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var d = await c.GetFromJsonAsync<JsonElement>("/api/sys/employees/e-1");
        Assert.Equal("NHÓM 1", d.GetProperty("groups")[0].GetProperty("name").GetString());
        Assert.Equal("Quản lý dự án", Assert.Single(d.GetProperty("projects").EnumerateArray()).GetProperty("role").GetString());
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await c.GetAsync("/api/sys/employees/e-7")).StatusCode);
    }
}

public class ProjectEmployeeClientTests
{
    private const string P1 = "5a9e54c7-f7ca-438e-9863-be691e6ed83b";
    private const string Path = "/api/ProjectEmployee/GetProjectEmployeeByProjectId";

    [Fact]
    public async Task Project_employees_use_the_read_endpoint_as_POST_with_a_guid_query_and_accept_a_bare_array()
    {
        var h = new ClientHarness();
        h.Handler.Routes[Path] = _ => FakeSysHandler.Json("""[{"EmployeeId":"e1","EmployeeName":"A","RoleName":"KỸ SƯ"},{"EmployeeId":"e2","EmployeeName":"B","RoleName":"CUNG ỨNG"}]""");
        var rows = await h.Client.GetProjectEmployeesAsync(P1, default);
        Assert.Equal(2, rows.Count);
        var call = Assert.Single(h.Handler.ApiCalls);
        Assert.Equal(("POST", Path, "?projectId=" + P1), (call.Method, call.Path, call.Query));
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("x&y=1")]
    [InlineData("")]
    public async Task A_non_guid_project_id_is_refused_before_any_network_call(string id)
    {
        var h = new ClientHarness();
        await Assert.ThrowsAsync<ArgumentException>(() => h.Client.GetProjectEmployeesAsync(id, default));
        Assert.Empty(h.Handler.ApiCalls);
    }

    [Fact]
    public async Task A_non_array_response_is_a_visible_contract_error()
    {
        var h = new ClientHarness();
        h.Handler.Routes[Path] = _ => FakeSysHandler.Json("""{"ListResult":[]}""");
        var e = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.GetProjectEmployeesAsync(P1, default));
        Assert.Equal(SysIntegrationException.Contract, e.Code);
    }
}

[Collection("sync-serial")]
public class ProjectEmployeeSyncTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero));
    private const string P1 = "5a9e54c7-f7ca-438e-9863-be691e6ed83b", P2 = "11111111-1111-1111-1111-111111111111";
    public void Dispose() => _db.Dispose();

    private SysSyncService Svc(ScriptedClient c) =>
        new(_db.NewContext(), c, _clock, Microsoft.Extensions.Options.Options.Create(Fake.Options()), NullLogger<SysSyncService>.Instance);

    private void SeedProjects(params string[] ids)
    {
        using var c = _db.NewContext();
        var t = _clock.UtcNow.UtcDateTime;
        foreach (var id in ids) c.SysRecords.Add(new SysRecord { Dataset = "project", SysId = id, PayloadJson = "{}", PayloadHash = id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t });
        c.SaveChanges();
    }

    private static JsonElement Person(string eid, string role) => Obj($$"""{"Id":"x-{{eid}}","EmployeeId":"{{eid}}","EmployeeName":"Name {{eid}}","EmployeePhone":"0900000000","Email":"a@b.c","ImagePath":"p.png","RoleName":"{{role}}","RoleId":"r","DepartmentName":"D","StartTime":"2026-11-01T00:00:00","EndTime":"2026-12-31T00:00:00","Subsidy":5,"Evaluate":3,"Status":true,"Code":"NV-{{eid}}"}""");

    [Fact]
    public async Task People_are_stored_slim_per_project_and_the_run_is_idempotent()
    {
        SeedProjects(P1);
        var c = new ScriptedClient { ProjectEmployees = _ => [Person("e1", "KỸ SƯ"), Person("e2", "CUNG ỨNG"), Person("e1", "KỸ SƯ")] };
        var r = await Svc(c).SyncDatasetAsync("project_employee", "test", default);
        Assert.Equal((SyncStatuses.Succeeded, 1, 1), (r.Status, r.Inserted, r.Duplicates));
        using (var db = _db.NewContext())
        {
            var p = db.SysRecords.Single(x => x.Dataset == "project_employee" && x.SysId == P1).PayloadJson;
            var root = JsonDocument.Parse(p).RootElement;
            Assert.Equal(2, root.GetProperty("Members").GetArrayLength());
            Assert.Equal("2026-11-01T00:00:00", root.GetProperty("Members")[0].GetProperty("StartTime").GetString());
            foreach (var secret in new[] { "0900000000", "a@b.c", "p.png", "Subsidy", "Evaluate" }) Assert.DoesNotContain(secret, p);   // contact, picture and pay fields are not stored
        }
        var again = await Svc(c).SyncDatasetAsync("project_employee", "test", default);
        Assert.Equal((0, 0, 1), (again.Inserted, again.Updated, again.Unchanged));
    }

    [Fact]
    public async Task One_failing_project_is_partial_and_keeps_its_previous_people_and_no_projects_is_a_visible_failure()
    {
        Assert.Equal("DependencyMissing", (await Svc(new ScriptedClient()).SyncDatasetAsync("project_employee", "test", default)).ErrorCode);
        SeedProjects(P1, P2);
        await Svc(new ScriptedClient { ProjectEmployees = id => [Person("e-" + id[..2], "KỸ SƯ")] }).SyncDatasetAsync("project_employee", "test", default);
        var bad = new ScriptedClient { ProjectEmployees = id => id == P2 ? throw new SysIntegrationException(SysIntegrationException.Transient, "boom") : [Person("e-new", "X")] };
        var r = await Svc(bad).SyncDatasetAsync("project_employee", "test", default);
        Assert.Equal(SyncStatuses.Partial, r.Status);
        using var db = _db.NewContext();
        Assert.Contains("e-11", db.SysRecords.Single(x => x.SysId == P2 && x.Dataset == "project_employee").PayloadJson);   // untouched
        Assert.Contains("e-new", db.SysRecords.Single(x => x.SysId == P1 && x.Dataset == "project_employee").PayloadJson);
    }
}

public class ProjectEmployeeApiTests : IDisposable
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
            R("employee", "e-1", """{"EmployeeId":"e-1","EmployeeName":"An","EmployeeCode":"NV1"}"""),
            R("employee", "e-5", """{"EmployeeId":"e-5","EmployeeName":"Thành","EmployeeCode":"NV5"}"""),
            R("project", "p1", """{"Id":"p1","Code":"P-1","Name":"One","ManageId":"e-1","TenNguoiPhutrach":"An"}"""),
            R("project_employee", "p1", """{"ProjectId":"p1","Members":[{"EmployeeId":"e-5","EmployeeName":"Thành","EmployeeCode":"NV5","RoleName":"CHUYÊN VIÊN CÔNG TRƯỜNG","StartTime":"2026-11-01T00:00:00","EndTime":"2026-12-31T00:00:00","Status":true},{"EmployeeId":"e-1","EmployeeName":"An","RoleName":"KD PHỤ TRÁCH DA/QLDA"},{"EmployeeId":"e-8","EmployeeName":"Ngoài phòng","RoleName":"CUNG ỨNG"}]}"""),
            R("project_employee", "p-gone", """{"ProjectId":"p-gone","Members":[{"EmployeeId":"e-5","EmployeeName":"Thành","RoleName":"X"}]}"""));
        c.SaveChanges();
    }

    [Fact]
    public async Task Project_members_include_the_people_SYS_assigns_with_role_and_dates()
    {
        Seed(); using var f = Factory();
        var m = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/projects/p1/members");
        var rows = m.GetProperty("members").EnumerateArray().ToDictionary(x => x.GetProperty("employeeId").GetString()!, x => x);
        Assert.Equal(3, rows.Count);
        Assert.Equal("Thành viên dự án (CHUYÊN VIÊN CÔNG TRƯỜNG)", rows["e-5"].GetProperty("role").GetString());
        Assert.StartsWith("2026-11-01", rows["e-5"].GetProperty("from").GetString());
        Assert.StartsWith("2026-12-31", rows["e-5"].GetProperty("to").GetString());
        Assert.Equal("Quản lý dự án · Thành viên dự án (KD PHỤ TRÁCH DA/QLDA)", rows["e-1"].GetProperty("role").GetString());   // manager and member, listed once
        Assert.False(rows["e-8"].GetProperty("inRoster").GetBoolean());
        Assert.Equal(3, m.GetProperty("sysListed").GetInt32());
    }

    [Fact]
    public async Task A_person_SYS_assigns_to_a_project_sees_it_on_their_page_even_when_not_manager_or_in_a_group()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var d = await c.GetFromJsonAsync<JsonElement>("/api/sys/employees/e-5");
        var p = Assert.Single(d.GetProperty("projects").EnumerateArray());   // the record for an unsynced project (p-gone) is ignored
        Assert.Equal("P-1", p.GetProperty("code").GetString());
        Assert.Equal("Thành viên dự án (CHUYÊN VIÊN CÔNG TRƯỜNG)", p.GetProperty("role").GetString());
        Assert.Equal(1, d.GetProperty("employee").GetProperty("load").GetProperty("projects").GetInt32());
        Assert.Equal(0, d.GetProperty("employee").GetProperty("load").GetProperty("projectsManaged").GetInt32());
        var outsider = await c.GetFromJsonAsync<JsonElement>("/api/sys/employees/e-8");   // not in the department list, but a project participant
        Assert.Equal("P-1", outsider.GetProperty("projects")[0].GetProperty("code").GetString());
    }
}

public class EmployeeTimelineApiTests : IDisposable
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
            R("employee", "e-5", """{"EmployeeId":"e-5","EmployeeName":"Thành","EmployeeCode":"NV5"}"""),
            R("project", "p1", """{"Id":"p1","Code":"P-1","Name":"One","DateFrom":"2026-08-01T00:00:00","DateTo":"2026-12-31T00:00:00"}"""),
            R("project", "p2", """{"Id":"p2","Code":"P-2","Name":"Two","ManageId":"e-5","TenNguoiPhutrach":"Sales Person","NguoiPhuTrachQLDA":"Thành","DateFrom":"2026-10-01T00:00:00","DateTo":"2026-11-15T00:00:00"}"""),
            R("project", "p3", """{"Id":"p3","Code":"P-3","Name":"Three","ManageId":"e-5","NguoiPhuTrachQLDA":"Thành"}"""),
            R("project_employee", "p1", """{"ProjectId":"p1","Members":[{"EmployeeId":"e-5","EmployeeName":"Thành","RoleName":"CHUYÊN VIÊN","StartTime":"2026-11-01T00:00:00","EndTime":"2026-12-31T00:00:00"}]}"""),
            R("solution", "s1", """{"Id":"s1","Code":"GP-1","Name":"Sol","ReceiverId":"e-5","RecieverName":"Thành","PlanStartDate":"2026-11-03T00:00:00","PlanDueDate":"2026-11-20T00:00:00"}"""));
        c.SaveChanges();
    }

    [Fact]
    public async Task The_timeline_uses_the_persons_assignment_period_then_the_project_span_and_counts_overlap()
    {
        Seed(); using var f = Factory();
        var d = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/employees/e-5");
        var tl = d.GetProperty("timeline");
        var rows = tl.GetProperty("entries").EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, x => x);
        Assert.Equal(3, rows.Count);
        Assert.Equal(("2026-11-01", "2026-12-31"), (rows["P-1"].GetProperty("from").GetString(), rows["P-1"].GetProperty("to").GetString()));   // own assignment period, not the project's
        Assert.StartsWith("StartTime", rows["P-1"].GetProperty("basis").GetString());
        Assert.Equal(("2026-10-01", "2026-11-15"), (rows["P-2"].GetProperty("from").GetString(), rows["P-2"].GetProperty("to").GetString()));
        Assert.Equal(("solution", "2026-11-03"), (rows["GP-1"].GetProperty("kind").GetString(), rows["GP-1"].GetProperty("from").GetString()));
        Assert.Equal(1, tl.GetProperty("withoutDates").GetInt32());                  // P-3 has no dates: counted, not drawn
        Assert.Equal(3, tl.GetProperty("peakConcurrent").GetInt32());                // week of 2026-11-09: P-1, P-2 and GP-1 overlap
        Assert.Equal("2026-11-02", tl.GetProperty("peakWeek").GetString());
        Assert.Equal("P-2", tl.GetProperty("entries")[0].GetProperty("code").GetString());   // ordered by start date
    }

    [Fact]
    public async Task A_requirement_and_the_persons_solution_for_it_are_one_bar_from_receipt_to_solution_due()
    {
        Seed();
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        using (var c = _db.NewContext())
        {
            SysRecord R(string ds, string id, string json) => new() { Dataset = ds, SysId = id, PayloadJson = json, PayloadHash = ds + id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t };
            const string dates = "\"ReceiverId\":\"e-5\",\"RecieverName\":\"Thành\"";
            c.SysRecords.AddRange(
                R("customer_requirement", "r1", "{\"Id\":\"r1\",\"Code\":\"YC-1\",\"ReceiptDate\":\"2026-10-20T00:00:00\",\"PlanFinishDate\":\"2026-11-25T00:00:00\"," + dates.Replace("Receiver", "Reciever").Replace("RecieverId", "Reciever") + "}"),
                R("solution", "s2", "{\"Id\":\"s2\",\"Code\":\"GP-2\",\"CustomerRequirementId\":\"r1\",\"PlanStartDate\":\"2026-11-01T00:00:00\",\"PlanDueDate\":\"2026-11-10T00:00:00\"," + dates + "}"));
            c.SaveChanges();
        }
        using var f = Factory();
        var d = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/employees/e-5");
        var rows = d.GetProperty("timeline").GetProperty("entries").EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!, x => x);
        Assert.False(rows.ContainsKey("YC-1"));
        Assert.Equal(("2026-10-20", "2026-11-10", "YC-1"), (rows["GP-2"].GetProperty("from").GetString(), rows["GP-2"].GetProperty("to").GetString(), rows["GP-2"].GetProperty("requirementCode").GetString()));
        Assert.Single(d.GetProperty("requirements").EnumerateArray());   // the lists below the chart keep both
    }

    [Fact]
    public async Task ManageId_is_named_with_NguoiPhuTrachQLDA_not_TenNguoiPhutrach()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var d = await c.GetFromJsonAsync<JsonElement>("/api/sys/employees/e-5");
        Assert.DoesNotContain("Sales Person", d.GetProperty("employee").GetProperty("nameVariants").EnumerateArray().Select(x => x.GetString()));
        var m = await c.GetFromJsonAsync<JsonElement>("/api/sys/projects/p2/members");
        Assert.Equal("Thành", m.GetProperty("members")[0].GetProperty("name").GetString());
    }
}
