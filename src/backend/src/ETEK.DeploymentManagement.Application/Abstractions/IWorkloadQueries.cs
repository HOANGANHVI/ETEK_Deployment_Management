using ETEK.DeploymentManagement.Application.Sys;

namespace ETEK.DeploymentManagement.Application.Abstractions;

public interface IWorkloadQueries
{
    Task<WorkloadOverview> GetOverviewAsync(int weeksBack, int weeksAhead, CancellationToken ct);
    Task<AccountWorkloadDetail?> GetAccountAsync(string accountId, int weeksBack, int weeksAhead, CancellationToken ct);
}
