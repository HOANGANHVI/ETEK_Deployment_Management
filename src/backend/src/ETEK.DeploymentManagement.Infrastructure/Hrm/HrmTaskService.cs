using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Hrm;
using ETEK.DeploymentManagement.Domain.Tasks;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ETEK.DeploymentManagement.Infrastructure.Hrm;

public sealed record HrmTaskImportResult(int Pages, int Fetched, int Added, int Updated, bool Complete, string? StoppedBy);
public sealed record HrmTaskCounts(int Total, int Open, int Overdue, int Done);
public sealed record HrmTaskRow(string HrmTaskId, string? Code, string? Title, string? TaskType, string? StatusText, string State, DateOnly? StartDate, DateOnly? DueDate,
    string? DueTime, decimal? EstimatedHours, string? SolutionCode, string? SolutionName, string? ProspectiveProjectCode, string? ProspectiveProjectName, string? CreatedByName, string? WorkspaceName);
public sealed record HrmEmployeeTasks(bool Linked, HrmTaskCounts Counts, DateTime? LastImportedAt, IReadOnlyList<HrmTaskRow> Items);
public sealed record HrmTaskSummary(HrmTaskCounts Counts, int Assignees, int LinkedAssignees, DateTime? LastImportedAt);

/// <summary>
/// Mirrors HRM tasks read-only (GET assign/tasks, bounded pages, no retry) and serves them per employee through approved links only.
/// The overdue state is computed here in Asia/Ho_Chi_Minh; it is never taken from HRM's own text. Nothing is written to HRM or SYS.
/// </summary>
public sealed class HrmTaskService(AppDbContext db, HrmEmployeeClient hrm, IClock clock)
{
    public const int PerPage = 50, MaxPages = 200, MaxRows = 300;

    public async Task<HrmTaskImportResult> ImportAsync(CancellationToken ct)
    {
        var now = clock.UtcNow.UtcDateTime;
        int pages = 0, fetched = 0, added = 0, updated = 0, last = 1; string? stopped = null;
        try
        {
            for (var page = 1; page <= last && page <= MaxPages; page++)
            {
                var (items, lastPage) = await hrm.GetTasksPageAsync(page, PerPage, ct);
                last = lastPage; pages++; fetched += items.Count;
                var ids = items.Select(i => i.HrmTaskId).ToList();
                var existing = await db.HrmTasks.Where(t => ids.Contains(t.HrmTaskId)).ToDictionaryAsync(t => t.HrmTaskId, ct);
                foreach (var i in items.DistinctBy(i => i.HrmTaskId))
                {
                    if (!existing.TryGetValue(i.HrmTaskId, out var row)) { db.HrmTasks.Add(row = new HrmTask { HrmTaskId = i.HrmTaskId, FirstSeenAt = now }); added++; }
                    else updated++;
                    row.Code = i.Code; row.Title = i.Title; row.TaskType = i.TaskType; row.StatusCode = i.StatusCode; row.StatusText = i.StatusText;
                    row.AssigneeHrmId = i.AssigneeHrmId; row.AssigneeName = i.AssigneeName; row.CreatedByName = i.CreatedByName;
                    row.StartDate = i.StartDate; row.DueDate = i.DueDate; row.DueTime = i.DueTime; row.EstimatedHours = i.EstimatedHours;
                    row.SolutionCode = i.SolutionCode; row.SolutionName = i.SolutionName;
                    row.ProspectiveProjectCode = i.ProspectiveProjectCode; row.ProspectiveProjectName = i.ProspectiveProjectName;
                    row.DeadlineStateText = i.DeadlineStateText; row.LastSeenAt = now;
                }
                await db.SaveChangesAsync(ct);   // each page is kept even if a later one fails (idempotent upsert)
            }
        }
        catch (HrmFetchException e) { stopped = e.Error.ToString(); }
        return new HrmTaskImportResult(pages, fetched, added, updated, stopped is null && last <= MaxPages, stopped ?? (last > MaxPages ? "PageLimit" : null));
    }

    private static HrmTaskCounts Count(IEnumerable<string> states)
    {
        int o = 0, v = 0, d = 0, n = 0;
        foreach (var s in states) { n++; if (s == HrmTaskState.Done) d++; else if (s == HrmTaskState.Overdue) v++; else o++; }
        return new HrmTaskCounts(n, o, v, d);
    }

    public async Task<HrmTaskSummary> SummaryAsync(CancellationToken ct)
    {
        var today = DueStateCalculator.TodayVn(clock.UtcNow);
        var tasks = await db.HrmTasks.AsNoTracking().Select(t => new { t.StatusCode, t.DueDate, t.AssigneeHrmId, t.LastSeenAt }).ToListAsync(ct);
        var approved = (await db.HrmEmployeeLinks.AsNoTracking().Where(l => l.Status == LinkStatus.Approved).Select(l => l.HrmEmployeeId).ToListAsync(ct)).ToHashSet();
        var assignees = tasks.Where(t => t.AssigneeHrmId is not null).Select(t => t.AssigneeHrmId!).Distinct().ToList();
        return new HrmTaskSummary(Count(tasks.Select(t => HrmTaskState.Of(t.StatusCode, t.DueDate, today))), assignees.Count, assignees.Count(approved.Contains),
            tasks.Count == 0 ? null : tasks.Max(t => t.LastSeenAt));
    }

    /// <summary>Tasks assigned to the HRM person(s) a human has approved for this SYS employee. No approved link → Linked=false and nothing is shown.</summary>
    public async Task<HrmEmployeeTasks> ForEmployeeAsync(string sysEmployeeId, CancellationToken ct)
    {
        var hrmIds = await db.HrmEmployeeLinks.AsNoTracking().Where(l => l.Status == LinkStatus.Approved && l.SysEmployeeId == sysEmployeeId).Select(l => l.HrmEmployeeId).ToListAsync(ct);
        if (hrmIds.Count == 0) return new HrmEmployeeTasks(false, new HrmTaskCounts(0, 0, 0, 0), null, []);
        var today = DueStateCalculator.TodayVn(clock.UtcNow);
        var rows = await db.HrmTasks.AsNoTracking().Where(t => t.AssigneeHrmId != null && hrmIds.Contains(t.AssigneeHrmId)).ToListAsync(ct);
        var items = rows.Select(t => (t, State: HrmTaskState.Of(t.StatusCode, t.DueDate, today))).ToList();
        var shown = items.OrderBy(x => x.State == HrmTaskState.Done ? 2 : x.State == HrmTaskState.Overdue ? 0 : 1).ThenBy(x => x.t.DueDate ?? DateOnly.MaxValue).ThenBy(x => x.t.Code, StringComparer.Ordinal)
            .Take(MaxRows).Select(x => new HrmTaskRow(x.t.HrmTaskId, x.t.Code, x.t.Title, x.t.TaskType, x.t.StatusText, x.State, x.t.StartDate, x.t.DueDate, x.t.DueTime, x.t.EstimatedHours,
                x.t.SolutionCode, x.t.SolutionName, x.t.ProspectiveProjectCode, x.t.ProspectiveProjectName, x.t.CreatedByName, x.t.WorkspaceName)).ToList();
        return new HrmEmployeeTasks(true, Count(items.Select(x => x.State)), rows.Count == 0 ? null : rows.Max(t => t.LastSeenAt), shown);
    }
}
