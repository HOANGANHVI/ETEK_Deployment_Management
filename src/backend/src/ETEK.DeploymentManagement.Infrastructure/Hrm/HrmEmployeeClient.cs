using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Hrm;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.Hrm;

public enum HrmFetchError { NotConfigured, TokenRejected, Unavailable, BadResponse, Forbidden }

public sealed class HrmFetchException(HrmFetchError error, string message) : Exception(message)
{
    public HrmFetchError Error { get; } = error;
}

public sealed record HrmWorkspaceRef(string Id, string? Name);

public sealed record HrmTokenStatus(bool Configured, string Source, DateTime? UpdatedAt, bool Rejected, bool CanSave);

/// <summary>
/// Reads the HRM employee list. GET only, one request per call, no retry. The token pasted in the app (stored encrypted)
/// wins over the environment one. Once HRM refuses a stored token, it is not sent again until a new one is saved,
/// so a stale token can never cause repeated failed attempts against HRM.
/// </summary>
public sealed class HrmEmployeeClient(IHttpClientFactory http, IOptions<HrmIntegrationOptions> options, AppDbContext db, IConfiguration config, IClock clock)
{
    public const string ClientName = "hrm";
    private const string Path = "/api/v1/assign/tasks/employees?kem_ctv=1";

    private bool HasBaseUrl => !string.IsNullOrWhiteSpace(options.Value.BaseUrl);

    public async Task<HrmTokenStatus> StatusAsync(CancellationToken ct)
    {
        var row = await db.HrmTokens.AsNoTracking().FirstOrDefaultAsync(ct);
        var env = !string.IsNullOrWhiteSpace(options.Value.Token);
        var canSave = DbCredentialSource.Key(config) is not null;
        if (row is not null) return new HrmTokenStatus(HasBaseUrl, "app", row.UpdatedAt, row.RejectedAt is not null, canSave);
        return new HrmTokenStatus(HasBaseUrl && env, env ? "env" : "none", null, false, canSave);
    }

    /// <summary>Stores a token pasted by a person. "Bearer " prefix and surrounding spaces are tolerated; it is never logged or returned.</summary>
    public async Task SaveTokenAsync(string raw, CancellationToken ct)
    {
        if (DbCredentialSource.Key(config) is not { } key) throw new InvalidOperationException("No key available to encrypt the token.");
        var token = Normalize(raw) ?? throw new ArgumentException("Token is empty, too long or contains spaces.");
        var row = await db.HrmTokens.FirstOrDefaultAsync(ct);
        var now = clock.UtcNow.UtcDateTime;
        if (row is null) db.HrmTokens.Add(new HrmToken { TokenCipher = SecretBox.Seal(token, key), UpdatedAt = now });
        else { row.TokenCipher = SecretBox.Seal(token, key); row.UpdatedAt = now; row.RejectedAt = null; }
        await db.SaveChangesAsync(ct);
    }

    public static string? Normalize(string? raw)
    {
        var t = (raw ?? "").Trim().Trim('"');
        if (t.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) t = t[7..].Trim();
        return t.Length is >= 10 and <= 4000 && !t.Any(char.IsWhiteSpace) ? t : null;
    }

    public async Task<IReadOnlyList<PersonRef>> GetEmployeesAsync(CancellationToken ct) => Parse(await GetJsonAsync(Path, ct));

    /// <summary>One page of assign/tasks. Pagination is driven by meta.last_page; the caller bounds the number of pages.</summary>
    public async Task<(IReadOnlyList<HrmTaskRecord> Items, int LastPage)> GetTasksPageAsync(int page, int perPage, CancellationToken ct)
        => ParseTasks(await GetJsonAsync($"/api/v1/assign/tasks?sort_dir=desc&page={page}&per_page={perPage}", ct));

    public async Task<(IReadOnlyList<HrmMeetingRecord> Items, int LastPage)> GetMeetingsPageAsync(int page, int perPage, CancellationToken ct)
        => ParseMeetings(await GetJsonAsync($"/api/v1/assign/my-job/meeting-list?sort_field=created_at&sort_dir=desc&page={page}&per_page={perPage}", ct));

    /// <summary>Content of one task / meeting, fetched live on demand. The id must be digits only (it goes into the URL path).</summary>
    public async Task<HrmDetail> GetTaskDetailAsync(string id, CancellationToken ct) => HrmDetailParser.ParseTask(await GetJsonAsync($"/api/v1/assign/tasks/{DigitsOnly(id)}", ct));
    public async Task<HrmDetail> GetMeetingDetailAsync(string id, CancellationToken ct) => HrmDetailParser.ParseMeeting(await GetJsonAsync($"/api/v1/assign/meeting/{DigitsOnly(id)}", ct));
    private static string DigitsOnly(string id) => id.Length is > 0 and <= 18 && id.All(char.IsAsciiDigit) ? id : throw new ArgumentException("Invalid HRM id.");

    /// <summary>Group list from chat/conversations?filter=all: only the group (space) id and name are read, never the messages.</summary>
    public async Task<(IReadOnlyList<HrmWorkspaceRef> Items, bool Paged)> GetWorkspacesAsync(CancellationToken ct)
        => ParseWorkspaces(await GetJsonAsync("/api/v1/assign/chat/conversations?filter=all", ct));

    /// <summary>True when the group has a "tasks" tab. A 403 here means "not allowed in this group", not "bad token".</summary>
    public async Task<bool> WorkspaceHasTasksAsync(string id, CancellationToken ct)
        => ParseHasTasksTab(await GetJsonAsync($"/api/v1/assign/workspaces/{DigitsOnly(id)}", ct, forbiddenIsTokenRefusal: false));

    public async Task<(IReadOnlyList<HrmTaskRecord> Items, int LastPage, int Total)> GetWorkspaceTasksPageAsync(string id, int page, int perPage, CancellationToken ct)
        => ParseWorkspaceTasks(await GetJsonAsync($"/api/v1/assign/workspaces/{DigitsOnly(id)}/tasks?group_by=status&quick=all&view=list&per_group=20&sort_by=due_date&sort_dir=asc&page={page}&per_page={perPage}", ct, forbiddenIsTokenRefusal: false));

    private async Task<string> GetJsonAsync(string path, CancellationToken ct, bool forbiddenIsTokenRefusal = true)
    {
        var o = options.Value;
        if (!HasBaseUrl) throw new HrmFetchException(HrmFetchError.NotConfigured, "HRM base URL is not set.");
        var row = await db.HrmTokens.FirstOrDefaultAsync(ct);
        string? token; var stored = row is not null;
        if (row is not null)
        {
            if (row.RejectedAt is not null) throw new HrmFetchException(HrmFetchError.TokenRejected, "HRM already refused the saved token; paste a new one.");
            token = DbCredentialSource.Key(config) is { } k ? SecretBox.Open(row.TokenCipher, k) : null;
            if (token is null) throw new HrmFetchException(HrmFetchError.NotConfigured, "The saved token cannot be read; paste it again.");
        }
        else token = string.IsNullOrWhiteSpace(o.Token) ? null : o.Token.Trim();
        if (token is null) throw new HrmFetchException(HrmFetchError.NotConfigured, "No HRM token.");

        using var req = new HttpRequestMessage(HttpMethod.Get, o.BaseUrl.TrimEnd('/') + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        HttpResponseMessage res;
        try { res = await http.CreateClient(ClientName).SendAsync(req, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        { throw new HrmFetchException(HrmFetchError.Unavailable, "HRM is unreachable."); }
        using (res)
        {
            if (res.StatusCode == HttpStatusCode.Forbidden && !forbiddenIsTokenRefusal) throw new HrmFetchException(HrmFetchError.Forbidden, "HRM does not allow this account to read it.");
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                if (stored) { row!.RejectedAt = clock.UtcNow.UtcDateTime; await db.SaveChangesAsync(CancellationToken.None); }
                throw new HrmFetchException(HrmFetchError.TokenRejected, "HRM rejected the token (expired or invalid).");
            }
            if (!res.IsSuccessStatusCode) throw new HrmFetchException(HrmFetchError.Unavailable, $"HRM returned HTTP {(int)res.StatusCode}.");
            return await res.Content.ReadAsStringAsync(ct);
        }
    }

    /// <summary>Observed shape (HAR 2026-12-24): { data: [ { id, fullname|name, code, email, department_name } ] }.</summary>
    public static IReadOnlyList<PersonRef> Parse(string json)
    {
        try { return ParseCore(json); }
        catch (JsonException) { throw new HrmFetchException(HrmFetchError.BadResponse, "HRM response was not the expected JSON."); }
    }

    private static IReadOnlyList<PersonRef> ParseCore(string json)
    {
        using var d = JsonDocument.Parse(json);
        if (!d.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new JsonException("data array missing");
        var list = new List<PersonRef>();
        foreach (var e in data.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            string? S(string k) => e.TryGetProperty(k, out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;
            var id = S("id");
            if (string.IsNullOrWhiteSpace(id)) continue;
            var name = S("fullname"); if (string.IsNullOrWhiteSpace(name)) name = S("name");
            list.Add(new PersonRef(id.Trim(), name?.Trim()));
        }
        return list;
    }

    /// <summary>Observed (HAR 2026-12-24): { data: [ { id, code, title, task_type_text, status, status_text, assignee_id, assignee_name, start_date, due_date, ... } ], meta: { last_page } }.</summary>
    public static (IReadOnlyList<HrmTaskRecord> Items, int LastPage) ParseTasks(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            if (!d.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) throw new JsonException("data array missing");
            var last = d.RootElement.TryGetProperty("meta", out var m) && m.ValueKind == JsonValueKind.Object && m.TryGetProperty("last_page", out var lp) && lp.TryGetInt32(out var n) ? n : 1;
            var list = new List<HrmTaskRecord>();
            foreach (var e in data.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                string? S(string k) => e.TryGetProperty(k, out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;
                var id = S("id");
                if (string.IsNullOrWhiteSpace(id)) continue;
                int? status = int.TryParse(S("status"), out var sc) ? sc : null;
                decimal? est = decimal.TryParse(S("estimated_time"), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var h) ? h : null;
                list.Add(new HrmTaskRecord(id.Trim(), S("code"), S("title"), S("task_type_text"), status, S("status_text"), S("assignee_id"), S("assignee_name"), S("created_by_name"),
                    Date(S("start_date")), Date(S("due_date")), S("due_time"), est, S("solution_code"), S("solution_name"), S("prospective_project_code"), S("prospective_project_name"), S("deadline_state_text")));
            }
            return (list, Math.Max(1, last));
        }
        catch (JsonException) { throw new HrmFetchException(HrmFetchError.BadResponse, "HRM response was not the expected JSON."); }
    }

    /// <summary>Observed (HAR 2026-12-24): { data: [ { id, code, name, meeting_type_name, status, status_name, start_date, start_time, end_date, end_time, company_members: [ { employee_id, name, role, attendance_status } ] } ], meta: { last_page } }.</summary>
    public static (IReadOnlyList<HrmMeetingRecord> Items, int LastPage) ParseMeetings(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            if (!d.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) throw new JsonException("data array missing");
            var last = d.RootElement.TryGetProperty("meta", out var m) && m.ValueKind == JsonValueKind.Object && m.TryGetProperty("last_page", out var lp) && lp.TryGetInt32(out var n) ? n : 1;
            var list = new List<HrmMeetingRecord>();
            foreach (var e in data.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                string? S(JsonElement o, string k) => o.TryGetProperty(k, out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;
                var id = S(e, "id");
                if (string.IsNullOrWhiteSpace(id)) continue;
                var members = new List<HrmMeetingMemberRecord>();
                if (e.TryGetProperty("company_members", out var cm) && cm.ValueKind == JsonValueKind.Array)
                    foreach (var mm in cm.EnumerateArray())
                        if (mm.ValueKind == JsonValueKind.Object && S(mm, "employee_id") is { Length: > 0 } eid)
                            members.Add(new HrmMeetingMemberRecord(eid.Trim(), S(mm, "name"), S(mm, "role"), S(mm, "attendance_status")));
                list.Add(new HrmMeetingRecord(id.Trim(), S(e, "code"), S(e, "name"), S(e, "meeting_type_name"), int.TryParse(S(e, "status"), out var sc) ? sc : null, S(e, "status_name"),
                    S(e, "location"), S(e, "meeting_room_name"), Date(S(e, "start_date")), S(e, "start_time"), Date(S(e, "end_date")), S(e, "end_time"),
                    int.TryParse(S(e, "duration_minutes"), out var dm) ? dm : null, S(e, "customer_name"), S(e, "creator"), members.DistinctBy(x => x.EmployeeHrmId).ToList()));
            }
            return (list, Math.Max(1, last));
        }
        catch (JsonException) { throw new HrmFetchException(HrmFetchError.BadResponse, "HRM response was not the expected JSON."); }
    }

    /// <summary>Observed (HAR 2026-12-24): { data: [ { type: "space", workspace: { id, name }, ... } ], next_cursor }. Only space rows are used; a non-null next_cursor is reported, not followed (its parameter name was never observed).</summary>
    public static (IReadOnlyList<HrmWorkspaceRef> Items, bool Paged) ParseWorkspaces(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            if (d.RootElement.ValueKind != JsonValueKind.Object || !d.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) throw new JsonException("data array missing");
            var list = new Dictionary<string, HrmWorkspaceRef>();
            foreach (var e in data.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("type", out var t) || t.GetString() != "space") continue;
                if (!e.TryGetProperty("workspace", out var w) || w.ValueKind != JsonValueKind.Object || !w.TryGetProperty("id", out var idEl)) continue;
                var id = idEl.ValueKind == JsonValueKind.Number ? idEl.GetRawText() : idEl.GetString();
                if (string.IsNullOrWhiteSpace(id)) continue;
                list.TryAdd(id.Trim(), new HrmWorkspaceRef(id.Trim(), w.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null));
            }
            var paged = d.RootElement.TryGetProperty("next_cursor", out var c) && c.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
            return (list.Values.ToList(), paged);
        }
        catch (JsonException) { throw new HrmFetchException(HrmFetchError.BadResponse, "HRM response was not the expected JSON."); }
    }

    public static bool ParseHasTasksTab(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            return d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("enabled_tabs", out var tabs) && tabs.ValueKind == JsonValueKind.Array && tabs.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String && t.GetString() == "tasks");
        }
        catch (JsonException) { throw new HrmFetchException(HrmFetchError.BadResponse, "HRM response was not the expected JSON."); }
    }

    /// <summary>Observed (HAR 2026-12-24): { data: { items: [ { id, code, title, status, status_text, assignee: { id, name }, creator: { name }, start_date, due_date (yyyy-MM-dd), due_time, deadline_state_text } ], meta: { last_page, total } } }.</summary>
    public static (IReadOnlyList<HrmTaskRecord> Items, int LastPage, int Total) ParseWorkspaceTasks(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("data", out var d) || d.ValueKind != JsonValueKind.Object
                || !d.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) throw new JsonException("items missing");
            int Meta(string k, int dflt) => d.TryGetProperty("meta", out var m) && m.ValueKind == JsonValueKind.Object && m.TryGetProperty(k, out var v) && v.TryGetInt32(out var n) ? n : dflt;
            var list = new List<HrmTaskRecord>();
            foreach (var e in items.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                string? S(JsonElement x, string k) => x.ValueKind == JsonValueKind.Object && x.TryGetProperty(k, out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;
                var id = S(e, "id"); if (string.IsNullOrWhiteSpace(id)) continue;
                var a = e.TryGetProperty("assignee", out var ae) ? ae : default; var c = e.TryGetProperty("creator", out var ce) ? ce : default;
                int? status = int.TryParse(S(e, "status"), out var sc) ? sc : null;
                list.Add(new HrmTaskRecord(id.Trim(), S(e, "code"), S(e, "title"), null, status, S(e, "status_text"), S(a, "id"), S(a, "name"), S(c, "name"),
                    IsoDate(S(e, "start_date")), IsoDate(S(e, "due_date")), S(e, "due_time"), null, null, null, null, null, S(e, "deadline_state_text")));
            }
            return (list, Math.Max(1, Meta("last_page", 1)), Meta("total", list.Count));
        }
        catch (JsonException) { throw new HrmFetchException(HrmFetchError.BadResponse, "HRM response was not the expected JSON."); }
    }

    /// <summary>Group task lists write dates as yyyy-MM-dd (OBSERVED); anything else is left empty.</summary>
    public static DateOnly? IsoDate(string? s) =>
        DateOnly.TryParseExact(s?.Trim(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null;

    /// <summary>HRM writes dates as dd/MM/yyyy (OBSERVED). Anything else is left empty rather than guessed.</summary>
    public static DateOnly? Date(string? s) =>
        DateOnly.TryParseExact(s?.Trim(), "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
}
