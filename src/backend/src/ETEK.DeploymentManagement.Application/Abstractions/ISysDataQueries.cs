using ETEK.DeploymentManagement.Application.Sys;

namespace ETEK.DeploymentManagement.Application.Abstractions;

/// <summary>Read side over the local SYS mirror. Never calls SYS.</summary>
public interface ISysDataQueries
{
    Task<SourceStatus> GetSourceStatusAsync(CancellationToken ct);
    Task<IReadOnlyList<SyncRunResult>> GetRecentRunsAsync(int limit, CancellationToken ct);
    Task<PagedResult<ProjectItem>> ListProjectsAsync(string? q, int page, int pageSize, string? sort, string? dir, string? status, string? state, CancellationToken ct);
    Task<ProjectItem?> GetProjectAsync(string id, CancellationToken ct);
    Task<ProjectPlanDto?> GetProjectPlanAsync(string projectId, CancellationToken ct);
    Task<PagedResult<SolutionItem>> ListSolutionsAsync(string? q, string? projectId, int page, int pageSize, string? sort, string? dir, string? status, string? state, CancellationToken ct);
    Task<PagedResult<RequirementItem>> ListRequirementsAsync(string? q, int page, int pageSize, string? sort, string? dir, string? status, CancellationToken ct);
    Task<PagedResult<PlanItemRow>> ListPlanItemsAsync(string? q, string? state, string? projectId, string? assigneeId, int page, int pageSize, string? sort, string? dir, CancellationToken ct);
    Task<PagedResult<EmployeeItem>> ListEmployeesAsync(string? q, int page, int pageSize, string? dir, bool? roster, CancellationToken ct);
    Task<EmployeeDetail?> GetEmployeeAsync(string id, CancellationToken ct);
    Task<PeopleSummary> GetPeopleSummaryAsync(CancellationToken ct);
    Task<AssigneeSummary> GetAssigneeSummaryAsync(CancellationToken ct);
    Task<ProjectMembers?> GetProjectMembersAsync(string projectId, CancellationToken ct);
    Task<SolutionItem?> GetSolutionAsync(string id, CancellationToken ct);
    Task<RequirementDetail?> GetRequirementAsync(string id, CancellationToken ct);
    Task<PagedResult<AssigneeItem>> ListAssigneesAsync(string? q, int page, int pageSize, string? dir, CancellationToken ct);
    Task<SysSummary> GetSummaryAsync(CancellationToken ct);
}
