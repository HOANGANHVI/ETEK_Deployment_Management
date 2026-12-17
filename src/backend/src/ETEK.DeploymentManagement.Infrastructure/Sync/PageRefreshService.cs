using System.Collections.Concurrent;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.Sync;

public sealed record PageRefreshResult(bool Changed, string? Error);

/// <summary>
/// Read-only refresh of the data one page shows, only when older than Sync:OnDemandMinutes (D-019). A failed attempt
/// also starts the cooldown, so reloading a page can never hammer SYS.
/// </summary>
public sealed class PageRefreshService(
    AppDbContext db, SysSyncService sync, IClock clock, IOptions<SyncScheduleOptions> schedule, IOptions<SysIntegrationOptions> options, ILogger<PageRefreshService> logger)
{
    private static readonly ConcurrentDictionary<string, DateTime> ProjectAttempts = new();

    public static readonly IReadOnlyDictionary<string, string[]> Pages = new Dictionary<string, string[]>
    {
        ["projects"] = [SysDatasets.Project],
        ["solutions"] = [SysDatasets.Solution],
        ["requirements"] = [SysDatasets.CustomerRequirement],
        ["employees"] = [SysDatasets.Employee],
        ["project"] = [SysDatasets.Project],
        ["solution"] = [SysDatasets.Solution],
        ["requirement"] = [SysDatasets.CustomerRequirement, SysDatasets.Solution],
        ["employee"] = [SysDatasets.Employee, SysDatasets.Project, SysDatasets.Solution, SysDatasets.CustomerRequirement],
    };

    public async Task<PageRefreshResult> RefreshAsync(string page, string? id, CancellationToken ct)
    {
        if (!options.Value.Enabled) return new(false, null);
        var now = clock.UtcNow.UtcDateTime;
        var cutoff = now.AddMinutes(-Math.Max(1, schedule.Value.OnDemandMinutes));
        var changed = false;
        foreach (var ds in Pages[page])
        {
            if (await db.SyncRuns.AnyAsync(r => r.Dataset == ds && r.StartedAt > cutoff, ct)) continue;
            var r = await sync.SyncDatasetAsync(ds, "page", ct);
            changed |= r.Inserted + r.Updated > 0;
            if (r.Status == SyncStatuses.Failed) return new(changed, r.ErrorMessage);
        }
        if (page != "project" || id is null || !Guid.TryParse(id, out _)) return new(changed, null);

        // only projects already mirrored; freshness = when this project's plan was last read
        if (!await db.SysRecords.AnyAsync(r => r.Dataset == SysDatasets.Project && r.SysId == id, ct)) return new(changed, null);
        if (await db.SysRecords.AnyAsync(r => r.Dataset == SysDatasets.ProjectPlan && r.SysId == id && r.LastSeenAt > cutoff, ct)) return new(changed, null);
        if (ProjectAttempts.TryGetValue(id, out var last) && last > cutoff) return new(changed, null);
        ProjectAttempts[id] = now;
        try { changed |= await sync.SyncProjectAsync(id, ct) > 0; }
        catch (SysIntegrationException e) { return new(changed, e.Message); }
        catch (DbUpdateException e) { logger.LogWarning("Project refresh collided with another sync: {Type}", e.GetType().Name); }
        return new(changed, null);
    }
}
