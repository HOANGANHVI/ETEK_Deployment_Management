namespace ETEK.DeploymentManagement.Infrastructure.Persistence;

/// <summary>
/// Local read-only mirror of one SYS record, keyed by (Dataset, SysId). The raw SYS payload is kept
/// verbatim so no field is lost before the response contract is confirmed. Never deleted by sync.
/// </summary>
public sealed class SysRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Dataset { get; set; }
    public required string SysId { get; set; }
    public string? ParentSysId { get; set; }
    public required string PayloadJson { get; set; }
    public required string PayloadHash { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime LastChangedAt { get; set; }
}

/// <summary>One row per distinct payload ever observed for a record (change history).</summary>
public sealed class SysRecordRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SysRecordId { get; set; }
    public required string PayloadHash { get; set; }
    public required string PayloadJson { get; set; }
    public DateTime CapturedAt { get; set; }
}

/// <summary>
/// Daily history of one plan item's DERIVED state (D-016). Counts how often an item moved into Overdue and whether it was finished on time.
/// Only exists since tracking started; nothing before the first observation is guessed. Never deleted.
/// </summary>
public sealed class PlanItemSnapshot
{
    public required string ProjectId { get; set; }
    public required string ItemId { get; set; }
    public bool IsLeaf { get; set; }
    public string? AssigneeIdsJson { get; set; }
    public string? PlanDueDate { get; set; }
    public required string LastState { get; set; }
    public string? FirstObservedState { get; set; }
    public DateTime FirstObservedAt { get; set; }
    public DateTime LastObservedAt { get; set; }
    public int OverdueEpisodes { get; set; }
    public DateTime? FirstOverdueAt { get; set; }
    public DateTime? DoneObservedAt { get; set; }
    public bool? DoneLate { get; set; }
}

/// <summary>History of every sync attempt per dataset. Error text is sanitized (no tokens/credentials).</summary>
public sealed class SyncRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Dataset { get; set; }
    public required string Trigger { get; set; }
    public required string Status { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int Pages { get; set; }
    public int Fetched { get; set; }
    public int Inserted { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int SkippedNoId { get; set; }
    public int Duplicates { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
}

/// <summary>Append-only audit trail (manual sync, denied admin attempts). Metadata is redacted by callers.</summary>
public sealed class AuditLogEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime At { get; set; }
    public required string Actor { get; set; }
    public required string Action { get; set; }
    public string? Target { get; set; }
    public required string Outcome { get; set; }
    public string? Detail { get; set; }
}

/// <summary>The HRM session token pasted in the app (single row). Encrypted like the SYS password; never returned by any API.</summary>
public sealed class HrmToken
{
    public int Id { get; set; } = 1;
    public required string TokenCipher { get; set; }
    public DateTime UpdatedAt { get; set; }
    /// <summary>Set once HRM refused this token; no further request is made with it until a new token is saved.</summary>
    public DateTime? RejectedAt { get; set; }
}

/// <summary>An HRM task mirrored read-only (D-026). Keyed by the stable HRM task id; assignee is the HRM employee id, linked to SYS only through an approved hrm_employee_link.</summary>
public sealed class HrmTask
{
    public required string HrmTaskId { get; set; }
    public string? Code { get; set; }
    public string? Title { get; set; }
    public string? TaskType { get; set; }
    public int? StatusCode { get; set; }
    public string? StatusText { get; set; }
    public string? AssigneeHrmId { get; set; }
    public string? AssigneeName { get; set; }
    public string? CreatedByName { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? DueTime { get; set; }
    public decimal? EstimatedHours { get; set; }
    public string? SolutionCode { get; set; }
    public string? SolutionName { get; set; }
    public string? ProspectiveProjectCode { get; set; }
    public string? ProspectiveProjectName { get; set; }
    public string? DeadlineStateText { get; set; }
    /// <summary>The HRM group (workspace) the task was read from; empty for tasks only seen through assign/tasks.</summary>
    public string? WorkspaceId { get; set; }
    public string? WorkspaceName { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
}

/// <summary>An HRM meeting mirrored read-only (D-026). Linked to SYS people only through members whose HRM id has an approved hrm_employee_link.</summary>
public sealed class HrmMeeting
{
    public required string HrmMeetingId { get; set; }
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? TypeName { get; set; }
    public int? StatusCode { get; set; }
    public string? StatusName { get; set; }
    public string? Location { get; set; }
    public string? RoomName { get; set; }
    public DateOnly? StartDate { get; set; }
    public string? StartTime { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? EndTime { get; set; }
    public int? DurationMinutes { get; set; }
    public string? CustomerName { get; set; }
    public string? Creator { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
}

public sealed class HrmMeetingMember
{
    public required string HrmMeetingId { get; set; }
    public required string EmployeeHrmId { get; set; }
    public string? Name { get; set; }
    public string? Role { get; set; }
    public string? AttendanceStatus { get; set; }
}

/// <summary>The SYS sign-in saved from the app (single row). The password is encrypted and never returned by any API.</summary>
public sealed class SysCredential
{
    public int Id { get; set; } = 1;
    public required string Username { get; set; }
    public required string PasswordCipher { get; set; }
    public Guid Version { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string? RejectedMessage { get; set; }
    /// <summary>Rejected sign-ins since the last successful one; guards the SYS 5-attempt lockout.</summary>
    public int FailedAttempts { get; set; }
}

/// <summary>
/// HRM employee ↔ SYS employee link (D-026). Local app data only; nothing is written to SYS or HRM.
/// Linked by normalized name (exception approved 2026-12-19) and only used once a person has approved it.
/// </summary>
public sealed class HrmEmployeeLink
{
    public required string HrmEmployeeId { get; set; }
    public string? HrmName { get; set; }
    public string? SysEmployeeId { get; set; }
    /// <summary>Proposed | Approved | Rejected | Ambiguous | Unmatched (see LinkStatus).</summary>
    public required string Status { get; set; }
    public string Method { get; set; } = "name";
    public DateTime ProposedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecidedBy { get; set; }
}
