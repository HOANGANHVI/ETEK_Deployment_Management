namespace ETEK.DeploymentManagement.Application.Sys;

// DESCRIPTIVE workload figures per SYS user account (decision D-016). Nothing here ranks, scores or labels a person.
// - Only LEAF plan items count as work (parent/stage rows span their children and would double count).
// - "Planned" is the PLANNED span PlanStartDate..PlanDueDate (planned workload, not work-diary actuals; no actual hours exist yet).
// - History (episodes, on-time / late completion) comes from daily snapshots and only exists since tracking started.

/// <summary>One calendar week (Monday start, Asia/Ho_Chi_Minh). Planned = leaf items whose planned span overlaps the week (excluded items omitted).</summary>
public sealed record WorkloadWeek(string WeekStart, int Planned, int Unfinished, int DueInWeek, int DueUnfinished);

public sealed record WorkloadTracking(DateTime? StartedAt, int ItemsTracked);

/// <summary>
/// From snapshots since tracking started. OverdueEpisodes = times an item moved into Overdue while being observed;
/// AlreadyOverdueAtStart = already overdue the first time it was seen (lateness began before tracking).
/// </summary>
public sealed record AccountHistory(int OverdueEpisodes, int ItemsBecameOverdue, int AlreadyOverdueAtStart, int DoneOnTime, int DoneLate, int DoneBeforeTracking);

public sealed record AccountWorkload(
    string Id, string? Name, int LeafItems, int Unfinished, int Overdue, int Completed, int Excluded, int NoDueDate,
    int PeakPlanned, string? PeakWeekStart, int ThisWeekPlanned, int? WeeksAboveThreshold, AccountHistory History);

public sealed record WorkloadOverview(
    string Today, string WindowFrom, string WindowTo, int? Threshold, WorkloadTracking Tracking,
    IReadOnlyList<WorkloadWeek> DepartmentWeeks, IReadOnlyList<SummaryBucket> OverdueAging, IReadOnlyList<AccountWorkload> Accounts, string RuleVersion);

public sealed record AccountWorkloadDetail(
    AccountWorkload Account, IReadOnlyList<WorkloadWeek> Weeks, IReadOnlyList<SummaryBucket> OverdueAging, IReadOnlyList<SummaryBucket> DueByMonth,
    int? Threshold, WorkloadTracking Tracking, string Today);
