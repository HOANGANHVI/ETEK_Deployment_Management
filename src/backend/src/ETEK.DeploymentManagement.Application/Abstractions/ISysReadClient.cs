using System.Text.Json;
using ETEK.DeploymentManagement.Application.Sys;

namespace ETEK.DeploymentManagement.Application.Abstractions;

/// <summary>
/// Explicit read-only SYS boundary. Only the four endpoints with a captured request contract
/// (docs/SYS_API_CONTRACT_AUDIT.md) are exposed. No generic send, no write methods; a test enforces this.
/// Endpoints without an exact request contract (Plans, WorkingTime, WorkDiary, employees) are NOT implemented.
/// </summary>
public interface ISysReadClient
{
    Task<SysPage> SearchProjectsAsync(int pageNumber, CancellationToken ct);
    Task<SysPage> SearchSolutionsAsync(int pageNumber, CancellationToken ct);
    Task<SysPage> SearchCustomerRequirementsAsync(int pageNumber, CancellationToken ct);
    Task<IReadOnlyList<JsonElement>> GetPlanItemsByProjectAsync(string sysProjectId, CancellationToken ct);
    /// <summary>POST Employees/CoefficientEmployee (the read the SYS page makes on open). UpdateCoefficientEmployee is a WRITE and is never exposed.</summary>
    Task<IReadOnlyList<JsonElement>> SearchEmployeesAsync(int year, CancellationToken ct);

    /// <summary>POST ComboboxCommon/EmployeeGroup (no filter): the list of employee groups (Id, Code, Name). It carries NO members.</summary>
    Task<IReadOnlyList<JsonElement>> SearchEmployeeGroupsAsync(CancellationToken ct);

    /// <summary>POST PersonnelGroup/GetEmployeesByGroup/{groupId} (read, PO-approved): one group with its Employees[] (EmployeeId, EmployeeName, EmployeeCode, ...).</summary>
    Task<JsonElement> GetEmployeeGroupMembersAsync(string groupId, CancellationToken ct);

    /// <summary>POST ProjectEmployee/GetProjectEmployeeByProjectId?projectId={guid} (read, PO-approved): the people assigned to one project (EmployeeId, RoleName, StartTime, EndTime, ...). Bare array.</summary>
    Task<IReadOnlyList<JsonElement>> GetProjectEmployeesAsync(string projectId, CancellationToken ct);
}
