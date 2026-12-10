using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ETEK.DeploymentManagement.IntegrationTests;

/// <summary>Detail pages reached from the employee screen: one solution, one customer requirement (with its solutions).</summary>
public class DetailEndpointTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private WebApplicationFactory<Program> Factory(bool anonymous = true) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Testing");
        b.UseSetting("Database:MigrateOnStartup", "false");
        b.UseSetting("Access:AllowAnonymousRead", anonymous ? "true" : "false");
        b.ConfigureServices(s => { s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext()); });
    });

    private void Seed()
    {
        using var c = _db.NewContext();
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        SysRecord R(string ds, string id, string json) => new() { Dataset = ds, SysId = id, PayloadJson = json, PayloadHash = ds + id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t };
        c.SysRecords.AddRange(
            R("customer_requirement", "r1", """{"Id":"r1","Code":"Y-1","Name":"Req one","Reciever":"e-1","RecieverName":"An","ListSolution":[{},{}]}"""),
            R("solution", "s1", """{"Id":"s1","Code":"S-1","Name":"Sol one","ReceiverId":"e-1","RecieverName":"An","CustomerRequirementId":"r1","CustomerRequirementCode":"Y-1","PlanDueDate":"2026-01-01T00:00:00","Status":"3","ListProjectSolution":[{"ProjectId":"p1","ProjectCode":"P-1","ProjectName":"One"}]}"""),
            // same CODE as r1 but a different requirement id: must NOT be joined by code
            R("solution", "s2", """{"Id":"s2","Code":"S-2","Name":"Sol two","CustomerRequirementId":"other","CustomerRequirementCode":"Y-1"}"""));
        c.SaveChanges();
    }

    [Fact]
    public async Task Solution_detail_returns_the_record_with_its_project_links()
    {
        Seed(); using var f = Factory();
        var s = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/solutions/s1");
        Assert.Equal("S-1", s.GetProperty("code").GetString());
        Assert.Equal("r1", s.GetProperty("customerRequirementId").GetString());
        Assert.Equal("p1", s.GetProperty("projects")[0].GetProperty("projectId").GetString());
        Assert.Equal("Overdue", s.GetProperty("state").GetString());
    }

    [Fact]
    public async Task Solution_detail_carries_extra_fields_but_the_list_does_not()
    {
        using (var c = _db.NewContext())
        {
            var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
            c.SysRecords.Add(new SysRecord { Dataset = "solution", SysId = "s9", PayloadHash = "h", FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t,
                PayloadJson = """{"Id":"s9","Code":"S-9","Name":"N","Description":"Mo ta","PetitionerName":"Pham A","SolutionGroupName":"AUTOMOTIVE","Has2D":false,"HasFCM":true,"TrangThaiDuyetDuToan":"1","Price":0}""" });
            c.SaveChanges();
        }
        using var f = Factory(); var cl = f.CreateClient();
        var e = (await cl.GetFromJsonAsync<JsonElement>("/api/sys/solutions/s9")).GetProperty("extra");
        Assert.Equal("Mo ta", e.GetProperty("description").GetString());
        Assert.Equal("AUTOMOTIVE", e.GetProperty("solutionGroupName").GetString());
        Assert.Equal("true", e.GetProperty("documentFlags").GetProperty("HasFCM").GetString()!.ToLowerInvariant());
        var list = await cl.GetFromJsonAsync<JsonElement>("/api/sys/solutions?q=S-9");
        Assert.Equal(JsonValueKind.Null, list.GetProperty("items")[0].GetProperty("extra").ValueKind);
    }

    [Fact]
    public async Task Requirement_detail_lists_solutions_by_requirement_id_not_by_code()
    {
        Seed(); using var f = Factory();
        var d = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/customer-requirements/r1");
        Assert.Equal("Y-1", d.GetProperty("requirement").GetProperty("code").GetString());
        Assert.Equal(["s1"], d.GetProperty("solutions").EnumerateArray().Select(x => x.GetProperty("id").GetString()!).ToArray());
    }

    [Fact]
    public async Task Summary_carries_requirement_solution_counts_and_overdue_by_project()
    {
        Seed();
        using (var c = _db.NewContext())
        {
            var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
            c.SysRecords.AddRange(
                new SysRecord { Dataset = "project", SysId = "p1", PayloadHash = "h1", FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t, PayloadJson = """{"Id":"p1","Code":"P-1","Name":"One"}""" },
                new SysRecord { Dataset = "project_plan", SysId = "p1", PayloadHash = "h2", FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t,
                    PayloadJson = """[{"Id":"a","PlanName":"x","DoneRatio":0,"Status":1,"PlanDueDate":"2020-01-01T00:00:00"},{"Id":"b","PlanName":"y","DoneRatio":100,"Status":1,"PlanDueDate":"2020-01-01T00:00:00"}]""" });
            c.SaveChanges();
        }
        using var f = Factory();
        var s = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/summary");
        var byCount = s.GetProperty("requirementsBySolutionCount").EnumerateArray().ToDictionary(b => b.GetProperty("key").GetString()!, b => b.GetProperty("count").GetInt32());
        Assert.Equal(1, byCount["2"]);   // r1 lists two solutions
        var overdue = s.GetProperty("planOverdueByProject");
        Assert.Equal("P-1", overdue[0].GetProperty("key").GetString());
        Assert.Equal(1, overdue[0].GetProperty("count").GetInt32());   // only the not-done item counts
        Assert.Equal(2, s.GetProperty("solutionsByProjectLink").GetArrayLength());
    }

    [Fact]
    public async Task People_and_assignee_summaries_are_group_distributions()
    {
        Seed();
        using (var c = _db.NewContext())
        {
            var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
            c.SysRecords.AddRange(
                new SysRecord { Dataset = "employee", SysId = "e-1", PayloadHash = "h3", FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t, PayloadJson = """{"EmployeeId":"e-1","EmployeeName":"An","EmployeeCode":"NV1"}""" },
                new SysRecord { Dataset = "employee", SysId = "e-2", PayloadHash = "h4", FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t, PayloadJson = """{"EmployeeId":"e-2","EmployeeName":"Binh","EmployeeCode":"NV2"}""" },
                new SysRecord { Dataset = "project_plan", SysId = "p9", PayloadHash = "h5", FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t,
                    PayloadJson = """[{"Id":"a","PlanName":"x","DoneRatio":0,"Status":1,"PlanDueDate":"2020-01-01T00:00:00","MainUserId":"u1","ListIdUserId":["u1"]}]""" });
            c.SaveChanges();
        }
        using var f = Factory(); var cl = f.CreateClient();
        var p = await cl.GetFromJsonAsync<JsonElement>("/api/sys/employees/summary");
        Assert.Equal(2, p.GetProperty("roster").GetInt32());
        Assert.Equal(1, p.GetProperty("rosterLinked").GetInt32());     // e-1 receives s1 / r1
        Assert.Equal(1, p.GetProperty("rosterUnlinked").GetInt32());
        var a = await cl.GetFromJsonAsync<JsonElement>("/api/sys/plan-assignees/summary");
        Assert.Equal(1, a.GetProperty("accounts").GetInt32());
        Assert.Equal(1, a.GetProperty("accountsWithOverdue").GetInt32());
    }

    [Fact]
    public async Task Plan_items_are_numbered_depth_first_from_ParentId_even_when_Level_is_zero_and_children_come_first()
    {
        using (var c = _db.NewContext())
        {
            var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
            c.SysRecords.Add(new SysRecord { Dataset = "project_plan", SysId = "pt", PayloadHash = "ht", FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t,
                PayloadJson = """
                [{"Id":"c1","ParentId":"a","Level":0,"PlanName":"child one"},
                 {"Id":"a","ParentId":null,"Level":0,"PlanName":"root A"},
                 {"Id":"b","ParentId":null,"Level":0,"PlanName":"root B"},
                 {"Id":"gc","ParentId":"c1","Level":0,"PlanName":"grandchild"},
                 {"Id":"c2","ParentId":"a","Level":0,"PlanName":"child two"},
                 {"Id":"lost","ParentId":"missing","Level":0,"PlanName":"orphan"},
                 {"Id":"x","ParentId":"y","Level":0,"PlanName":"cycle x"},{"Id":"y","ParentId":"x","Level":0,"PlanName":"cycle y"}]
                """ });
            c.SaveChanges();
        }
        using var f = Factory();
        var items = (await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/projects/pt/plan")).GetProperty("items").EnumerateArray()
            .Select(i => (Name: i.GetProperty("planName").GetString()!, Outline: i.GetProperty("outline").GetString()!, Depth: i.GetProperty("depth").GetInt32(), Kids: i.GetProperty("childCount").GetInt32())).ToList();
        Assert.Equal(8, items.Count);                                    // nothing lost, nothing duplicated
        Assert.Equal(("root A", "1", 0, 2), items[0]);
        Assert.Equal(("child one", "1.1", 1, 1), items[1]);
        Assert.Equal(("grandchild", "1.1.1", 2, 0), items[2]);
        Assert.Equal(("child two", "1.2", 1, 0), items[3]);
        Assert.Equal("2", items[4].Outline);                             // root B
        Assert.Equal("3", items[5].Outline);                             // orphan becomes a root
        Assert.Equal(["cycle x", "cycle y"], items.Skip(6).Select(i => i.Name).ToArray());   // cyclic leftovers still appear once
    }

    [Fact]
    public async Task Unknown_ids_return_404()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/sys/solutions/nope")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/sys/customer-requirements/nope")).StatusCode);
    }

    [Fact]
    public async Task Detail_endpoints_require_authentication_when_anonymous_read_is_off()
    {
        Seed(); using var f = Factory(anonymous: false); var c = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/sys/solutions/s1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/sys/customer-requirements/r1")).StatusCode);
    }
}

/// <summary>Project participation (manager + solution receiver) and the group name on projects.</summary>
public class ParticipationTests : IDisposable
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
            R("employee_group", "g1", """{"Id":"g1","Code":"J03","Name":"NHÓM ĐIỆN CÔNG NGHIỆP 1"}"""),
            R("employee", "e-1", """{"EmployeeId":"e-1","EmployeeName":"An","EmployeeCode":"NV1"}"""),
            R("project", "p1", """{"Id":"p1","Code":"P-1","Name":"One","ManageId":"e-1","EmployeeGroupId":"g1"}"""),
            R("project", "p2", """{"Id":"p2","Code":"P-2","Name":"Two","ManageId":"e-9","EmployeeGroupId":null}"""),
            R("project", "p3", """{"Id":"p3","Code":"P-3","Name":"Three","ManageId":"e-9"}"""),
            // ProjectId is empty in the link (real data); only the code identifies the project. P-9 matches no project.
            R("solution", "s1", """{"Id":"s1","Code":"S-1","Name":"Sol","ReceiverId":"e-1","ListProjectSolution":[{"ProjectId":null,"ProjectCode":"P-2"},{"ProjectId":null,"ProjectCode":"P-1"},{"ProjectId":null,"ProjectCode":"P-9"}]}"""));
        c.SaveChanges();
    }

    [Fact]
    public async Task Project_shows_its_group_name_from_the_synced_group_list()
    {
        Seed(); using var f = Factory(); var cl = f.CreateClient();
        Assert.Equal("NHÓM ĐIỆN CÔNG NGHIỆP 1", (await cl.GetFromJsonAsync<JsonElement>("/api/sys/projects/p1")).GetProperty("employeeGroupName").GetString());
        Assert.Equal(JsonValueKind.Null, (await cl.GetFromJsonAsync<JsonElement>("/api/sys/projects/p2")).GetProperty("employeeGroupName").ValueKind);
    }

    [Fact]
    public async Task Employee_takes_part_in_managed_projects_and_in_projects_of_solutions_they_receive_with_roles()
    {
        Seed(); using var f = Factory();
        var d = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/employees/e-1");
        var roles = d.GetProperty("projects").EnumerateArray().ToDictionary(p => p.GetProperty("id").GetString()!, p => p.GetProperty("role").GetString()!);
        Assert.Equal(2, roles.Count);                                  // P-9 resolves to nothing and is not invented
        Assert.Equal("Quản lý dự án · Nhận giải pháp", roles["p1"]);    // both roles on one project, listed once
        Assert.Equal("Nhận giải pháp", roles["p2"]);
        var load = d.GetProperty("employee").GetProperty("load");
        Assert.Equal(2, load.GetProperty("projects").GetInt32());
        Assert.Equal(1, load.GetProperty("projectsManaged").GetInt32());
    }

    [Fact]
    public async Task Solution_project_links_are_resolved_by_code_so_project_pages_find_their_solutions()
    {
        Seed(); using var f = Factory(); var cl = f.CreateClient();
        var byProject = await cl.GetFromJsonAsync<JsonElement>("/api/sys/solutions?projectId=p2");
        Assert.Equal(1, byProject.GetProperty("total").GetInt32());
        var links = (await cl.GetFromJsonAsync<JsonElement>("/api/sys/solutions/s1")).GetProperty("projects").EnumerateArray().Select(l => l.GetProperty("projectId").GetString()).ToList();
        Assert.Equal(["p2", "p1", null], links);                       // unmatched code stays unresolved
    }
}
