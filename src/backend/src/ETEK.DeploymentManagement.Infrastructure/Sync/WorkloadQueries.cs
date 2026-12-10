using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Domain.Tasks;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.Sync;

/// <summary>PO-approved (D-016) optional reference line. Null = no threshold approved yet, so nothing is flagged.</summary>
public sealed class WorkloadOptions
{
    public const string SectionName = "Workload";
    public int? PlannedConcurrentThreshold { get; set; }
}

/// <summary>
/// Descriptive per-account workload (decision D-016). Counts LEAF plan items only, uses the planned span PlanStartDate..PlanDueDate, orders
/// by account name, never ranks or scores. History figures come from plan_item_snapshot (since tracking started).
/// </summary>
public sealed class WorkloadQueries(AppDbContext db, IClock clock, IOptions<WorkloadOptions> options) : IWorkloadQueries
{
    private sealed record Leaf(string ProjectId, PlanItemDto Item, DateOnly? Start, DateOnly? Due, IReadOnlyList<string> Accounts);

    public async Task<WorkloadOverview> GetOverviewAsync(int weeksBack, int weeksAhead, CancellationToken ct)
    {
        var (leaves, names) = await LoadLeaves(ct);
        var (weeks, from, to) = Window(weeksBack, weeksAhead);
        var snaps = await LoadSnapshots(ct);
        var byAccount = leaves.SelectMany(l => l.Accounts.Select(a => (a, l))).GroupBy(x => x.a, StringComparer.Ordinal).ToList();
        var accounts = byAccount.Select(g => Summarize(g.Key, names.GetValueOrDefault(g.Key), g.Select(x => x.l).ToList(), weeks, snaps)).ToList();
        var cmp = StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), ignoreCase: true);
        var named = accounts.Where(a => a.Name != null).OrderBy(a => a.Name, cmp);   // by name only: never by load, overdue or history
        var unnamed = accounts.Where(a => a.Name == null).OrderBy(a => a.Id, StringComparer.Ordinal);
        return new WorkloadOverview(Today().ToString("yyyy-MM-dd"), from.ToString("yyyy-MM-dd"), to.AddDays(6).ToString("yyyy-MM-dd"), options.Value.PlannedConcurrentThreshold,
            Tracking(snaps), Weekly(leaves, weeks), Aging(leaves), named.Concat(unnamed).ToList(), ProvisionalStatusRules.Version);
    }

    public async Task<AccountWorkloadDetail?> GetAccountAsync(string accountId, int weeksBack, int weeksAhead, CancellationToken ct)
    {
        var (leaves, names) = await LoadLeaves(ct);
        var mine = leaves.Where(l => l.Accounts.Contains(accountId)).ToList();
        if (mine.Count == 0) return null;
        var (weeks, _, _) = Window(weeksBack, weeksAhead);
        var snaps = await LoadSnapshots(ct);
        var due = mine.Where(l => l.Due is not null).GroupBy(l => l.Due!.Value.ToString("yyyy-MM")).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SummaryBucket(g.Key, g.Count())).ToList();
        return new AccountWorkloadDetail(Summarize(accountId, names.GetValueOrDefault(accountId), mine, weeks, snaps), Weekly(mine, weeks), Aging(mine), due,
            options.Value.PlannedConcurrentThreshold, Tracking(snaps), Today().ToString("yyyy-MM-dd"));
    }

    // ---------------- computation ----------------
    private DateOnly Today() => DueStateCalculator.TodayVn(clock.UtcNow);

    private (List<DateOnly> Weeks, DateOnly From, DateOnly To) Window(int back, int ahead)
    {
        back = Math.Clamp(back, 0, 52); ahead = Math.Clamp(ahead, 0, 52);
        var today = Today();
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var from = monday.AddDays(-7 * back); var to = monday.AddDays(7 * ahead);
        var weeks = new List<DateOnly>();
        for (var w = from; w <= to; w = w.AddDays(7)) weeks.Add(w);
        return (weeks, from, to);
    }

    private async Task<(List<Leaf> Leaves, Dictionary<string, string> Names)> LoadLeaves(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var leaves = new List<Leaf>();
        var nameVotes = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var rec in await db.SysRecords.AsNoTracking().Where(r => r.Dataset == SysDatasets.ProjectPlan).ToListAsync(ct))
            foreach (var it in SysDataQueries.ParsePlanPayload(rec.PayloadJson, now))
            {
                if (it.ChildCount != 0) continue;   // parent/stage rows are containers, not work
                var accounts = it.AssigneeIds ?? [];
                if (accounts.Count == 0) continue;
                var due = PlanSnapshotRecorder.ParseDate(it.PlanDueDate);
                var start = PlanSnapshotRecorder.ParseDate(it.PlanStartDate);
                if (start is not null && due is not null && start > due) start = due;
                leaves.Add(new Leaf(rec.SysId, it, start ?? due, due, accounts));
                // a comma-joined multi-assignee name is never attributed to one account
                if (it.MainUserId is { Length: > 0 } m && it.ResponsiblePersonName is { } n && !n.Contains(',') && !string.IsNullOrWhiteSpace(n))
                {
                    if (!nameVotes.TryGetValue(m, out var l)) nameVotes[m] = l = [];
                    l.Add(n.Trim());
                }
            }
        var names = nameVotes.ToDictionary(kv => kv.Key, kv => kv.Value.GroupBy(x => x, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).First().Key, StringComparer.Ordinal);
        return (leaves, names);
    }

    private static bool Counted(Leaf l) => l.Item.State != ProvisionalStatusRules.Excluded;

    private static List<WorkloadWeek> Weekly(IReadOnlyList<Leaf> leaves, List<DateOnly> weeks) =>
        weeks.Select(w =>
        {
            var end = w.AddDays(6);
            var planned = leaves.Where(l => Counted(l) && l.Due is not null && l.Start!.Value <= end && l.Due.Value >= w).ToList();
            var due = planned.Where(l => l.Due!.Value >= w && l.Due.Value <= end).ToList();
            bool Open(Leaf l) => l.Item.State != ProvisionalStatusRules.Completed;
            return new WorkloadWeek(w.ToString("yyyy-MM-dd"), planned.Count, planned.Count(Open), due.Count, due.Count(Open));
        }).ToList();

    private static List<SummaryBucket> Aging(IReadOnlyList<Leaf> leaves)
    {
        var d = leaves.Where(l => l.Item.State == ProvisionalStatusRules.Overdue).Select(l => l.Item.DaysOverdue).ToList();
        return
        [
            new("1–7 ngày", d.Count(x => x <= 7)), new("8–30 ngày", d.Count(x => x is > 7 and <= 30)),
            new("31–90 ngày", d.Count(x => x is > 30 and <= 90)), new("Trên 90 ngày", d.Count(x => x > 90)),
        ];
    }

    private AccountWorkload Summarize(string id, string? name, List<Leaf> mine, List<DateOnly> weeks, List<PlanItemSnapshot> snaps)
    {
        var w = Weekly(mine, weeks);
        var peak = w.Count == 0 ? null : w.OrderByDescending(x => x.Planned).ThenBy(x => x.WeekStart, StringComparer.Ordinal).First();
        var thisMonday = Today().AddDays(-(((int)Today().DayOfWeek + 6) % 7)).ToString("yyyy-MM-dd");
        var thr = options.Value.PlannedConcurrentThreshold;
        var theirs = snaps.Where(s => s.IsLeaf && Has(s, id)).ToList();
        return new AccountWorkload(id, name, mine.Count,
            mine.Count(l => l.Item.State is not (ProvisionalStatusRules.Completed or ProvisionalStatusRules.Excluded)),
            mine.Count(l => l.Item.State == ProvisionalStatusRules.Overdue), mine.Count(l => l.Item.State == ProvisionalStatusRules.Completed),
            mine.Count(l => l.Item.State == ProvisionalStatusRules.Excluded), mine.Count(l => l.Due is null),
            peak?.Planned ?? 0, peak is { Planned: > 0 } ? peak.WeekStart : null, w.FirstOrDefault(x => x.WeekStart == thisMonday)?.Planned ?? 0,
            thr is { } t ? w.Count(x => x.Planned > t) : null,
            new AccountHistory(theirs.Sum(s => s.OverdueEpisodes), theirs.Count(s => s.OverdueEpisodes > 0),
                theirs.Count(s => s.FirstObservedState == ProvisionalStatusRules.Overdue),
                theirs.Count(s => s.DoneObservedAt != null && s.DoneLate == false), theirs.Count(s => s.DoneLate == true),
                theirs.Count(s => s.FirstObservedState == ProvisionalStatusRules.Completed)));
    }

    private static bool Has(PlanItemSnapshot s, string account) =>
        s.AssigneeIdsJson is { } j && JsonSerializer.Deserialize<string[]>(j)?.Contains(account) == true;

    private Task<List<PlanItemSnapshot>> LoadSnapshots(CancellationToken ct) => db.PlanItemSnapshots.AsNoTracking().ToListAsync(ct);

    private static WorkloadTracking Tracking(List<PlanItemSnapshot> snaps) =>
        new(snaps.Count == 0 ? null : snaps.Min(s => s.FirstObservedAt), snaps.Count);
}
