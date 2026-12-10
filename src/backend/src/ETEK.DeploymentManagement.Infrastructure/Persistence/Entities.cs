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
