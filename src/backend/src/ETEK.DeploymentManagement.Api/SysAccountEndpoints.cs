using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.EntityFrameworkCore;

namespace ETEK.DeploymentManagement.Api;

public sealed record SysAccountInput(string? Username, string? Password)
{
    public override string ToString() => "SysAccountInput";   // never prints the values
}

/// <summary>
/// The SYS sign-in used for read-only sync, and the on-demand page refresh (D-019).
/// Saving needs X-Admin-Key; the password is stored encrypted and is never returned or logged.
/// </summary>
public static class SysAccountEndpoints
{
    private const int MaxRejected = 3;   // SYS locks the account at 5
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(30);
    private static readonly SemaphoreSlim Saving = new(1, 1);

    public static void Map(RouteGroupBuilder api, RouteGroupBuilder reads)
    {
        reads.MapPost("/sys/refresh", async (PageRefreshService refresh, string page, string? id) =>
            PageRefreshService.Pages.ContainsKey(page)
                // not tied to the request: leaving the page must not cancel a sync half way
                ? Results.Ok(await refresh.RefreshAsync(page, id, CancellationToken.None))
                : Results.BadRequest(new { error = "UnknownPage" }));

        reads.MapGet("/sys-account", async (ISysCredentialSource source, AppDbContext db, IConfiguration c, CancellationToken ct) =>
        {
            var account = await source.GetAsync(ct);
            var row = await db.SysCredentials.AsNoTracking().FirstOrDefaultAsync(ct);
            return Results.Ok(new
            {
                username = account.Username, source = account.Stored ? "app" : "env", hasPassword = account.Password.Length > 0,
                updatedAt = row?.UpdatedAt, rejected = account.Rejected, canSave = !string.IsNullOrEmpty(c["Admin:ApiKey"]),
            });
        });

        api.MapPut("/sys-account", async (HttpContext ctx, SysAccountInput input, IConfiguration c, AppDbContext db, SysTokenProvider tokens, IClock clock, IAuditLog audit, CancellationToken ct) =>
        {
            if (SysEndpoints.Admin(ctx, c, out var code) is { } denied)
            {
                await audit.RecordAsync("unauthenticated", "sysaccount.denied", "sys", code, null, ct);
                return denied;
            }
            var user = input.Username?.Trim();
            if (string.IsNullOrEmpty(user) || user.Length > 256 || string.IsNullOrEmpty(input.Password) || input.Password.Length > 256)
                return Results.Problem(statusCode: 400, title: "Username and password are required");

            await Saving.WaitAsync(ct);
            try
            {
                var now = clock.UtcNow.UtcDateTime;
                var row = await db.SysCredentials.FirstOrDefaultAsync(ct);
                if (row is not null && row.FailedAttempts >= MaxRejected && now - row.UpdatedAt < Pause)
                    return Results.Problem(statusCode: 429, title: "Paused", detail: $"SYS rejected {row.FailedAttempts} sign-ins. Wait 30 minutes so the account is not locked.");
                if (row is null) db.SysCredentials.Add(row = new SysCredential { Username = user, PasswordCipher = "" });
                else if (row.FailedAttempts >= MaxRejected) row.FailedAttempts = 0;
                row.Username = user; row.PasswordCipher = SecretBox.Seal(input.Password, c["Admin:ApiKey"]!);
                row.Version = Guid.NewGuid(); row.UpdatedAt = now; row.RejectedMessage = null;
                await db.SaveChangesAsync(ct);

                // one sign-in to confirm the new account works
                string? error = null;
                try { await tokens.GetTokenAsync(ct); }
                catch (SysIntegrationException e) { error = e.Message; }
                db.ChangeTracker.Clear();
                if (error is null) await db.SysCredentials.ExecuteUpdateAsync(s => s.SetProperty(x => x.FailedAttempts, 0), ct);
                await audit.RecordAsync("admin-key", "sysaccount.save", "sys", error is null ? "ok" : "signin-failed", null, ct);
                return Results.Ok(new { ok = error is null, error });
            }
            finally { Saving.Release(); }
        });
    }
}
