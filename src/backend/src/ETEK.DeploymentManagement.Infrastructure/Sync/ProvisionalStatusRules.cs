using System.Globalization;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Domain.Tasks;

namespace ETEK.DeploymentManagement.Infrastructure.Sync;

/// <summary>
/// PROVISIONAL status rules (Product Owner asked to see late / done / not done before the SYS status codes are officially decoded).
/// They derive state ONLY from dates and progress that SYS returns, evaluated by the backend in Asia/Ho_Chi_Minh through
/// <see cref="DueStateCalculator"/>. They never use InternalStatus, task counts as a performance score, or unverified status labels.
///
/// Evidence for the choices (real data, 2026-12-02, see docs/STATUS_RULES_PROVISIONAL.md):
///  - plan item "done"  = DoneRatio >= 100  (Status 3 items average 99% done; Status 1 are all 0%; Status 2 average 58%).
///  - plan item Status 4 = all 102 items are 0% and their meaning is unknown -> Excluded (never counted late or done).
///  - solution "done"   = ActualDueDate present (SYS-recorded actual date). Status 6/7 are annotated Hủy/Tạm dừng in the n8n
///    workflow (unverified) -> Excluded so a possibly cancelled solution is never reported as late.
/// States: Completed, Overdue, DueToday, NotDue, Unknown (no due date), Excluded.
/// </summary>
public static class ProvisionalStatusRules
{
    public const string Version = "provisional-2026-12-02";

    public const string Completed = "Completed", Overdue = "Overdue", DueToday = "DueToday", NotDue = "NotDue", Unknown = "Unknown", Excluded = "Excluded";

    public static (string State, int DaysOverdue) PlanItem(string? doneRatio, string? status, string? planDue, DateTimeOffset now)
    {
        if (status == "4") return (Excluded, 0);
        var done = Num(doneRatio) is >= 100;
        return Map(DueStateCalculator.Evaluate(Date(planDue), done, now));
    }

    public static (string State, int DaysOverdue) Solution(string? status, string? planDue, string? actualDue, DateTimeOffset now, bool requirementDone = false)
    {
        if (status is "6" or "7") return (Excluded, 0);
        // D-025: the parent customer requirement is "Đã hoàn thành" in SYS (requirement Status 2, confirmed by the SYS badge) -> its solution is not late,
        // even when SYS left ActualDueDate empty (KTCN.GP.2025.1122 / YC.4652).
        if (requirementDone) return (Completed, 0);
        // D-025: Status 4/5 = finished in SYS. 46/49 (Status 4) and 46/47 (Status 5) carry ActualDueDate; the few without it have a requirement with
        // RealFinishDate (e.g. KTCN.GP.2026.1770, confirmed finished by the PO 2026-12-23). Status 3 (no finish date) stays late.
        if (status is "4" or "5") return (Completed, 0);
        return Map(DueStateCalculator.Evaluate(Date(planDue), !string.IsNullOrWhiteSpace(actualDue), now));
    }

    /// <summary>Project state is derived from its plan items (the only per-project progress SYS gives). Parent and child rows are both counted.</summary>
    public static ProjectPlanSummary Project(IReadOnlyList<PlanItemDto> items)
    {
        int done = 0, overdue = 0, inProgress = 0, notStarted = 0, excluded = 0;
        foreach (var i in items)
        {
            if (i.State == Excluded) { excluded++; continue; }
            if (i.State == Completed) { done++; continue; }
            if (i.State == Overdue) { overdue++; continue; }
            if (Num(i.DoneRatioRaw) is > 0) inProgress++; else notStarted++;
        }
        var counted = items.Count - excluded;
        var state = items.Count == 0 ? "NoPlan"
            : counted == 0 ? Unknown
            : overdue > 0 ? "HasOverdue"
            : done == counted ? Completed
            : done + inProgress > 0 ? "InProgress"
            : "NotStarted";
        return new ProjectPlanSummary(items.Count, done, inProgress, notStarted, overdue, excluded, state);
    }

    private static (string, int) Map((TaskDueState State, int DaysOverdue) r) => r.State switch
    {
        TaskDueState.Completed => (Completed, 0),
        TaskDueState.Overdue => (Overdue, r.DaysOverdue),
        TaskDueState.DueToday => (DueToday, 0),
        TaskDueState.NotDue => (NotDue, 0),
        _ => (Unknown, 0),
    };

    internal static double? Num(string? s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>SYS dates look like 2026-07-13T00:00:00 (no zone): the calendar date is taken as given.</summary>
    internal static DateOnly? Date(string? s) =>
        s is { Length: >= 10 } && DateOnly.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}
