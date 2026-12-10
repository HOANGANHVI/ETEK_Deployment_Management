using System.Text.Json;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Domain.Tasks;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ETEK.DeploymentManagement.Infrastructure.Sync;

/// <summary>
/// Records the derived state of every plan item after each plan sync so that history (times an item became overdue, whether it was
/// finished on time) can be counted. Purely local: reads the mirror, writes only plan_item_snapshot. Idempotent: running twice with the
/// same data changes nothing but LastObservedAt. Rows are never deleted. History starts at the first run (no backfill is invented).
/// </summary>
public static class PlanSnapshotRecorder
{
    public static async Task<int> RecordAsync(AppDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var existing = await db.PlanItemSnapshots.ToDictionaryAsync(s => s.ProjectId + "|" + s.ItemId, StringComparer.Ordinal, ct);
        var t = now.UtcDateTime;
        var todayVn = DueStateCalculator.TodayVn(now);
        var written = 0;
        var records = await db.SysRecords.AsNoTracking().Where(r => r.Dataset == SysDatasets.ProjectPlan).ToListAsync(ct);
        foreach (var rec in records)
        {
            foreach (var it in SysDataQueries.ParsePlanPayload(rec.PayloadJson, now))
            {
                if (string.IsNullOrEmpty(it.Id)) continue;
                var key = rec.SysId + "|" + it.Id;
                var assignees = JsonSerializer.Serialize((it.AssigneeIds ?? []).OrderBy(x => x, StringComparer.Ordinal));
                var leaf = it.ChildCount == 0;
                if (!existing.TryGetValue(key, out var s))
                {
                    // first sight: nothing before this moment is known, so no episode / completion time is invented
                    existing[key] = s = new PlanItemSnapshot
                    {
                        ProjectId = rec.SysId, ItemId = it.Id, FirstObservedAt = t, LastObservedAt = t, FirstObservedState = it.State, LastState = it.State,
                        IsLeaf = leaf, AssigneeIdsJson = assignees, PlanDueDate = it.PlanDueDate,
                    };
                    db.PlanItemSnapshots.Add(s);
                    written++;
                    continue;
                }
                var prev = s.LastState;
                if (it.State == ProvisionalStatusRules.Overdue && prev != ProvisionalStatusRules.Overdue)
                {
                    s.OverdueEpisodes++; s.FirstOverdueAt ??= t;
                }
                if (it.State == ProvisionalStatusRules.Completed && prev != ProvisionalStatusRules.Completed && s.DoneObservedAt is null)
                {
                    s.DoneObservedAt = t;
                    var due = ParseDate(it.PlanDueDate);
                    s.DoneLate = due is null ? null : todayVn > due.Value;   // date SYSTEM observed completion vs planned due date
                }
                s.LastState = it.State; s.LastObservedAt = t; s.IsLeaf = leaf; s.AssigneeIdsJson = assignees; s.PlanDueDate = it.PlanDueDate;
            }
        }
        await db.SaveChangesAsync(ct);
        return written;
    }

    internal static DateOnly? ParseDate(string? s) =>
        s is { Length: >= 10 } && DateOnly.TryParse(s.AsSpan(0, 10), out var d) ? d : null;
}
