using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Hrm;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.Hrm;

public enum HrmFetchError { NotConfigured, TokenRejected, Unavailable, BadResponse }

public sealed class HrmFetchException(HrmFetchError error, string message) : Exception(message)
{
    public HrmFetchError Error { get; } = error;
}

/// <summary>
/// Reads the HRM employee list. GET only, one request per call, no retry: a rejected token (401/403) stops immediately
/// so a stale token can never cause repeated failed attempts against HRM.
/// </summary>
public sealed class HrmEmployeeClient(IHttpClientFactory http, IOptions<HrmIntegrationOptions> options)
{
    public const string ClientName = "hrm";
    private const string Path = "/api/v1/assign/tasks/employees?kem_ctv=1";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.BaseUrl) && !string.IsNullOrWhiteSpace(options.Value.Token);

    public async Task<IReadOnlyList<PersonRef>> GetEmployeesAsync(CancellationToken ct)
    {
        var o = options.Value;
        if (!IsConfigured) throw new HrmFetchException(HrmFetchError.NotConfigured, "HRM base URL or token is not set.");
        using var req = new HttpRequestMessage(HttpMethod.Get, o.BaseUrl.TrimEnd('/') + Path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.Token.Trim());
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        HttpResponseMessage res;
        try { res = await http.CreateClient(ClientName).SendAsync(req, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        { throw new HrmFetchException(HrmFetchError.Unavailable, "HRM is unreachable."); }
        using (res)
        {
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new HrmFetchException(HrmFetchError.TokenRejected, "HRM rejected the token (expired or invalid).");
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
