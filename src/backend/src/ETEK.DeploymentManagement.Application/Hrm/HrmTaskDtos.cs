namespace ETEK.DeploymentManagement.Application.Hrm;

/// <summary>One HRM task as read from assign/tasks (fields OBSERVED in the 2026-12-24 HAR). Dates are dd/MM/yyyy in HRM.</summary>
public sealed record HrmTaskRecord(
    string HrmTaskId, string? Code, string? Title, string? TaskType, int? StatusCode, string? StatusText,
    string? AssigneeHrmId, string? AssigneeName, string? CreatedByName,
    DateOnly? StartDate, DateOnly? DueDate, string? DueTime, decimal? EstimatedHours,
    string? SolutionCode, string? SolutionName, string? ProspectiveProjectCode, string? ProspectiveProjectName, string? DeadlineStateText);

/// <summary>Open = not finished and not yet past due; Overdue = not finished and the due date is before today (Asia/Ho_Chi_Minh); Done = HRM status "Hoàn thành".</summary>
public static class HrmTaskState
{
    public const string Open = "Open", Overdue = "Overdue", Done = "Done";
    /// <summary>PROVISIONAL: only status 8 "Hoàn thành" has been observed as finished; other status codes (3 Chờ bắt đầu, 4 Đang thực hiện) are unfinished.</summary>
    public const int DoneStatusCode = 8;

    public static string Of(int? statusCode, DateOnly? due, DateOnly today) =>
        statusCode == DoneStatusCode ? Done : due is { } d && d < today ? Overdue : Open;
}
