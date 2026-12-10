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

/// <summary>
/// Employees (department list + people appearing by a real EMPLOYEE id) and plan assignees (SYS USER ACCOUNT ids, a different id space).
/// Fixtures use the real field names with invented values.
/// </summary>
public class EmployeeTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private WebApplicationFactory<Program> Factory(bool anonymous = true) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Testing");
        b.UseSetting("Database:MigrateOnStartup", "false");
        b.UseSetting("Access:AllowAnonymousRead", anonymous.ToString());
        b.ConfigureServices(s => { s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext()); });
    });

    private void Seed()
    {
        using var c = _db.NewContext();
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        SysRecord R(string ds, string id, string json) => new() { Dataset = ds, SysId = id, PayloadJson = json, PayloadHash = ds + id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t };
        c.SysRecords.AddRange(
            // e-1 manages p1 and receives a late + a done solution and a requirement; e-2 manages p2; e-9 only appears as a requirement receiver (unnamed)
            R("project", "p1", """{"Id":"p1","Code":"P-1","Name":"One","ManageId":"e-1","NguoiPhuTrachQLDA":"Nguyen Van A"}"""),
            R("project", "p2", """{"Id":"p2","Code":"P-2","Name":"Two","ManageId":"e-2","NguoiPhuTrachQLDA":"Tran Thi B"}"""),
            R("solution", "s1", """{"Id":"s1","Code":"S-1","Name":"late","Status":3,"PlanDueDate":"2020-01-01T00:00:00","ReceiverId":"e-1","RecieverName":"Nguyen Van A"}"""),
            R("solution", "s2", """{"Id":"s2","Code":"S-2","Name":"done","Status":4,"PlanDueDate":"2020-01-01T00:00:00","ActualDueDate":"2020-02-01T00:00:00","ReceiverId":"e-1","RecieverName":"nguyen van a"}"""),
            R("customer_requirement", "r1", """{"Id":"r1","Code":"Y-1","Name":"req","Reciever":"e-1","RecieverName":"Nguyen Van A"}"""),
            R("customer_requirement", "r2", """{"Id":"r2","Code":"Y-2","Name":"req2","Reciever":"e-9","RecieverName":null,"EmployeeId":"u-creator"}"""),
            // plan items are assigned to USER ACCOUNT ids (u-*), a different id space: i1 u-1 overdue; i2 u-1+u-3 done (comma-joined names);
            // i3 unassigned; i4 u-3 future; i5 u-3 status 4
            R("project_plan", "p1", """[{"Id":"i1","PlanName":"A","DoneRatio":10,"Status":2,"PlanDueDate":"2020-02-01T00:00:00","MainUserId":"u-1","ListIdUserId":["u-1"],"ResponsiblePersionName":"a.nv"},{"Id":"i2","PlanName":"B","DoneRatio":100,"Status":3,"PlanDueDate":"2020-01-01T00:00:00","MainUserId":"u-1","ListIdUserId":["u-1","u-3"],"ResponsiblePersionName":"a.nv, c.tt"},{"Id":"i3","PlanName":"C","DoneRatio":0,"Status":1,"PlanDueDate":"2020-03-01T00:00:00","MainUserId":null,"ListIdUserId":[]},{"Id":"i4","PlanName":"D","DoneRatio":0,"Status":1,"PlanDueDate":"2099-01-01T00:00:00","MainUserId":"u-3","ListIdUserId":["u-3"],"ResponsiblePersionName":"c.tt"},{"Id":"i5","PlanName":"E","DoneRatio":0,"Status":4,"PlanDueDate":"2020-03-01T00:00:00","MainUserId":"u-3","ListIdUserId":["u-3"],"ResponsiblePersionName":"c.tt"}]"""));
        c.SaveChanges();
    }

    private static JsonElement Find(JsonElement list, string id) => list.GetProperty("items").EnumerateArray().First(e => e.GetProperty("id").GetString() == id);

    // ---------------- employees ----------------
    [Fact]
    public async Task Employees_come_only_from_real_employee_ids_and_plan_user_accounts_are_never_merged_in()
    {
        Seed(); using var f = Factory();
        var l = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/employees?pageSize=50");
        Assert.Equal(["e-1", "e-2", "e-9"], l.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()!).OrderBy(x => x).ToArray());
        Assert.DoesNotContain("u-1", await f.CreateClient().GetStringAsync("/api/sys/employees?pageSize=50"));   // user-account ids stay out
        Assert.DoesNotContain("u-creator", await f.CreateClient().GetStringAsync("/api/sys/employees?pageSize=50"));
    }

    [Fact]
    public async Task Employee_load_counts_linked_projects_solutions_requirements_with_provisional_states()
    {
        Seed(); using var f = Factory();
        var l = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/employees?pageSize=50");
        var a = Find(l, "e-1").GetProperty("load");
        Assert.Equal((1, 2, 1, 1), (a.GetProperty("projects").GetInt32(), a.GetProperty("solutions").GetInt32(), a.GetProperty("requirements").GetInt32(), a.GetProperty("solutionsOverdue").GetInt32()));
        Assert.False(a.TryGetProperty("planItems", out _));            // plan counts are NOT attributed to employees
    }

    [Fact]
    public async Task Names_use_the_most_frequent_spelling_and_unknown_names_stay_unknown()
    {
        Seed(); using var f = Factory();
        var l = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/employees?pageSize=50");
        Assert.Equal("Nguyen Van A", Find(l, "e-1").GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, Find(l, "e-9").GetProperty("name").ValueKind);
    }

    [Fact]
    public async Task Sources_say_how_each_person_was_identified()
    {
        Seed(); using var f = Factory();
        var l = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/employees?pageSize=50");
        Assert.Equal(["project.ManageId", "requirement.Reciever", "solution.ReceiverId"], Find(l, "e-1").GetProperty("sources").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.Equal(["requirement.Reciever"], Find(l, "e-9").GetProperty("sources").EnumerateArray().Select(x => x.GetString()!).ToArray());
    }

    [Fact]
    public async Task Employee_list_is_ordered_by_name_never_by_workload_and_unnamed_people_come_last()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var asc = (await c.GetFromJsonAsync<JsonElement>("/api/sys/employees?pageSize=50")).GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToArray();
        Assert.Equal(["e-1", "e-2", "e-9"], asc);                       // Nguyen Van A, Tran Thi B, (unnamed)
        var desc = (await c.GetFromJsonAsync<JsonElement>("/api/sys/employees?pageSize=50&dir=desc")).GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToArray();
        Assert.Equal(["e-2", "e-1", "e-9"], desc);
        var tryRank = (await c.GetFromJsonAsync<JsonElement>("/api/sys/employees?pageSize=50&sort=solutionsOverdue&dir=desc")).GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToArray();
        Assert.Equal(desc, tryRank);                                    // a ranking request is ignored
    }

    [Fact]
    public async Task Employee_search_and_detail()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        Assert.Equal(1, (await c.GetFromJsonAsync<JsonElement>("/api/sys/employees?q=tran")).GetProperty("total").GetInt32());
        Assert.Equal(1, (await c.GetFromJsonAsync<JsonElement>("/api/sys/employees?q=e-9")).GetProperty("total").GetInt32());
        var d = await c.GetFromJsonAsync<JsonElement>("/api/sys/employees/e-1");
        Assert.Equal(["P-1"], d.GetProperty("projects").EnumerateArray().Select(x => x.GetProperty("code").GetString()!).ToArray());
        Assert.Equal(["S-1", "S-2"], d.GetProperty("solutions").EnumerateArray().Select(x => x.GetProperty("code").GetString()!).ToArray());
        Assert.Equal("Overdue", d.GetProperty("solutions")[0].GetProperty("state").GetString());
        Assert.Equal(["Y-1"], d.GetProperty("requirements").EnumerateArray().Select(x => x.GetProperty("code").GetString()!).ToArray());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/sys/employees/u-1")).StatusCode);   // a user-account id is not an employee
    }

    // ---------------- plan assignees (user accounts) ----------------
    [Fact]
    public async Task Plan_assignees_are_grouped_by_user_account_id_with_provisional_state_counts()
    {
        Seed(); using var f = Factory();
        var l = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/plan-assignees?pageSize=50");
        Assert.Equal(["u-1", "u-3"], l.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()!).OrderBy(x => x).ToArray());
        var u1 = Find(l, "u-1").GetProperty("load");
        Assert.Equal((2, 1, 1, 0, 0), (u1.GetProperty("planItems").GetInt32(), u1.GetProperty("planDone").GetInt32(), u1.GetProperty("planOverdue").GetInt32(), u1.GetProperty("planOpen").GetInt32(), u1.GetProperty("planExcluded").GetInt32()));
        var u3 = Find(l, "u-3").GetProperty("load");   // i2 done (shared), i4 not due, i5 excluded
        Assert.Equal((3, 1, 0, 1, 1), (u3.GetProperty("planItems").GetInt32(), u3.GetProperty("planDone").GetInt32(), u3.GetProperty("planOverdue").GetInt32(), u3.GetProperty("planOpen").GetInt32(), u3.GetProperty("planExcluded").GetInt32()));
    }

    [Fact]
    public async Task A_comma_joined_multi_assignee_name_is_never_attributed_to_one_account()
    {
        Seed(); using var f = Factory();
        var l = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/plan-assignees?pageSize=50");
        Assert.Equal("a.nv", Find(l, "u-1").GetProperty("name").GetString());
        Assert.Equal("c.tt", Find(l, "u-3").GetProperty("name").GetString());
        Assert.DoesNotContain(l.GetProperty("items").EnumerateArray().SelectMany(e => e.GetProperty("nameVariants").EnumerateArray().Select(v => v.GetString()!)), v => v.Contains(','));
    }

    [Fact]
    public async Task Plan_assignee_list_is_ordered_by_name_only()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var asc = (await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-assignees?pageSize=50")).GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToArray();
        Assert.Equal(["u-1", "u-3"], asc);
        var ranked = (await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-assignees?pageSize=50&sort=planOverdue&dir=desc")).GetProperty("items").EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToArray();
        Assert.Equal(["u-3", "u-1"], ranked);                            // dir=desc reverses the NAME order; sort=planOverdue has no effect
    }

    [Fact]
    public async Task Plan_items_can_be_filtered_by_assignee_account_including_co_assignees()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        static string[] Ids(JsonElement l) => l.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("item").GetProperty("id").GetString()!).OrderBy(x => x).ToArray();
        Assert.Equal(["i1", "i2"], Ids(await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-items?assigneeId=u-1")));
        Assert.Equal(["i2", "i4", "i5"], Ids(await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-items?assigneeId=u-3")));
        Assert.Equal(["i1"], Ids(await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-items?assigneeId=u-1&state=Overdue")));
        Assert.Empty(Ids(await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-items?assigneeId=e-1")));   // an employee id matches no plan item
    }

    // ---------------- access ----------------
    [Theory]
    [InlineData("/api/sys/employees")]
    [InlineData("/api/sys/employees/e-1")]
    [InlineData("/api/sys/plan-assignees")]
    public async Task These_endpoints_follow_the_same_access_rules_as_other_reads(string url)
    {
        Seed(); using var f = Factory(anonymous: false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Empty_mirror_gives_empty_lists()
    {
        using var f = Factory(); var c = f.CreateClient();
        Assert.Equal(0, (await c.GetFromJsonAsync<JsonElement>("/api/sys/employees")).GetProperty("total").GetInt32());
        Assert.Equal(0, (await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-assignees")).GetProperty("total").GetInt32());
    }
}
