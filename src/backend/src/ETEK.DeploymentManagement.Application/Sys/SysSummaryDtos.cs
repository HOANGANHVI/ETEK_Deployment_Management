namespace ETEK.DeploymentManagement.Application.Sys;

// Aggregates for charts, computed server-side from the local mirror. Keys are RAW SYS values (meaning unconfirmed) except the
// *ByState series, which use the PROVISIONAL derived states. Missing values are bucketed as "(trống)" so every chart adds up.
public sealed record SummaryBucket(string Key, int Count);

public sealed record TimelineItem(string Id, string? Code, string? Name, string? DateFrom, string? DateTo, string? StatusRaw, string State);

public sealed record SysSummary(
    int Projects, int Solutions, int Requirements, int PlanItems,
    IReadOnlyList<SummaryBucket> ProjectsByStatus, IReadOnlyList<SummaryBucket> ProjectsByStatusReality,
    IReadOnlyList<SummaryBucket> ProjectsByPriority, IReadOnlyList<SummaryBucket> ProjectsByDateToMonth,
    IReadOnlyList<SummaryBucket> SolutionsByStatus, IReadOnlyList<SummaryBucket> SolutionsByPlanDueMonth,
    IReadOnlyList<SummaryBucket> RequirementsByStatus, IReadOnlyList<SummaryBucket> RequirementsByNgayKHCanBGMonth,
    IReadOnlyList<SummaryBucket> PlanItemsByDoneRatio, IReadOnlyList<SummaryBucket> PlanItemsByStatus,
    IReadOnlyList<TimelineItem> ProjectTimeline,
    IReadOnlyList<SummaryBucket> ProjectsByState, IReadOnlyList<SummaryBucket> SolutionsByState, IReadOnlyList<SummaryBucket> PlanItemsByState,
    string RuleVersion,
    IReadOnlyList<SummaryBucket>? RequirementsBySolutionCount = null, IReadOnlyList<SummaryBucket>? SolutionsByProjectLink = null,
    IReadOnlyList<SummaryBucket>? PlanOverdueByProject = null);

/// <summary>Distribution figures for the people screen. Buckets describe the group, never an individual's performance.</summary>
public sealed record PeopleSummary(
    int Roster, int Other, int RosterLinked, int RosterUnlinked, int RosterWithOverdueSolution,
    IReadOnlyList<SummaryBucket> BySource, IReadOnlyList<SummaryBucket> RosterBySolutionCount, IReadOnlyList<SummaryBucket> RosterByRequirementCount);

/// <summary>Plan items grouped by the SYS user account they are assigned to. Assignments = item-account pairs (an item can have several accounts).</summary>
public sealed record AssigneeSummary(
    int Accounts, int Assignments, int AccountsWithOverdue,
    IReadOnlyList<SummaryBucket> AssignmentsByState, IReadOnlyList<SummaryBucket> AccountsByItemCount);
