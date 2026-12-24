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

public enum HrmFetchError { NotConfigured, TokenRejected, Unavailable, BadResponse }

public sealed class HrmFetchException(HrmFetchError error, string message) : Exception(message)
{
    public HrmFetchError Error { get; } = error;
}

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

    public async Task<IReadOnlyList<PersonRef>> GetEmployeesAsync(CancellationToken ct)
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

        using var req = new HttpRequestMessage(HttpMethod.Get, o.BaseUrl.TrimEnd('/') + Path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        HttpResponseMessage res;
        try { res = await http.CreateClient(ClientName).SendAsync(req, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        { throw new HrmFetchException(HrmFetchError.Unavailable, "HRM is unreachable."); }
        using (res)
        {
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                if (stored) { row!.RejectedAt = clock.UtcNow.UtcDateTime; await db.SaveChangesAsync(CancellationToken.None); }
                throw new HrmFetchException(HrmFetchError.TokenRejected, "HRM rejected the token (expired or invalid).");
            }
            if (!res.IsSuccessStatusCode) throw new HrmFetchException(HrmFetchError.Unavailable, $"HRM returned HTTP {(int)res.StatusCode}.");
            try { return Parse(await res.Content.ReadAsStringAsync(ct)); }
            catch (JsonException) { throw new HrmFetchException(HrmFetchError.BadResponse, "HRM response was not the expected JSON."); }
        }
    }

    /// <summary>Observed shape (HAR 2026-12-24): { data: [ { id, fullname|name, code, email, department_name } ] }.</summary>
    public static IReadOnlyList<PersonRef> Parse(string json)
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
}
