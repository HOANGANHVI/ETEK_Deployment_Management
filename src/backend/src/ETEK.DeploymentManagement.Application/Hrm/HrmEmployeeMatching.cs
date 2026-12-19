using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ETEK.DeploymentManagement.Application.Hrm;

/// <summary>
/// D-026 (exception approved 2026-12-19): SYS and HRM share no employee id, code or email, so employees are linked by NAME only,
/// and only when the normalized name matches exactly one person on each side. Anything else stays "not linked" for the Product Owner to decide.
/// </summary>
public static partial class NameNormalizer
{
    // HRM sometimes appends the department, e.g. "Vũ Duy Khanh - P09".
    [GeneratedRegex(@"\s+-\s+P\d+\w*\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex DepartmentSuffix();

    /// <summary>Lower case, no diacritics (đ → d), letters/digits only, single spaces, department suffix removed. Null/blank → "".</summary>
    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var s = DepartmentSuffix().Replace(name.Trim(), "").Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}

public static class LinkStatus
{
    public const string Proposed = "Proposed", Approved = "Approved", Rejected = "Rejected", Ambiguous = "Ambiguous", Unmatched = "Unmatched";
}

public sealed record PersonRef(string Id, string? Name);

/// <summary>Result of matching one HRM employee. SysEmployeeId is set only for <see cref="LinkStatus.Proposed"/>; Candidates lists SYS ids for Ambiguous.</summary>
public sealed record MatchProposal(string HrmEmployeeId, string? HrmName, string Status, string? SysEmployeeId, IReadOnlyList<string> Candidates);

public static class HrmEmployeeMatcher
{
    public static IReadOnlyList<MatchProposal> Match(IReadOnlyList<PersonRef> hrm, IReadOnlyList<PersonRef> sys)
    {
        var sysBy = sys.Where(s => NameNormalizer.Normalize(s.Name).Length > 0).GroupBy(s => NameNormalizer.Normalize(s.Name)).ToDictionary(g => g.Key, g => g.Select(x => x.Id).Distinct().ToList());
        var hrmCount = hrm.Where(h => NameNormalizer.Normalize(h.Name).Length > 0).GroupBy(h => NameNormalizer.Normalize(h.Name)).ToDictionary(g => g.Key, g => g.Select(x => x.Id).Distinct().Count());

        return hrm.Select(h =>
        {
            var key = NameNormalizer.Normalize(h.Name);
            if (key.Length == 0 || !sysBy.TryGetValue(key, out var found)) return new MatchProposal(h.Id, h.Name, LinkStatus.Unmatched, null, []);
            // 1–1 on both sides, otherwise a wrong person could be linked
            return found.Count == 1 && hrmCount[key] == 1
                ? new MatchProposal(h.Id, h.Name, LinkStatus.Proposed, found[0], found)
                : new MatchProposal(h.Id, h.Name, LinkStatus.Ambiguous, null, found);
        }).ToList();
    }
}
