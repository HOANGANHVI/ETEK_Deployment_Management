using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Hrm;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ETEK.DeploymentManagement.Infrastructure.Hrm;

public sealed record HrmLinkRow(string HrmEmployeeId, string? HrmName, string Status, string? SysEmployeeId, string? SysName, string? SysCode,
    IReadOnlyList<PersonRef> Candidates, DateTime? DecidedAt, string? DecidedBy);

public sealed record HrmLinkSummary(int Total, int Proposed, int Approved, int Rejected, int Ambiguous, int Unmatched);

public sealed record HrmLinkList(HrmLinkSummary Summary, IReadOnlyList<HrmLinkRow> Items);

/// <summary>Builds and stores proposed HRM↔SYS employee links. Decisions already made by a person are never overwritten by a new proposal.</summary>
public sealed class HrmEmployeeLinkService(AppDbContext db, IClock clock)
{
    private sealed record Sys(string Id, string? Name, string? Code);

    private async Task<List<Sys>> SysEmployeesAsync(CancellationToken ct)
    {
        var rows = await db.SysRecords.AsNoTracking().Where(r => r.Dataset == SysDatasets.Employee).ToListAsync(ct);
        return rows.Select(r =>
        {
            using var d = JsonDocument.Parse(r.PayloadJson);
            string? S(string k) => d.RootElement.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            return new Sys(r.SysId, S("EmployeeName"), S("EmployeeCode"));
        }).ToList();
    }

    /// <summary>Matches the given HRM employees against the SYS roster and stores the proposals.</summary>
    public async Task<HrmLinkSummary> ProposeAsync(IReadOnlyList<PersonRef> hrm, CancellationToken ct)
    {
        var sys = await SysEmployeesAsync(ct);
        var proposals = HrmEmployeeMatcher.Match(hrm.Where(h => !string.IsNullOrWhiteSpace(h.Id)).DistinctBy(h => h.Id).ToList(), sys.Select(s => new PersonRef(s.Id, s.Name)).ToList());
        var existing = await db.HrmEmployeeLinks.ToDictionaryAsync(x => x.HrmEmployeeId, ct);
        var now = clock.UtcNow.UtcDateTime;
        foreach (var p in proposals)
        {
            if (!existing.TryGetValue(p.HrmEmployeeId, out var row))
            {
                db.HrmEmployeeLinks.Add(new HrmEmployeeLink { HrmEmployeeId = p.HrmEmployeeId, HrmName = p.HrmName, SysEmployeeId = p.SysEmployeeId, Status = p.Status, ProposedAt = now });
                continue;
            }
            row.HrmName = p.HrmName;
            if (row.Status is LinkStatus.Approved or LinkStatus.Rejected) continue;   // a person's decision stands
            row.Status = p.Status; row.SysEmployeeId = p.SysEmployeeId; row.ProposedAt = now;
        }
        await db.SaveChangesAsync(ct);
        return await SummaryAsync(ct);
    }

    public async Task<HrmLinkList> ListAsync(CancellationToken ct)
    {
        var sys = (await SysEmployeesAsync(ct)).ToDictionary(s => s.Id, StringComparer.Ordinal);
        var links = await db.HrmEmployeeLinks.AsNoTracking().OrderBy(x => x.HrmName).ToListAsync(ct);
        var byName = sys.Values.Where(s => NameNormalizer.Normalize(s.Name).Length > 0).GroupBy(s => NameNormalizer.Normalize(s.Name)).ToDictionary(g => g.Key, g => g.ToList());
        var items = links.Select(l =>
        {
            var cands = l.Status == LinkStatus.Ambiguous && byName.TryGetValue(NameNormalizer.Normalize(l.HrmName), out var c) ? c.Select(s => new PersonRef(s.Id, s.Name)).ToList() : [];
            sys.TryGetValue(l.SysEmployeeId ?? "", out var s);
            return new HrmLinkRow(l.HrmEmployeeId, l.HrmName, l.Status, l.SysEmployeeId, s?.Name, s?.Code, cands, l.DecidedAt, l.DecidedBy);
        }).ToList();
        return new HrmLinkList(Summarize(links), items);
    }

    /// <summary>Approve (optionally choosing the SYS person for an ambiguous row) or reject. Returns null when the HRM id is unknown; throws on a SYS id that is not in the roster.</summary>
    public async Task<HrmLinkRow?> DecideAsync(string hrmId, bool approve, string? sysEmployeeId, string actor, CancellationToken ct)
    {
        var row = await db.HrmEmployeeLinks.FirstOrDefaultAsync(x => x.HrmEmployeeId == hrmId, ct);
        if (row is null) return null;
        var sys = await SysEmployeesAsync(ct);
        if (approve)
        {
            var target = string.IsNullOrWhiteSpace(sysEmployeeId) ? row.SysEmployeeId : sysEmployeeId;
            if (target is null || sys.All(s => s.Id != target)) throw new ArgumentException("SysEmployeeId is missing or not in the SYS employee list.");
            row.SysEmployeeId = target; row.Status = LinkStatus.Approved;
        }
        else { row.Status = LinkStatus.Rejected; row.SysEmployeeId = null; }
        row.DecidedAt = clock.UtcNow.UtcDateTime; row.DecidedBy = actor;
        await db.SaveChangesAsync(ct);
        var s = sys.FirstOrDefault(x => x.Id == row.SysEmployeeId);
        return new HrmLinkRow(row.HrmEmployeeId, row.HrmName, row.Status, row.SysEmployeeId, s?.Name, s?.Code, [], row.DecidedAt, row.DecidedBy);
    }

    private async Task<HrmLinkSummary> SummaryAsync(CancellationToken ct) => Summarize(await db.HrmEmployeeLinks.AsNoTracking().ToListAsync(ct));

    private static HrmLinkSummary Summarize(List<HrmEmployeeLink> l) => new(l.Count,
        l.Count(x => x.Status == LinkStatus.Proposed), l.Count(x => x.Status == LinkStatus.Approved), l.Count(x => x.Status == LinkStatus.Rejected),
        l.Count(x => x.Status == LinkStatus.Ambiguous), l.Count(x => x.Status == LinkStatus.Unmatched));
}
