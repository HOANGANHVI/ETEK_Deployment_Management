using ETEK.DeploymentManagement.Application.Sys;

namespace ETEK.DeploymentManagement.Application.Abstractions;

public interface ISysSyncService
{
    /// <summary>Syncs one dataset. Never throws for SYS/config failures: they are recorded in the returned run.</summary>
    Task<SyncRunResult> SyncDatasetAsync(string dataset, string trigger, CancellationToken ct);
    /// <summary>Runs every dataset independently in dependency order; a failure in one does not stop the others.</summary>
    Task<IReadOnlyList<SyncRunResult>> SyncAllAsync(string trigger, CancellationToken ct);
}
