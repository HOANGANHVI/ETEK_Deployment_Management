using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ETEK.DeploymentManagement.IntegrationTests;

/// <summary>Decision D-016: descriptive workload per SYS account + history snapshots. Nothing ranks or scores a person.</summary>
public class SnapshotTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    private static string Plan(params string[] items) => "[" + string.Join(",", items) + "]";
    private static string Item(string id, string due, int done, string? parent = null, string main = "u1") =>
        $$"""{"Id":"{{id}}","ParentId":{{(parent is null ? "null" : "\"" + parent + "\"")}},"PlanName":"{{id}}","DoneRatio":{{done}},"Status":1,"PlanDueDate":"{{due}}T00:00:00","MainUserId":"{{main}}","ListIdUserId":["{{main}}"]}""";

    private void SetPlan(string json)
    {
        using var c = _db.NewContext();
        var t = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var r = c.SysRecords.FirstOrDefault(x => x.Dataset == "project_plan" && x.SysId == "p1");
        if (r is null) c.SysRecords.Add(new SysRecord { Dataset = "project_plan", SysId = "p1", PayloadJson = json, PayloadHash = "h", FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t });
        else r.PayloadJson = json;
        c.SaveChanges();
    }

    private async Task Run(DateTimeOffset now) { using var c = _db.NewContext(); await PlanSnapshotRecorder.RecordAsync(c, now, CancellationToken.None); }
    private PlanItemSnapshot Snap(string id) { using var c = _db.NewContext(); return c.PlanItemSnapshots.AsNoTracking().Single(s => s.ItemId == id); }

    [Fact]
    public async Task First_sight_invents_no_history_and_later_transitions_are_counted_once()
    {
        var d1 = new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero);
        SetPlan(Plan(Item("a", "2026-11-01", 0), Item("b", "2026-12-20", 0), Item("c", "2026-12-03", 0)));
        await Run(d1);
        Assert.Equal("Overdue", Snap("a").FirstObservedState);
        Assert.Equal(0, Snap("a").OverdueEpisodes);              // already overdue when first seen: lateness began before tracking
        Assert.Null(Snap("b").DoneObservedAt);

        var d2 = new DateTimeOffset(2026, 12, 5, 3, 0, 0, TimeSpan.Zero);
        SetPlan(Plan(Item("a", "2026-11-01", 0), Item("b", "2026-12-20", 100), Item("c", "2026-12-03", 0)));
        await Run(d2);
        Assert.Equal(1, Snap("c").OverdueEpisodes);              // NotDue -> Overdue while observed
        Assert.Equal(false, Snap("b").DoneLate);                 // finished before its due date
        Assert.NotNull(Snap("b").DoneObservedAt);

        await Run(d2);                                           // idempotent: same data, same day
        Assert.Equal(1, Snap("c").OverdueEpisodes);
        Assert.Equal(0, Snap("a").OverdueEpisodes);
        using var ctx = _db.NewContext();
        Assert.Equal(3, ctx.PlanItemSnapshots.Count());          // no duplicates
    }

    [Fact]
    public async Task Completing_after_the_due_date_is_recorded_as_late_and_an_item_done_at_first_sight_is_not_credited()
    {
        SetPlan(Plan(Item("late", "2026-12-01", 0), Item("done0", "2026-11-01", 100)));
        await Run(new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero));
        SetPlan(Plan(Item("late", "2026-12-01", 100), Item("done0", "2026-11-01", 100)));
        await Run(new DateTimeOffset(2026, 12, 4, 3, 0, 0, TimeSpan.Zero));
        Assert.True(Snap("late").DoneLate);                      // observed done on 04/12, due 01/12
        Assert.Null(Snap("done0").DoneObservedAt);               // completion time unknown (before tracking)
        Assert.Equal("Completed", Snap("done0").FirstObservedState);
    }
}

public class WorkloadApiTests : IDisposable
{
    private readonly TestDb _db = new();
    public void Dispose() => _db.Dispose();

    // 2026-12-02 is a Wednesday; its Monday is 2026-11-30
    private WebApplicationFactory<Program> Factory(int? threshold = null, bool anonymous = true) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Testing");
        b.UseSetting("Database:MigrateOnStartup", "false");
        b.UseSetting("Access:AllowAnonymousRead", anonymous ? "true" : "false");
        if (threshold is { } t) b.UseSetting("Workload:PlannedConcurrentThreshold", t.ToString());
        b.ConfigureServices(s =>
        {
            s.RemoveAll<AppDbContext>(); s.RemoveAll<DbContextOptions<AppDbContext>>(); s.AddScoped(_ => _db.NewContext());
            s.RemoveAll<IClock>(); s.AddSingleton<IClock>(new FixedClock(new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero)));
        });
    });

    private void Seed()
    {
        using var c = _db.NewContext();
        var t = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        // parent "P" spans its children; leaves L1..L3 are the work. L2 is excluded (Status 4); L3 belongs to another account.
        const string plan = """
        [{"Id":"P","ParentId":null,"PlanName":"Parent","DoneRatio":0,"Status":1,"PlanStartDate":"2026-11-01T00:00:00","PlanDueDate":"2026-12-31T00:00:00","MainUserId":"u1","ListIdUserId":["u1"]},
         {"Id":"L1","ParentId":"P","PlanName":"L1","DoneRatio":0,"Status":1,"PlanStartDate":"2026-11-30T00:00:00","PlanDueDate":"2026-12-04T00:00:00","MainUserId":"u1","ListIdUserId":["u1"],"ResponsiblePersionName":"An"},
         {"Id":"L2","ParentId":"P","PlanName":"L2","DoneRatio":0,"Status":4,"PlanStartDate":"2026-11-30T00:00:00","PlanDueDate":"2026-12-04T00:00:00","MainUserId":"u1","ListIdUserId":["u1"]},
         {"Id":"L3","ParentId":"P","PlanName":"L3","DoneRatio":0,"Status":1,"PlanStartDate":"2026-11-02T00:00:00","PlanDueDate":"2026-11-20T00:00:00","MainUserId":"u2","ListIdUserId":["u1","u2"]},
         {"Id":"L4","ParentId":"P","PlanName":"L4","DoneRatio":100,"Status":1,"PlanStartDate":"2026-11-30T00:00:00","PlanDueDate":"2026-12-02T00:00:00","MainUserId":"u2","ListIdUserId":["u2"]}]
        """;
        c.SysRecords.Add(new SysRecord { Dataset = "project_plan", SysId = "p1", PayloadJson = plan, PayloadHash = "h", FirstSeenAt = t, LastSeenAt = t, LastChangedAt = t });
        c.SaveChanges();
    }

    [Fact]
    public async Task Only_leaf_items_count_excluded_items_are_omitted_and_accounts_are_separate()
    {
        Seed(); using var f = Factory();
        var w = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/workload?weeksBack=0&weeksAhead=0");
        var accounts = w.GetProperty("accounts").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!);
        Assert.Equal(2, accounts.Count);
        var u1 = accounts["u1"];
        Assert.Equal(3, u1.GetProperty("leafItems").GetInt32());                 // L1, L2, L3 (parent P is a container)
        Assert.Equal(1, u1.GetProperty("excluded").GetInt32());                  // L2
        Assert.Equal(1, u1.GetProperty("overdue").GetInt32());                   // L3 due 20/11, not done
        Assert.Equal(1, u1.GetProperty("thisWeekPlanned").GetInt32());           // only L1 overlaps the week of 30/11 (L2 excluded, L3 ended 20/11)
        Assert.Equal(2, accounts["u2"].GetProperty("leafItems").GetInt32());     // L3 (shared) and L4
        Assert.Equal(JsonValueKind.Null, u1.GetProperty("weeksAboveThreshold").ValueKind);   // no threshold approved: nothing flagged
        Assert.Equal("An", u1.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Department_week_counts_each_item_once_and_aging_buckets_use_days_overdue()
    {
        Seed(); using var f = Factory();
        var w = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/workload?weeksBack=0&weeksAhead=0");
        var week = w.GetProperty("departmentWeeks")[0];
        Assert.Equal("2026-11-30", week.GetProperty("weekStart").GetString());
        Assert.Equal(2, week.GetProperty("planned").GetInt32());                 // L1 and L4 (L3 is shared by two accounts but ended earlier)
        Assert.Equal(2, week.GetProperty("dueInWeek").GetInt32());               // L1 due 04/12, L4 due 02/12
        Assert.Equal(1, week.GetProperty("unfinished").GetInt32());              // L4 is complete
        var aging = w.GetProperty("overdueAging").EnumerateArray().ToDictionary(b => b.GetProperty("key").GetString()!, b => b.GetProperty("count").GetInt32());
        Assert.Equal(1, aging["8–30 ngày"]);                                     // L3: 12 days overdue
        Assert.Equal(0, aging["1–7 ngày"]);
    }

    [Fact]
    public async Task Threshold_comes_from_configuration_and_only_then_weeks_above_it_are_counted()
    {
        Seed(); using var f = Factory(threshold: 0);
        var w = await f.CreateClient().GetFromJsonAsync<JsonElement>("/api/sys/workload?weeksBack=0&weeksAhead=0");
        Assert.Equal(0, w.GetProperty("threshold").GetInt32());
        var u1 = w.GetProperty("accounts").EnumerateArray().First(a => a.GetProperty("id").GetString() == "u1");
        Assert.Equal(1, u1.GetProperty("weeksAboveThreshold").GetInt32());       // the single week has 1 planned item > 0
    }

    [Fact]
    public async Task Account_detail_404_for_unknown_and_accounts_are_ordered_by_name_never_by_load()
    {
        Seed(); using var f = Factory(); var c = f.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/sys/workload/nobody")).StatusCode);
        var d = await c.GetFromJsonAsync<JsonElement>("/api/sys/workload/u2?weeksBack=0&weeksAhead=2");
        Assert.Equal(3, d.GetProperty("weeks").GetArrayLength());
        var order = (await c.GetFromJsonAsync<JsonElement>("/api/sys/workload")).GetProperty("accounts").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ToArray();
        Assert.Equal(["u1", "u2"], order);                                       // named "An" first, then the unnamed account by id
    }

    [Fact]
    public async Task Workload_requires_authentication_when_anonymous_read_is_off()
    {
        Seed(); using var f = Factory(anonymous: false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.CreateClient().GetAsync("/api/sys/workload")).StatusCode);
    }
}
