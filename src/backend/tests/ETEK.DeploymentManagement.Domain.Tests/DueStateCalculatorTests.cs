using ETEK.DeploymentManagement.Domain.Tasks;
using Xunit;

namespace ETEK.DeploymentManagement.Domain.Tests;

public class DueStateCalculatorTests
{
    private static DateTimeOffset Utc(int y, int m, int d, int h, int min = 0) => new(y, m, d, h, min, 0, TimeSpan.Zero);

    [Fact]
    public void Completed_is_never_overdue_even_when_due_date_is_long_past()
    {
        var (s, days) = DueStateCalculator.Evaluate(new DateOnly(2020, 1, 1), isCompleted: true, Utc(2026, 12, 2, 5));
        Assert.Equal(TaskDueState.Completed, s);
        Assert.Equal(0, days);
    }

    [Fact]
    public void Unknown_when_no_due_date_and_not_completed() =>
        Assert.Equal(TaskDueState.Unknown, DueStateCalculator.Evaluate(null, false, Utc(2026, 12, 2, 5)).State);

    [Fact]
    public void Overdue_counts_calendar_days_in_vietnam_time()
    {
        var (s, days) = DueStateCalculator.Evaluate(new DateOnly(2026, 11, 29), false, Utc(2026, 12, 2, 5));
        Assert.Equal(TaskDueState.Overdue, s);
        Assert.Equal(3, days);
    }

    [Fact]
    public void Due_today_and_not_due_yet()
    {
        var now = Utc(2026, 12, 2, 5);
        Assert.Equal(TaskDueState.DueToday, DueStateCalculator.Evaluate(new DateOnly(2026, 12, 2), false, now).State);
        Assert.Equal(TaskDueState.NotDue, DueStateCalculator.Evaluate(new DateOnly(2026, 12, 3), false, now).State);
    }

    [Fact]
    public void Day_boundary_follows_Asia_Ho_Chi_Minh_not_UTC()
    {
        // 17:30 UTC on 1 Dec is already 00:30 on 2 Dec in Vietnam: a task due 1 Dec is overdue by 1 day.
        var (s, days) = DueStateCalculator.Evaluate(new DateOnly(2026, 12, 1), false, Utc(2026, 12, 1, 17, 30));
        Assert.Equal(TaskDueState.Overdue, s);
        Assert.Equal(1, days);
        // 16:59 UTC is still 23:59 on 1 Dec in Vietnam: due today.
        Assert.Equal(TaskDueState.DueToday, DueStateCalculator.Evaluate(new DateOnly(2026, 12, 1), false, Utc(2026, 12, 1, 16, 59)).State);
    }
}
