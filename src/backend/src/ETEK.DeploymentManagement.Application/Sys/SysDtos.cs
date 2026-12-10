namespace ETEK.DeploymentManagement.Application.Sys;

// Field names/availability below were verified against REAL SYS responses on 2026-12-02 (see docs/SYS_FIELD_MAPPING.md).
// *Raw values are exactly what SYS returned (meaning unconfirmed). "State" fields are PROVISIONAL, backend-derived from dates and
// progress (docs/STATUS_RULES_PROVISIONAL.md); they are not SYS statuses.

public sealed record SyncDatasetStatus(string Dataset, int RecordCount, DateTime? LastSuccessAt, SyncRunResult? LastRun);

public sealed record SourceStatus(
    string Source, bool Enabled, bool Configured, IReadOnlyList<string> MissingSettings,
    IReadOnlyList<SyncDatasetStatus> Datasets);

/// <summary>Plan-based progress of one project. State: NoPlan, Unknown, HasOverdue, Completed, InProgress, NotStarted.</summary>
public sealed record ProjectPlanSummary(int Total, int Done, int InProgress, int NotStarted, int Overdue, int Excluded, string State);

public sealed record ProjectItem(
    string Id, string? Code, string? Name, string? CustomerName, string? DepartmentName,
    string? DateFrom, string? DateTo, string? KickOffDate, string? CreateDate,
    string? StatusRaw, string? StatusRealityRaw, string? PriorityRaw,
    string? ManageId, string? ManagerName, string? QldaName, string? EmployeeGroupId,
    DateTime LastSyncedAt, ProjectPlanSummary Plan, string? EmployeeGroupName = null);

public sealed record SolutionProjectLink(string? ProjectId, string? ProjectCode, string? ProjectName);

/// <summary>Extra read-only fields shown on the solution detail page only. Values are raw SYS strings; meanings of codes/flags are unconfirmed.
/// DocumentFlags are the SYS Has*/…Exist booleans exactly as returned (name -> raw value).</summary>
public sealed record SolutionExtra(
    string? Description, string? EndCustomerName, string? PetitionerName, string? BusinessDomain, string? SolutionGroupName, string? SaleGroupName,
    string? SbuName, string? DepartmentName, string? SalesDepartmentName, string? StartDate, string? FinishDate,
    string? EstimateApprovalRaw, string? ApproveDocumentRaw, IReadOnlyDictionary<string, string> DocumentFlags);

public sealed record SolutionItem(
    string Id, string? Code, string? Name, string? CustomerName, string? ReceiverId, string? ReceiverName,
    string? StatusRaw, string? StatusLateRaw,
    string? PlanStartDate, string? PlanDueDate, string? PlanFinishDate, string? ActualStartDate, string? ActualDueDate,
    string? CustomerRequirementId, string? CustomerRequirementCode,
    IReadOnlyList<SolutionProjectLink> Projects, DateTime LastSyncedAt, string State, int DaysOverdue, SolutionExtra? Extra = null);

public sealed record RequirementItem(
    string Id, string? Code, string? Name, string? CustomerName, string? ReceiverId, string? ReceiverName, string? StatusRaw,
    string? NgayKHCanBG, string? PlanFinishDate, string? ReceiptDate, int SolutionCount, DateTime LastSyncedAt);

/// <summary>A customer requirement with the solutions that reference it by CustomerRequirementId.</summary>
public sealed record RequirementDetail(RequirementItem Requirement, IReadOnlyList<SolutionItem> Solutions);

public sealed record PlanItemDto(
    string? Id, string? ParentId, int? Level, string? PlanName, string? StageName, string? ContractName, string? PhaseName,
    string? ResponsiblePersonName, string? MainUserId, string? DoneRatioRaw, string? StatusRaw, string? InternalStatusRaw,
    string? PlanStartDate, string? PlanDueDate, string? ContractStartDate, string? ContractDueDate, string? EstimateTimeRaw,
    string State, int DaysOverdue, string? ParentName = null, IReadOnlyList<string>? AssigneeIds = null,
    string? Outline = null, int Depth = 0, int ChildCount = 0);

/// <summary>A plan item together with the project it belongs to (for cross-project task/overdue lists).</summary>
public sealed record PlanItemRow(string ProjectId, string? ProjectCode, string? ProjectName, PlanItemDto Item);

public sealed record ProjectPlanDto(string ProjectId, DateTime LastSyncedAt, IReadOnlyList<PlanItemDto> Items);
