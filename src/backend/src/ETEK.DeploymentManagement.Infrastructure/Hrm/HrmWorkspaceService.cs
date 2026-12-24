using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ETEK.DeploymentManagement.Infrastructure.Hrm;

public sealed record HrmWorkspaceImportResult(int Workspaces, int WithTasks, int Skipped, int Pages, int Fetched, int Added, int Updated, bool Complete, string? StoppedBy);

/// <summary>
/// Reads the tasks of every HRM group the account belongs to (GET only, bounded, no retry), because the general task list shows only part of them.
/// Only group ids, names and task rows are read: chat messages and direct conversations are never requested.
/// A group the account may not read (403) is skipped; an expired token (401) stops everything at once. Nothing is written to HRM or SYS.
/// </summary>
public sealed class HrmWorkspaceService(AppDbContext db, HrmEmployeeClient hrm, IClock clock)
{
    public const int PerPage = 50, MaxWorkspaces = 100, MaxPagesPerWorkspace = 20;

    public async Task<HrmWorkspaceImportResult> ImportAsync(CancellationToken ct)
    {
        var now = clock.UtcNow.UtcDateTime;
        int workspaces = 0, withTasks = 0, skipped = 0, pages = 0, fetched = 0, added = 0, updated = 0; string? stopped = null;
        try
        {
            var (list, paged) = await hrm.GetWorkspacesAsync(ct);
            if (paged) stopped = "WorkspaceListPaged";   // more groups exist than one page shows; the cursor parameter was never observed
            foreach (var ws in list.Take(MaxWorkspaces))
            {
                workspaces++;
                try
                {
                    if (!await hrm.WorkspaceHasTasksAsync(ws.Id, ct)) continue;
                    withTasks++;
                    int got = 0, total = 0, last = 1;
                    for (var page = 1; page <= last && page <= MaxPagesPerWorkspace; page++)
                    {
                        var (items, lastPage, t) = await hrm.GetWorkspaceTasksPageAsync(ws.Id, page, PerPage, ct);
                        last = lastPage; total = t; pages++; got += items.Count; fetched += items.Count;
                        var ids = items.Select(i => i.HrmTaskId).ToList();
                        var existing = await db.HrmTasks.Where(x => ids.Contains(x.HrmTaskId)).ToDictionaryAsync(x => x.HrmTaskId, ct);
                        foreach (var i in items.DistinctBy(i => i.HrmTaskId))
                        {
                            if (!existing.TryGetValue(i.HrmTaskId, out var row)) { db.HrmTasks.Add(row = new HrmTask { HrmTaskId = i.HrmTaskId, FirstSeenAt = now }); added++; }
                            else updated++;
                            // a group list has fewer fields than assign/tasks: never blank what that list already gave
                            row.Code = i.Code ?? row.Code; row.Title = i.Title ?? row.Title; row.StatusCode = i.StatusCode; row.StatusText = i.StatusText ?? row.StatusText;
                            row.AssigneeHrmId = i.AssigneeHrmId ?? row.AssigneeHrmId; row.AssigneeName = i.AssigneeName ?? row.AssigneeName; row.CreatedByName = i.CreatedByName ?? row.CreatedByName;
                            row.StartDate = i.StartDate ?? row.StartDate; row.DueDate = i.DueDate ?? row.DueDate; row.DueTime = i.DueTime ?? row.DueTime;
                            row.DeadlineStateText = i.DeadlineStateText ?? row.DeadlineStateText;
                            row.WorkspaceId = ws.Id; row.WorkspaceName = ws.Name; row.LastSeenAt = now;
                        }
                        await db.SaveChangesAsync(ct);
                    }
                    if (last > MaxPagesPerWorkspace || got < total) stopped ??= "Truncated";   // HRM says there are more rows than were returned
                }
                catch (HrmFetchException e) when (e.Error == HrmFetchError.Forbidden) { skipped++; }
            }
            if (list.Count > MaxWorkspaces) stopped ??= "WorkspaceLimit";
        }
        catch (HrmFetchException e) { stopped = e.Error.ToString(); }
        return new HrmWorkspaceImportResult(workspaces, withTasks, skipped, pages, fetched, added, updated, stopped is null, stopped);
    }
}
