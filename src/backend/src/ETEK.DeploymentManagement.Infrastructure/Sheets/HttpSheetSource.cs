using System.Collections.Concurrent;
using ETEK.DeploymentManagement.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.Sheets;

/// <summary>
/// Reads the published sheets (HTTP GET only). Cached for a few minutes, two bounded attempts, and an older copy is served
/// with a visible error when Google is unreachable. The link is never logged or put into an error message.
/// </summary>
public sealed class HttpSheetSource(IHttpClientFactory http, IOptions<SheetsOptions> options, IClock clock, ILogger<HttpSheetSource> log) : ISheetSource
{
    private sealed record Copy(DateTimeOffset At, IReadOnlyList<IReadOnlyList<string>> Rows);
    private readonly ConcurrentDictionary<SheetKind, Copy> _cache = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<SheetResult> ReadAsync(SheetKind kind, CancellationToken ct)
    {
        var o = options.Value;
        var url = o.UrlFor(kind);
        if (string.IsNullOrWhiteSpace(url)) return SheetResult.NotConfigured;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !uri.Host.EndsWith(".google.com", StringComparison.OrdinalIgnoreCase))
            return new SheetResult(true, [], $"Liên kết Google Sheet '{kind}' không hợp lệ (chỉ nhận https://…google.com).");

        var now = clock.UtcNow;
        if (_cache.TryGetValue(kind, out var fresh) && now - fresh.At < TimeSpan.FromMinutes(Math.Max(1, o.CacheMinutes))) return new SheetResult(true, fresh.Rows);

        await _gate.WaitAsync(ct);
        try
        {
            if (_cache.TryGetValue(kind, out fresh) && clock.UtcNow - fresh.At < TimeSpan.FromMinutes(Math.Max(1, o.CacheMinutes))) return new SheetResult(true, fresh.Rows);
            string? failure = null;
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    using var client = http.CreateClient("sheets");
                    client.Timeout = TimeSpan.FromSeconds(Math.Max(5, o.TimeoutSeconds));
                    using var response = await client.GetAsync(uri, ct);
                    if (response.IsSuccessStatusCode)
                    {
                        var rows = SheetCsv.Parse(await response.Content.ReadAsStringAsync(ct));
                        _cache[kind] = new Copy(clock.UtcNow, rows);
                        return new SheetResult(true, rows);
                    }
                    failure = $"HTTP {(int)response.StatusCode}";
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { failure = e.GetType().Name; }
                if (attempt == 1) await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            log.LogWarning("Google Sheet {Kind} could not be read: {Failure}", kind, failure);
            return _cache.TryGetValue(kind, out var old)
                ? new SheetResult(true, old.Rows, $"Google Sheet '{kind}' không tải được ({failure}); đang dùng bản lấy lúc {old.At.ToOffset(TimeSpan.FromHours(7)):dd/MM HH:mm}.")
                : new SheetResult(true, [], $"Google Sheet '{kind}' không tải được ({failure}).");
        }
        finally { _gate.Release(); }
    }
}
