namespace ETEK.DeploymentManagement.Domain.Employees;

// Local mirror of SYS employee data. SYS remains the source of truth.
public sealed class SysEmployee
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public required string SysEmployeeId { get; init; }
    public string? EmployeeCode { get; init; }
    public required string DisplayName { get; init; }
    public string? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public string? EmployeeGroupId { get; init; }
    public DateTimeOffset? SourceUpdatedAt { get; init; }
    public DateTimeOffset LastSyncedAt { get; init; }
}
