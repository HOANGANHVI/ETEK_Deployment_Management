using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Hrm;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ETEK.DeploymentManagement.Infrastructure.Hrm;

public sealed record HrmMeetingImportResult(int Pages, int Fetched, int Added, int Updated, bool Complete, string? StoppedBy);
public sealed record HrmMeetingCounts(int Total, int Upcoming, int Past, int Cancelled);
public sealed record HrmMeetingRow(string HrmMeetingId, string? Code, string? Name, string? TypeName, string? StatusName, string State, DateOnly? StartDate, string? StartTime,
    DateOnly? EndDate, string? EndTime, int? DurationMinutes, string? Location, string? RoomName, string? CustomerName, string? Creator, string? Role, string? AttendanceStatus, int MemberCount);
public sealed record HrmEmployeeMeetings(bool Linked, HrmMeetingCounts Counts, DateTime? LastImportedAt, IReadOnlyList<HrmMeetingRow> Items);
public sealed record HrmMeetingSummary(HrmMeetingCounts Counts, int Participants, int LinkedParticipants, DateTime? LastImportedAt);

/// <summary>
/// Mirrors HRM meetings read-only (GET my-job/meeting-list, bounded pages, no retry) with their member lists, and serves them per employee
/// through approved links only. Upcoming/Past is computed here in Asia/Ho_Chi_Minh. Nothing is written to HRM or SYS.
/// </summary>
public sealed class HrmMeetingService(AppDbContext db, HrmEmployeeClient hrm, IClock clock)
{
    public const int PerPage = 50, MaxPages = 200, MaxRows = 300;
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private DateTime NowVn() => clock.UtcNow.ToOffset(Vn).DateTime;

    public async Task<HrmMeetingImportResult> ImportAsync(CancellationToken ct)
    {
        var now = clock.UtcNow.UtcDateTime;
        int pages = 0, fetched = 0, added = 0, updated = 0, last = 1; string? stopped = null;
        try
        {
            for (var page = 1; page <= last && page <= MaxPages; page++)
            {
                var (items, lastPage) = await hrm.GetMeetingsPageAsync(page, PerPage, ct);
                last = lastPage; pages++; fetched += items.Count;
                var ids = items.Select(i => i.HrmMeetingId).ToList();
                var existing = await db.HrmMeetings.Where(m => ids.Contains(m.HrmMeetingId)).ToDictionaryAsync(m => m.HrmMeetingId, ct);
                db.HrmMeetingMembers.RemoveRange(await db.HrmMeetingMembers.Where(m => ids.Contains(m.HrmMeetingId)).ToListAsync(ct));   // members are replaced with HRM's current list
                foreach (var i in items.DistinctBy(i => i.HrmMeetingId))
                {
                    if (!existing.TryGetValue(i.HrmMeetingId, out var row)) { db.HrmMeetings.Add(row = new HrmMeeting { HrmMeetingId = i.HrmMeetingId, FirstSeenAt = now }); added++; }
                    else updated++;
                    row.Code = i.Code; row.Name = i.Name; row.TypeName = i.TypeName; row.StatusCode = i.StatusCode; row.StatusName = i.StatusName;
                    row.Location = i.Location; row.RoomName = i.RoomName; row.StartDate = i.StartDate; row.StartTime = i.StartTime; row.EndDate = i.EndDate; row.EndTime = i.EndTime;
                    row.DurationMinutes = i.DurationMinutes; row.CustomerName = i.CustomerName; row.Creator = i.Creator; row.LastSeenAt = now;
                    db.HrmMeetingMembers.AddRange(i.Members.Select(m => new HrmMeetingMember { HrmMeetingId = i.HrmMeetingId, EmployeeHrmId = m.EmployeeHrmId, Name = m.Name, Role = m.Role, AttendanceStatus = m.AttendanceStatus }));
                }
                await db.SaveChangesAsync(ct);
            }
        }
        catch (HrmFetchException e) { stopped = e.Error.ToString(); }
        return new HrmMeetingImportResult(pages, fetched, added, updated, stopped is null && last <= MaxPages, stopped ?? (last > MaxPages ? "PageLimit" : null));
    }

    private static HrmMeetingCounts Count(IEnumerable<string> states)
    {
        int u = 0, p = 0, c = 0, n = 0;
        foreach (var s in states) { n++; if (s == HrmMeetingState.Cancelled) c++; else if (s == HrmMeetingState.Past) p++; else u++; }
        return new HrmMeetingCounts(n, u, p, c);
    }

    public async Task<HrmMeetingSummary> SummaryAsync(CancellationToken ct)
    {
        var now = NowVn();
        var meetings = await db.HrmMeetings.AsNoTracking().Select(m => new { m.StatusCode, m.StartDate, m.EndDate, m.EndTime, m.LastSeenAt }).ToListAsync(ct);
        var people = await db.HrmMeetingMembers.AsNoTracking().Select(m => m.EmployeeHrmId).Distinct().ToListAsync(ct);
        var approved = (await db.HrmEmployeeLinks.AsNoTracking().Where(l => l.Status == LinkStatus.Approved).Select(l => l.HrmEmployeeId).ToListAsync(ct)).ToHashSet();
        return new HrmMeetingSummary(Count(meetings.Select(m => HrmMeetingState.Of(m.StatusCode, m.EndDate, m.EndTime, m.StartDate, now))), people.Count, people.Count(approved.Contains),
            meetings.Count == 0 ? null : meetings.Max(m => m.LastSeenAt));
    }

    /// <summary>Meetings where an HRM person approved for this SYS employee is a member. No approved link → Linked=false and nothing is shown.</summary>
    public async Task<HrmEmployeeMeetings> ForEmployeeAsync(string sysEmployeeId, CancellationToken ct)
    {
        var hrmIds = await db.HrmEmployeeLinks.AsNoTracking().Where(l => l.Status == LinkStatus.Approved && l.SysEmployeeId == sysEmployeeId).Select(l => l.HrmEmployeeId).ToListAsync(ct);
        if (hrmIds.Count == 0) return new HrmEmployeeMeetings(false, new HrmMeetingCounts(0, 0, 0, 0), null, []);
        var now = NowVn();
        var mine = await db.HrmMeetingMembers.AsNoTracking().Where(m => hrmIds.Contains(m.EmployeeHrmId)).ToListAsync(ct);
        var ids = mine.Select(m => m.HrmMeetingId).Distinct().ToList();
        var meetings = await db.HrmMeetings.AsNoTracking().Where(m => ids.Contains(m.HrmMeetingId)).ToListAsync(ct);
        var sizes = await db.HrmMeetingMembers.AsNoTracking().Where(m => ids.Contains(m.HrmMeetingId)).GroupBy(m => m.HrmMeetingId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var rows = meetings.Select(m => (m, State: HrmMeetingState.Of(m.StatusCode, m.EndDate, m.EndTime, m.StartDate, now), Me: mine.First(x => x.HrmMeetingId == m.HrmMeetingId))).ToList();
        // upcoming first (soonest), then the most recent past ones, cancelled last
        var shown = rows.OrderBy(x => x.State == HrmMeetingState.Upcoming ? 0 : x.State == HrmMeetingState.Past ? 1 : 2)
            .ThenBy(x => x.State == HrmMeetingState.Upcoming ? x.m.StartDate?.DayNumber ?? int.MaxValue : -(x.m.StartDate?.DayNumber ?? 0)).ThenBy(x => x.m.StartTime, StringComparer.Ordinal)
            .Take(MaxRows).Select(x => new HrmMeetingRow(x.m.HrmMeetingId, x.m.Code, x.m.Name, x.m.TypeName, x.m.StatusName, x.State, x.m.StartDate, x.m.StartTime, x.m.EndDate, x.m.EndTime,
                x.m.DurationMinutes, x.m.Location, x.m.RoomName, x.m.CustomerName, x.m.Creator, x.Me.Role, x.Me.AttendanceStatus, sizes.GetValueOrDefault(x.m.HrmMeetingId))).ToList();
        return new HrmEmployeeMeetings(true, Count(rows.Select(x => x.State)), meetings.Max(m => m.LastSeenAt), shown);
    }
}
