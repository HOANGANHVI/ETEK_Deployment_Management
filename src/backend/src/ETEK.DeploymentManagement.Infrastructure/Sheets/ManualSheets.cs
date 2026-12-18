using System.Globalization;
using System.Text.RegularExpressions;

namespace ETEK.DeploymentManagement.Infrastructure.Sheets;

public sealed record ManualProject(string Code, string Dept, string Stage, string Progress, double Revenue, int DaysLate);
public sealed record LateNote(string Cause, string Action);

/// <summary>Turns the department's published sheets into typed rows. Columns are found by their header text, not by position.</summary>
public static class ManualSheets
{
    public static readonly string[] Stages = ["Thiết kế", "Vật tư", "Giao hàng", "Lắp đặt", "Test tại KH", "Chuyển giao", "Nghiệm thu"];
    private static readonly Regex Digits = new(@"[^\d]", RegexOptions.Compiled);

    private static string Cell(IReadOnlyList<string> row, int i) => i >= 0 && i < row.Count ? row[i].Trim() : "";
    private static int Find(IReadOnlyList<string> header, string name) =>
        header.ToList().FindIndex(h => string.Equals(h.Trim(), name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Figures like "  13,006,848,500 " or "#N/A" become numbers (0 when there is none).</summary>
    public static double Number(string text)
    {
        var d = Digits.Replace(text, "");
        return d.Length is > 0 and < 16 && !text.Contains('#') ? double.Parse(d, CultureInfo.InvariantCulture) : 0;
    }

    public static List<ManualProject> Projects(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        if (rows.Count < 2) return [];
        var h = rows[0];
        int code = Find(h, "MÃ DA"), revenue = Find(h, "DOANH THU"), stage = Find(h, "TRẠNG THÁI"), progress = Find(h, "Tiến độ"), days = Find(h, "Số ngày chậm");
        // the department code sits under a blank header; the second header row labels it "Phòng KD"
        var dept = rows[1].ToList().FindIndex(c => string.Equals(c.Trim(), "Phòng KD", StringComparison.OrdinalIgnoreCase));
        if (code < 0) return [];
        return rows.Skip(1).Where(r => Cell(r, code).Length > 0)
            .Select(r => new ManualProject(Cell(r, code), Cell(r, dept), Cell(r, stage), Cell(r, progress), Number(Cell(r, revenue)), (int)Number(Cell(r, days))))
            .ToList();
    }

    /// <summary>Cause and action typed for late solutions/projects, keyed by their code.</summary>
    public static Dictionary<string, LateNote> LateNotes(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var notes = new Dictionary<string, LateNote>(StringComparer.OrdinalIgnoreCase);
        if (rows.Count == 0) return notes;
        int code = Math.Max(0, Find(rows[0], "MÃ GP")), cause = Find(rows[0], "NGUYÊN NHÂN"), action = Find(rows[0], "HÀNH ĐỘNG");
        if (cause < 0 || action < 0) return notes;
        foreach (var r in rows.Skip(1))
        {
            var c = Cell(r, code);
            if (c.Length > 0 && (Cell(r, cause).Length > 0 || Cell(r, action).Length > 0)) notes[c] = new LateNote(Cell(r, cause), Cell(r, action));
        }
        return notes;
    }

    public static List<IReadOnlyList<string>> Issues(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var headerAt = rows.ToList().FindIndex(r => Find(r, "MÃ DA") >= 0 && Find(r, "Tình trạng") >= 0);
        if (headerAt < 0) return [];
        var h = rows[headerAt];
        int[] pick = [Find(h, "STT"), Find(h, "MÃ DA"), Find(h, "TÊN DA"), Find(h, "Giai đoạn"), Find(h, "Vấn đề khó khăn ảnh hưởng đến tiến độ"), Find(h, "Phương án đề xuất ( nếu có )"), Find(h, "Kế hoạch"), Find(h, "Tình trạng")];
        return rows.Skip(headerAt + 1).Where(r => Cell(r, pick[1]).Length > 0)
            .Select(r => (IReadOnlyList<string>)pick.Select(i => Short(Cell(r, i))).ToList()).ToList();
    }

    public static List<IReadOnlyList<string>> Apps(IReadOnlyList<IReadOnlyList<string>> rows) =>
        rows.Skip(2).Where(r => Cell(r, 0).Length > 0 && Cell(r, 2).Length > 0)
            .Select(r => (IReadOnlyList<string>)Enumerable.Range(1, 8).Select(i => Cell(r, i)).ToList()).ToList();

    /// <summary>Long free text is cut so one issue cannot fill the page; line breaks become spaces.</summary>
    private static string Short(string s)
    {
        var flat = Regex.Replace(s, @"\s*[\r\n]+\s*", " ");
        return flat.Length <= 260 ? flat : flat[..257] + "…";
    }
}
