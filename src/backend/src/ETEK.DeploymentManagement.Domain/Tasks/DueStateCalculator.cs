namespace ETEK.DeploymentManagement.Domain.Tasks;

/// <summary>
/// Backend-owned due-state rule. Business dates are evaluated in Asia/Ho_Chi_Minh (UTC+7, no DST).
/// Rules: Completed is never overdue; unknown due date => Unknown; InternalStatus is NOT an input.
/// Which SYS field is the "planned due date" / "completed" flag for each entity is TBD, so callers
/// must only use this once that mapping is confirmed (see docs/SYS_FIELD_MAPPING.md).
/// </summary>
public static class DueStateCalculator
{
    public static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static DateOnly TodayVn(DateTimeOffset nowUtc) => DateOnly.FromDateTime(nowUtc.ToOffset(VietnamOffset).Date);

    public static (TaskDueState State, int DaysOverdue) Evaluate(DateOnly? plannedDue, bool isCompleted, DateTimeOffset nowUtc)
    {
        if (isCompleted) return (TaskDueState.Completed, 0);
        if (plannedDue is null) return (TaskDueState.Unknown, 0);
        var today = TodayVn(nowUtc);
        if (plannedDue.Value < today) return (TaskDueState.Overdue, today.DayNumber - plannedDue.Value.DayNumber);
        return plannedDue.Value == today ? (TaskDueState.DueToday, 0) : (TaskDueState.NotDue, 0);
    }
}
