using System.Net.Http.Json;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using R = ETEK.DeploymentManagement.Infrastructure.Sync.ProvisionalStatusRules;

namespace ETEK.DeploymentManagement.IntegrationTests;

/// <summary>PROVISIONAL late / done / not-done rules. Dates evaluated in Asia/Ho_Chi_Minh; "today" below is 2026-12-02 (VN).</summary>
public class StatusRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 3, 0, 0, TimeSpan.Zero);   // 10:00 VN on 2026-12-02

    // ---- plan items ----
    [Fact] public void Plan_item_at_100_percent_is_completed_even_when_long_past_due() =>
        Assert.Equal((R.Completed, 0), R.PlanItem("100", "3", "2020-01-01T00:00:00", Now));

    [Theory]
    [InlineData("0", "1", "2026-11-29T00:00:00", 3)]
    [InlineData("58", "2", "2026-12-01T00:00:00", 1)]
    [InlineData("99", "3", "2026-11-02T00:00:00", 30)]    // 99% is not done
    public void Plan_item_below_100_and_past_due_is_overdue_with_calendar_days(string done, string status, string due, int days) =>
        Assert.Equal((R.Overdue, days), R.PlanItem(done, status, due, Now));

    [Fact] public void Plan_item_due_today_and_not_done_is_due_today() => Assert.Equal((R.DueToday, 0), R.PlanItem("10", "2", "2026-12-02T00:00:00", Now));
    [Fact] public void Plan_item_with_future_due_is_not_due() => Assert.Equal((R.NotDue, 0), R.PlanItem("0", "1", "2026-12-03T00:00:00", Now));
    [Fact] public void Plan_item_without_due_date_is_unknown_not_guessed() => Assert.Equal((R.Unknown, 0), R.PlanItem("20", "2", null, Now));
    [Fact] public void Plan_item_with_unparsable_progress_is_not_done() => Assert.Equal(R.Overdue, R.PlanItem("n/a", "2", "2026-01-01T00:00:00", Now).State);

    [Fact] public void Status_4_is_excluded_because_its_meaning_is_unconfirmed() =>
        Assert.Equal((R.Excluded, 0), R.PlanItem("0", "4", "2020-01-01T00:00:00", Now));

    [Fact]
    public void Day_boundary_follows_Vietnam_time()
    {
        // 17:30 UTC on 1 Dec is already 2 Dec in Vietnam: an item due 1 Dec is 1 day overdue.
        Assert.Equal((R.Overdue, 1), R.PlanItem("0", "1", "2026-12-01T00:00:00", new DateTimeOffset(2026, 12, 1, 17, 30, 0, TimeSpan.Zero)));
        Assert.Equal((R.DueToday, 0), R.PlanItem("0", "1", "2026-12-01T00:00:00", new DateTimeOffset(2026, 12, 1, 16, 59, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void InternalStatus_is_not_an_input_of_the_rules()
    {
        foreach (var m in typeof(R).GetMethods().Where(m => m.Name is "PlanItem" or "Solution"))
            Assert.DoesNotContain(m.GetParameters(), p => p.Name!.Contains("internal", StringComparison.OrdinalIgnoreCase));
    }

    // ---- solutions ----
    [Fact] public void Solution_with_actual_date_is_completed_even_if_finished_after_plan() =>
        Assert.Equal((R.Completed, 0), R.Solution("4", "2026-05-01T00:00:00", "2026-06-01T10:00:00", Now));

    [Fact] public void Solution_past_plan_without_actual_is_overdue() =>
        Assert.Equal((R.Overdue, 5), R.Solution("3", "2026-11-27T00:00:00", null, Now));

    [Theory] [InlineData("6")] [InlineData("7")]
    public void Solution_status_6_and_7_are_excluded_so_a_possibly_cancelled_item_is_never_reported_late(string status) =>
        Assert.Equal((R.Excluded, 0), R.Solution(status, "2020-01-01T00:00:00", null, Now));

    [Fact] public void Solution_whose_requirement_is_done_in_SYS_is_completed_even_without_actual_date() =>
        Assert.Equal((R.Completed, 0), R.Solution("5", "2025-05-20T00:00:00", null, Now, requirementDone: true));

    [Theory]
    [InlineData("4")]
    [InlineData("5")]
    public void Solution_status_4_and_5_are_completed_even_when_SYS_left_ActualDueDate_empty(string status) =>
        Assert.Equal((R.Completed, 0), R.Solution(status, "2026-07-31T00:00:00", null, Now));

    [Fact] public void Solution_with_future_plan_is_not_due() => Assert.Equal((R.NotDue, 0), R.Solution("1", "2027-01-01T00:00:00", null, Now));
    [Fact] public void Solution_without_plan_date_is_unknown() => Assert.Equal((R.Unknown, 0), R.Solution("1", null, null, Now));

    // ---- project summary from plan items ----
    private static PlanItemDto I(string state, string? done) =>
        new(null, null, null, null, null, null, null, null, null, done, null, null, null, null, null, null, null, state, 0);

    [Fact] public void Project_without_plan_is_NoPlan() => Assert.Equal("NoPlan", R.Project([]).State);
    [Fact] public void Project_with_only_excluded_items_is_Unknown() => Assert.Equal("Unknown", R.Project([I(R.Excluded, "0")]).State);

    [Fact]
    public void Project_with_any_overdue_item_is_HasOverdue_and_counts_add_up()
    {
        var s = R.Project([I(R.Completed, "100"), I(R.Overdue, "0"), I(R.NotDue, "40"), I(R.NotDue, "0"), I(R.Excluded, "0")]);
        Assert.Equal("HasOverdue", s.State);
        Assert.Equal((5, 1, 1, 1, 1, 1), (s.Total, s.Done, s.InProgress, s.NotStarted, s.Overdue, s.Excluded));
        Assert.Equal(s.Total, s.Done + s.InProgress + s.NotStarted + s.Overdue + s.Excluded);
    }

    [Fact] public void Project_with_all_counted_items_done_is_Completed() => Assert.Equal("Completed", R.Project([I(R.Completed, "100"), I(R.Completed, "100"), I(R.Excluded, "0")]).State);
    [Fact] public void Project_with_some_progress_and_nothing_overdue_is_InProgress() => Assert.Equal("InProgress", R.Project([I(R.Completed, "100"), I(R.NotDue, "0")]).State);
    [Fact] public void Project_where_nothing_has_started_is_NotStarted() => Assert.Equal("NotStarted", R.Project([I(R.NotDue, "0"), I(R.Unknown, "0")]).State);
}

public class StatusApiTests : IDisposable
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

    // Far-past / far-future dates keep the expected state independent of the day the tests run.
    private void Seed()
    {
        using var c = _db.NewContext();
        var t = new DateTime(2026, 12, 2, 3, 0, 0, DateTimeKind.Utc);
        SysRecord R2(string ds, string id, string json) => new() { Dataset = ds, SysId = id, PayloadJson = json, PayloadHash = ds + id, FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t };
        c.SysRecords.AddRange(
            R2("project", "pA", """{"Id":"pA","Code":"A-LATE","Name":"Has overdue","Status":"1"}"""),
            R2("project", "pB", """{"Id":"pB","Code":"B-DONE","Name":"All done","Status":"1"}"""),
            R2("project", "pC", """{"Id":"pC","Code":"C-NONE","Name":"No plan","Status":"5"}"""),
            R2("project_plan", "pA", """[{"Id":"a1","PlanName":"Late A","ResponsiblePersionName":"Ann","DoneRatio":10,"Status":2,"PlanDueDate":"2020-02-01T00:00:00","InternalStatus":"OK"},{"Id":"a2","PlanName":"Finished A","DoneRatio":100,"Status":3,"PlanDueDate":"2020-01-01T00:00:00","InternalStatus":"QUÁ HẠN HOÀN THÀNH"},{"Id":"a3","PlanName":"Future A","DoneRatio":0,"Status":1,"PlanDueDate":"2099-01-01T00:00:00"},{"Id":"a4","PlanName":"Cancelled?","DoneRatio":0,"Status":4,"PlanDueDate":"2020-03-01T00:00:00"}]"""),
            R2("project_plan", "pB", """[{"Id":"b1","PlanName":"Done B","DoneRatio":100,"Status":3,"PlanDueDate":"2020-05-01T00:00:00"}]"""),
            R2("solution", "s1", """{"Id":"s1","Code":"S-LATE","Name":"late","Status":3,"PlanDueDate":"2020-01-01T00:00:00","ActualDueDate":null}"""),
            R2("solution", "s2", """{"Id":"s2","Code":"S-DONE","Name":"done","Status":4,"PlanDueDate":"2020-01-01T00:00:00","ActualDueDate":"2020-02-01T10:00:00"}"""),
            R2("solution", "s3", """{"Id":"s3","Code":"S-CANCEL","Name":"cancelled?","Status":6,"PlanDueDate":"2020-01-01T00:00:00","ActualDueDate":null}"""),
            R2("solution", "s4", """{"Id":"s4","Code":"S-FUTURE","Name":"future","Status":1,"PlanDueDate":"2099-01-01T00:00:00","ActualDueDate":null}"""));
        c.SaveChanges();
    }

    private static string[] Codes(JsonElement list, string prop = "code") =>
        list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty(prop).GetString()!).ToArray();

    [Fact]
    public async Task Projects_carry_a_plan_based_state_and_can_be_filtered_by_it()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var all = await c.GetFromJsonAsync<JsonElement>("/api/sys/projects");
        var a = all.GetProperty("items").EnumerateArray().First(i => i.GetProperty("code").GetString() == "A-LATE").GetProperty("plan");
        Assert.Equal("HasOverdue", a.GetProperty("state").GetString());
        Assert.Equal((4, 1, 0, 1, 1, 1), (a.GetProperty("total").GetInt32(), a.GetProperty("done").GetInt32(), a.GetProperty("inProgress").GetInt32(), a.GetProperty("notStarted").GetInt32(), a.GetProperty("overdue").GetInt32(), a.GetProperty("excluded").GetInt32()));
        Assert.Equal(["A-LATE"], Codes(await c.GetFromJsonAsync<JsonElement>("/api/sys/projects?state=HasOverdue")));
        Assert.Equal(["B-DONE"], Codes(await c.GetFromJsonAsync<JsonElement>("/api/sys/projects?state=Completed")));
        Assert.Equal(["C-NONE"], Codes(await c.GetFromJsonAsync<JsonElement>("/api/sys/projects?state=NoPlan")));
    }

    [Fact]
    public async Task Solutions_are_classified_by_dates_not_by_the_unverified_status_labels()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        Assert.Equal(["S-LATE"], Codes(await c.GetFromJsonAsync<JsonElement>("/api/sys/solutions?state=Overdue")));
        Assert.Equal(["S-DONE"], Codes(await c.GetFromJsonAsync<JsonElement>("/api/sys/solutions?state=Completed")));
        Assert.Equal(["S-CANCEL"], Codes(await c.GetFromJsonAsync<JsonElement>("/api/sys/solutions?state=Excluded")));
        Assert.Equal(["S-FUTURE"], Codes(await c.GetFromJsonAsync<JsonElement>("/api/sys/solutions?state=NotDue")));
        var late = (await c.GetFromJsonAsync<JsonElement>("/api/sys/solutions?state=Overdue")).GetProperty("items")[0];
        Assert.True(late.GetProperty("daysOverdue").GetInt32() > 2000);
        Assert.Equal("3", late.GetProperty("statusRaw").GetString());   // raw SYS status is still shown next to the derived state
    }

    [Fact]
    public async Task Plan_items_list_spans_projects_and_overdue_ones_come_first_oldest_deadline_first()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var overdue = await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-items?state=Overdue");
        Assert.Equal(1, overdue.GetProperty("total").GetInt32());
        var row = overdue.GetProperty("items")[0];
        Assert.Equal("A-LATE", row.GetProperty("projectCode").GetString());
        Assert.Equal("Late A", row.GetProperty("item").GetProperty("planName").GetString());
        Assert.Equal("Ann", row.GetProperty("item").GetProperty("responsiblePersonName").GetString());
        Assert.Equal("Overdue", row.GetProperty("item").GetProperty("state").GetString());

        var all = await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-items?pageSize=50");
        Assert.Equal(5, all.GetProperty("total").GetInt32());
        var dues = all.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("item").GetProperty("planDueDate").GetString()).ToArray();
        Assert.Equal(dues.OrderBy(x => x, StringComparer.Ordinal), dues);                       // default: earliest due first
        Assert.Equal(["b1"], (await c.GetFromJsonAsync<JsonElement>("/api/sys/plan-items?projectId=pB")).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("item").GetProperty("id").GetString()!).ToArray());
    }

    [Fact]
    public async Task InternalStatus_is_displayed_but_never_decides_the_state()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        var plan = await c.GetFromJsonAsync<JsonElement>("/api/sys/projects/pA/plan");
        var byId = plan.GetProperty("items").EnumerateArray().ToDictionary(i => i.GetProperty("id").GetString()!);
        Assert.Equal("Overdue", byId["a1"].GetProperty("state").GetString());          // InternalStatus "OK" but 10% and past due
        Assert.Equal("Completed", byId["a2"].GetProperty("state").GetString());        // InternalStatus says overdue but 100% done
        Assert.Equal("QUÁ HẠN HOÀN THÀNH", byId["a2"].GetProperty("internalStatusRaw").GetString());
        Assert.Equal("Excluded", byId["a4"].GetProperty("state").GetString());
    }

    [Fact]
    public async Task Summary_state_series_add_up_and_carry_the_rule_version()
    {
        Seed(); using var f = Factory();
        var s = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/summary");
        Assert.Equal(R.Version, s.GetProperty("ruleVersion").GetString());
        Assert.Equal(3, s.GetProperty("projectsByState").EnumerateArray().Sum(b => b.GetProperty("count").GetInt32()));
        Assert.Equal(4, s.GetProperty("solutionsByState").EnumerateArray().Sum(b => b.GetProperty("count").GetInt32()));
        Assert.Equal(5, s.GetProperty("planItemsByState").EnumerateArray().Sum(b => b.GetProperty("count").GetInt32()));
    }
}
