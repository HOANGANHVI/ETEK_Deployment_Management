namespace ETEK.DeploymentManagement.Application.Hrm;

public sealed record HrmMeetingMemberRecord(string EmployeeHrmId, string? Name, string? Role, string? AttendanceStatus);

/// <summary>One HRM meeting as read from my-job/meeting-list (fields OBSERVED in the 2026-12-24 HAR). Dates are dd/MM/yyyy, times HH:mm.</summary>
public sealed record HrmMeetingRecord(
    string HrmMeetingId, string? Code, string? Name, string? TypeName, int? StatusCode, string? StatusName, string? Location, string? RoomName,
    DateOnly? StartDate, string? StartTime, DateOnly? EndDate, string? EndTime, int? DurationMinutes, string? CustomerName, string? Creator,
    IReadOnlyList<HrmMeetingMemberRecord> Members);

/// <summary>Cancelled = HRM status 4 "Hủy" (OBSERVED, PROVISIONAL: only 2 "Chốt lịch" and 4 "Hủy" seen). Upcoming/Past compare the end with now in Asia/Ho_Chi_Minh.</summary>
public static class HrmMeetingState
{
    public const string Upcoming = "Upcoming", Past = "Past", Cancelled = "Cancelled";
    public const int CancelledStatusCode = 4;

    public static string Of(int? statusCode, DateOnly? endDate, string? endTime, DateOnly? startDate, DateTime nowVn)
    {
        if (statusCode == CancelledStatusCode) return Cancelled;
        var day = endDate ?? startDate;
        if (day is null) return Upcoming;
        var time = TimeOnly.TryParseExact(endTime, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t) ? t : new TimeOnly(23, 59);
        return day.Value.ToDateTime(time) < nowVn ? Past : Upcoming;
    }
}
