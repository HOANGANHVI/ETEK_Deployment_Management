using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.SysIntegration;

/// <summary>
/// POST {BaseUrl}/token (form-urlencoded, password grant, client_id QLTK_Web) as captured in the n8n workflow.
/// The token response shape was never exported; this assumes standard OAuth2 names (access_token, expires_in)
/// and fails visibly if access_token is absent. PROVISIONAL until a sanitized live response is inspected.
/// Never logs or surfaces the token, password, client secret or response body.
/// </summary>
public sealed class SysTokenProvider(HttpClient http, IOptions<SysIntegrationOptions> options, IClock clock, ISysCredentialSource? source = null)
{
    private static readonly TimeSpan FallbackLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SafetyMargin = TimeSpan.FromSeconds(60);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expiresAt;
    // Set after SYS rejects a sign-in. SYS locks the account after 5 failed attempts, so this process never retries
    // the same credentials: configuration is read once at start-up, a restart is the way to try again.
    private string? _rejected;
    private string? _version;
    private readonly ISysCredentialSource _source = source ?? new OptionsCredentialSource(options);

    public async Task<string> GetTokenAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var cred = await _source.GetAsync(ct);
            if (cred.Version != _version) { _token = null; _rejected = null; _version = cred.Version; }   // saved again
            if (_token is not null && clock.UtcNow < _expiresAt - SafetyMargin) return _token;
            _rejected ??= cred.Rejected;
            if (_rejected is not null)
                throw new SysIntegrationException(SysIntegrationException.AuthFailed,
                    _rejected + " Sign-in is paused to avoid locking the account; fix the cause and restart the backend.");
            var o = options.Value;
            var missing = o.MissingSettings(cred.Username, cred.Password);
            if (missing.Count > 0)
                throw new SysIntegrationException(SysIntegrationException.NotConfigured, "SYS integration is not configured: " + string.Join(", ", missing));

            using var req = new HttpRequestMessage(HttpMethod.Post, "/token")
            {
                Content = new FormUrlEncodedContent(Form(o, cred))
            };
            HttpResponseMessage resp;
            try { resp = await http.SendAsync(req, ct); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            { throw new SysIntegrationException(SysIntegrationException.Transient, "SYS token endpoint unreachable or timed out."); }

            using (resp)
            {
                if (!resp.IsSuccessStatusCode)
                {
                    var reason = await OAuthErrorCode(resp, ct);
                    var message = $"SYS token request failed with HTTP {(int)resp.StatusCode}" + (reason is null ? "." : $" ({reason}){Hint(reason)}.");
                    // 4xx = SYS refused the sign-in. 408/429/5xx say nothing about the credentials and may be tried later.
                    if ((int)resp.StatusCode is >= 400 and < 500 and not (408 or 429)) { _rejected = message; await _source.RejectedAsync(cred.Version, message, CancellationToken.None); }
                    throw new SysIntegrationException(SysIntegrationException.AuthFailed, message);
                }
                try
                {
                    using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                    string? token = null;
                    var lifetime = FallbackLifetime;
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                        foreach (var p in doc.RootElement.EnumerateObject())
                        {
                            if (p.NameEquals("access_token") && p.Value.ValueKind == JsonValueKind.String) token = p.Value.GetString();
                            else if (p.NameEquals("expires_in") && p.Value.TryGetInt32(out var s) && s > 0) lifetime = TimeSpan.FromSeconds(s);
                        }
                    if (string.IsNullOrEmpty(token))
                        throw new SysIntegrationException(SysIntegrationException.Contract, "SYS token response did not contain access_token.");
                    _token = token;
                    _expiresAt = clock.UtcNow + lifetime;
                    return token;
                }
                catch (JsonException)
                { throw new SysIntegrationException(SysIntegrationException.Contract, "SYS token response was not valid JSON."); }
            }
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// The OAuth2 "error" code of a rejected token request (live example: password_expired). Only a short [a-z_] code is
    /// returned; error_description and the rest of the body are never read into messages or logs.
    /// </summary>
    internal static async Task<string?> OAuthErrorCode(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String
                && e.GetString() is { Length: > 0 and <= 40 } code && code.All(c => c is >= 'a' and <= 'z' or '_'))
                return code;
        }
        catch (JsonException) { }
        return null;
    }

    private static string Hint(string code) => code switch
    {
        "password_expired" => ": the SYS password has expired; change it in SYS, then update SysIntegration__Password in .env and restart",
        "invalid_grant" => ": SYS rejected the username/password; check SysIntegration__Username / SysIntegration__Password in .env",
        _ => "",
    };

    // client_secret is sent only when configured (the SYS web client may not use one).
    private static Dictionary<string, string> Form(SysIntegrationOptions o, SysCredentials c)
    {
        var f = new Dictionary<string, string>
        {
            ["grant_type"] = "password", ["username"] = c.Username, ["password"] = c.Password, ["client_id"] = o.ClientId,
        };
        if (!string.IsNullOrEmpty(o.ClientSecret)) f["client_secret"] = o.ClientSecret;
        return f;
    }

    /// <summary>Drops the cached token only if it is still the one that was rejected.</summary>
    public void Invalidate(string rejectedToken)
    {
        _gate.Wait();
        try { if (_token == rejectedToken) _token = null; } finally { _gate.Release(); }
    }
}
