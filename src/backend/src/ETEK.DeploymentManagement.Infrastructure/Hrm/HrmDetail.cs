using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ETEK.DeploymentManagement.Infrastructure.Hrm;

public sealed record HrmDetailField(string Label, string Value);
public sealed record HrmDetailText(string Label, string Text);
public sealed record HrmDetailList(string Title, IReadOnlyList<string> Items);

/// <summary>
/// Content of one HRM task or meeting, read live from HRM when a person opens it (nothing is stored). Read-only.
/// Shapes observed in the HAR of 2026-12-24 (GET assign/tasks/{id}, GET assign/meeting/{id}); fields never seen with content (tags, checklists, attachments...) are read by best-effort name keys.
/// </summary>
public sealed record HrmDetail(string Kind, string Id, string? Code, string? Title, IReadOnlyList<HrmDetailField> Fields, IReadOnlyList<HrmDetailText> Texts, IReadOnlyList<HrmDetailList> Lists);

public static partial class HrmDetailParser
{
    private const int MaxItems = 100, MaxText = 20000;

    public static HrmDetail ParseTask(string json) => Parse(json, "task", d =>
    {
        var f = new List<HrmDetailField>();
        void Add(string label, string? v) { if (!string.IsNullOrWhiteSpace(v)) f.Add(new(label, v.Trim())); }
        Add("Mã", S(d, "code")); Add("Loại", S(d, "task_type_text")); Add("Trạng thái", S(d, "status_text")); Add("Ưu tiên", S(d, "priority_name"));
        Add("Tình trạng hạn", S(d, "deadline_state_text"));
        Add("Người thực hiện", S(d, "assignee_label") ?? Nested(d, "assignee", "fullname"));
        Add("Người duyệt", S(d, "approver_label")); Add("Người giao", S(d, "assigned_by_label")); Add("Người tạo", S(d, "created_by_label") ?? S(d, "created_by_name"));
        Add("Bắt đầu", S(d, "start_date")); Add("Hạn", Join(" ", S(d, "due_date"), S(d, "due_time")));
        Add("Giờ ước tính", S(d, "estimated_hours")); Add("Giờ thực tế", S(d, "actual_hours")); Add("Tiến độ (%)", S(d, "progress_percent"));
        Add("Hoàn thành lúc", S(d, "completed_at")); Add("Giải pháp", Join(" – ", S(d, "solution_code"), S(d, "solution_name")));
        Add("Dự án", Join(" – ", S(d, "project_code"), S(d, "project_name"))); Add("Không gian làm việc", S(d, "workspace_name"));
        Add("Số bình luận", S(d, "comments_count")); Add("Cập nhật lần cuối", S(d, "updated_at"));
        var t = Texts(d, ("Mô tả", "description"), ("Kết quả", "result_text"), ("Lý do từ chối", "reject_reason"));
        var l = new List<HrmDetailList>();
        AddList(l, "Thẻ", d, "tags"); AddList(l, "Checklist", d, "checklists"); AddList(l, "Việc con", d, "children", "subtasks");
        AddList(l, "Tệp đính kèm", d, "attachments"); AddList(l, "Tệp kết quả", d, "result_attachments");
        if (d.TryGetProperty("history", out var h) && h.ValueKind == JsonValueKind.Array)
        {
            var lines = h.EnumerateArray().Take(MaxItems).Select(x => x.ValueKind != JsonValueKind.Object ? null
                : Join(" · ", S(x, "changed_at"), S(x, "changed_by_name"), Join(" ", S(x, "action"), Join(" → ", Flat(S(x, "old_value")), Flat(S(x, "new_value")))))).Where(x => x is not null).Select(x => x!).ToList();
            if (lines.Count > 0) l.Add(new("Lịch sử thay đổi", lines));
        }
        return (S(d, "code"), S(d, "title"), f, t, l);
    });

    public static HrmDetail ParseMeeting(string json) => Parse(json, "meeting", d =>
    {
        var f = new List<HrmDetailField>();
        void Add(string label, string? v) { if (!string.IsNullOrWhiteSpace(v)) f.Add(new(label, v.Trim())); }
        Add("Mã", S(d, "code")); Add("Loại", S(d, "meeting_type_name")); Add("Trạng thái", S(d, "status_name"));
        Add("Địa điểm", S(d, "location")); Add("Phòng họp", Nested(d, "meeting_room", "name")); Add("Họp trực tuyến", S(d, "online_link"));
        Add("Bắt đầu", Join(" ", S(d, "start_date"), S(d, "start_time"))); Add("Kết thúc", Join(" ", S(d, "end_date"), S(d, "end_time")));
        Add("Thời lượng (phút)", S(d, "duration_minutes")); Add("Chủ trì", S(d, "host_name")); Add("Khách hàng", S(d, "customer_name"));
        Add("Người tạo", S(d, "creator_label") ?? S(d, "creator")); Add("Hạn báo cáo", S(d, "report_deadline"));
        var t = Texts(d, ("Nội dung", "content"), ("Ghi chú", "note"), ("Kết luận", "conclusion"), ("Lý do hủy", "cancel_reason_text"));
        var l = new List<HrmDetailList>();
        if (d.TryGetProperty("company_members", out var m) && m.ValueKind == JsonValueKind.Array)
        {
            var rows = m.EnumerateArray().Take(MaxItems).Where(x => x.ValueKind == JsonValueKind.Object)
                .Select(x => Join(" · ", S(x, "name"), S(x, "role"), AttendanceText(S(x, "attendance_status")))).Where(x => x is not null).Select(x => x!).ToList();
            if (rows.Count > 0) l.Add(new("Thành viên công ty", rows));
        }
        AddList(l, "Thành viên khách hàng", d, "customer_members"); AddList(l, "Báo cáo", d, "reports"); AddList(l, "Dự án", d, "projects");
        AddList(l, "Tệp đính kèm", d, "attachments"); AddList(l, "Tệp chuẩn bị", d, "prepare_attachments");
        return (S(d, "code"), S(d, "name"), f, t, l);
    });

    /// <summary>History values come as small JSON objects such as {"Trạng thái":"Đang thực hiện"}; show them as "Trạng thái: Đang thực hiện".</summary>
    private static string? Flat(string? v)
    {
        if (v is null || !v.TrimStart().StartsWith('{')) return v;
        try
        {
            using var d = JsonDocument.Parse(v);
            var parts = d.RootElement.EnumerateObject().Select(p => p.Value.ValueKind == JsonValueKind.String ? p.Name + ": " + p.Value.GetString() : p.Name + ": " + p.Value.GetRawText());
            return string.Join("; ", parts);
        }
        catch (JsonException) { return v; }
    }

    // attendance_status codes are not documented in the evidence: shown raw rather than guessed.
    private static string? AttendanceText(string? code) => code is null ? null : "mã tham dự " + code;

    private static HrmDetail Parse(string json, string kind, Func<JsonElement, (string? Code, string? Title, List<HrmDetailField> F, List<HrmDetailText> T, List<HrmDetailList> L)> build)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("data", out var d) || d.ValueKind != JsonValueKind.Object) throw new JsonException("data object missing");
            var (code, title, f, t, l) = build(d);
            return new HrmDetail(kind, S(d, "id") ?? "", code, title, f, t, l);
        }
        catch (JsonException) { throw new HrmFetchException(HrmFetchError.BadResponse, "HRM response was not the expected JSON."); }
    }

    private static string? S(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v)
        ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), JsonValueKind.True => "có", _ => null } : null;
    private static string? Nested(JsonElement e, string k, string k2) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Object ? S(v, k2) : null;
    private static string? Join(string sep, params string?[] parts) { var p = parts.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray(); return p.Length == 0 ? null : string.Join(sep, p); }

    private static List<HrmDetailText> Texts(JsonElement d, params (string Label, string Key)[] keys)
    {
        var list = new List<HrmDetailText>();
        foreach (var (label, key) in keys)
        {
            var t = PlainText(S(d, key));
            if (!string.IsNullOrWhiteSpace(t)) list.Add(new(label, t.Length > MaxText ? t[..MaxText] + "…" : t));
        }
        return list;
    }

    /// <summary>HRM stores rich text as HTML; show it as plain text (the UI never renders HRM HTML).</summary>
    public static string PlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var t = BreakTag().Replace(html, "\n");
        t = AnyTag().Replace(t, "");
        t = WebUtility.HtmlDecode(t);
        return Regex.Replace(t, @"\n{3,}", "\n\n").Trim();
    }

    private static void AddList(List<HrmDetailList> into, string title, JsonElement d, params string[] keys)
    {
        var items = new List<string>();
        foreach (var k in keys)
            if (d.TryGetProperty(k, out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var x in arr.EnumerateArray().Take(MaxItems))
                {
                    var s = x.ValueKind == JsonValueKind.String ? x.GetString() : x.ValueKind == JsonValueKind.Object ? FirstOf(x, "name", "title", "content", "file_name", "original_name", "label", "fullname", "code") : null;
                    if (!string.IsNullOrWhiteSpace(s)) items.Add(s!.Trim());
                }
        if (items.Count > 0) into.Add(new(title, items));
    }

    private static string? FirstOf(JsonElement e, params string[] keys) { foreach (var k in keys) { var v = S(e, k); if (!string.IsNullOrWhiteSpace(v)) return v; } return null; }

    [GeneratedRegex(@"<\s*(br\s*/?|/p|/div|/li)\s*>", RegexOptions.IgnoreCase)] private static partial Regex BreakTag();
    [GeneratedRegex(@"<[^>]+>")] private static partial Regex AnyTag();
}
