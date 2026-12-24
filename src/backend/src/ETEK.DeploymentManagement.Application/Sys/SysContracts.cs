using System.Text.Json;

namespace ETEK.DeploymentManagement.Application.Sys;

/// <summary>Dataset keys used for sync runs and the local mirror.</summary>
public static class SysDatasets
{
    public const string Project = "project";
    public const string Solution = "solution";
    public const string ProjectPlan = "project_plan";
    public const string CustomerRequirement = "customer_requirement";
    /// <summary>Department employee list as returned by the SYS page 'He so nang luc nhan vien' (id, name, code only).</summary>
    public const string Employee = "employee";
    public const string EmployeeGroup = "employee_group";
    /// <summary>People assigned to each project (SYS ProjectEmployee/GetProjectEmployeeByProjectId); one record per project, SysId = project id.</summary>
    public const string ProjectEmployee = "project_employee";
    /// <summary>The department's value funnel (SYS report API reportsalegroup/GetChiTiet, RowType PIPELINE_ALL): one record per customer requirement with its funnel step 0-7 and value (D-027).</summary>
    public const string FunnelYckh = "yckh_funnel";
    /// <summary>One record per project (SysId = project id): the payment milestones of Payment/SearchPaymentModel, kept slim.</summary>
    public const string ProjectPayment = "project_payment";
    public static readonly IReadOnlyList<string> All = [Project, Solution, ProjectPlan, CustomerRequirement, Employee, EmployeeGroup, ProjectEmployee, FunnelYckh, ProjectPayment];
}

public static class SyncStatuses
{
    public const string Running = "Running";
    public const string Succeeded = "Succeeded";
    public const string Partial = "Partial";
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";
    public const string Skipped = "Skipped";
}

/// <summary>Safe (secret-free) integration failure. <see cref="Code"/> is stable for UI/logs.</summary>
public sealed class SysIntegrationException(string code, string safeMessage) : Exception(safeMessage)
{
    public string Code { get; } = code;
    public const string NotConfigured = "NotConfigured";
    public const string Disabled = "Disabled";
    public const string AuthFailed = "AuthFailed";
    public const string HttpError = "HttpError";
    public const string Transient = "Transient";
    public const string Contract = "ContractMismatch";
}

/// <summary>One page of raw SYS records. Elements are detached clones (safe after the response is disposed).</summary>
/// <summary>TotalItems is SYS's own "TotalItem" envelope value (verified live 2026-12-02) when present.</summary>
public sealed record SysPage(IReadOnlyList<JsonElement> Items, int PageNumber, int PageSize, int? TotalItems = null);

public sealed record SyncRunResult(
    string Dataset, string Status, string Trigger, DateTime StartedAt, DateTime? FinishedAt,
    int Pages, int Fetched, int Inserted, int Updated, int Unchanged, int SkippedNoId, int Duplicates,
    string? ErrorCode, string? ErrorMessage);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
