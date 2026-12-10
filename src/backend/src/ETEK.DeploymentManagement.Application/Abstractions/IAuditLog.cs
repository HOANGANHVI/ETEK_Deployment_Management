namespace ETEK.DeploymentManagement.Application.Abstractions;

/// <summary>Append-only audit trail for manual sync and administrative actions. Never store secrets in detail.</summary>
public interface IAuditLog
{
    Task RecordAsync(string actor, string action, string? target, string outcome, string? detail, CancellationToken ct);
}
