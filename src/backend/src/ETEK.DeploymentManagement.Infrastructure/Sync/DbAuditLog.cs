using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Security;
using ETEK.DeploymentManagement.Infrastructure.Persistence;

namespace ETEK.DeploymentManagement.Infrastructure.Sync;

public sealed class DbAuditLog(AppDbContext db, IClock clock) : IAuditLog
{
    public async Task RecordAsync(string actor, string action, string? target, string outcome, string? detail, CancellationToken ct)
    {
        db.AuditLog.Add(new AuditLogEntry
        {
            At = clock.UtcNow.UtcDateTime, Actor = Trim(actor, 128)!, Action = Trim(action, 64)!, Target = Trim(target, 128),
            Outcome = Trim(outcome, 32)!, Detail = Trim(detail, 1000),
        });
        await db.SaveChangesAsync(ct);
    }

    private static string? Trim(string? s, int n) => s is null ? null : s.Length > n ? s[..n] : s;
}

/// <summary>No trusted Team Lead to employee source exists yet (D-008 BLOCKED): always unknown, so Team Lead scope is denied.</summary>
public sealed class UnconfiguredOrgDirectory : IOrgDirectory
{
    public Task<IReadOnlySet<string>?> GetManagedEmployeeIdsAsync(string teamLeadEmployeeId, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<string>?>(null);
}
