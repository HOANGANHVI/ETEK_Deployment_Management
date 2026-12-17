using System.Security.Cryptography;
using System.Text;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.SysIntegration;

/// <summary>The SYS sign-in in effect. Version changes whenever it is saved again; Rejected is set once SYS has refused it.</summary>
public sealed record SysCredentials(string Username, string Password, string Version, bool Stored, string? Rejected = null)
{
    public override string ToString() => $"SysCredentials(stored={Stored})";   // never prints the values
}

public interface ISysCredentialSource
{
    Task<SysCredentials> GetAsync(CancellationToken ct);
    Task RejectedAsync(string version, string message, CancellationToken ct);
}

/// <summary>Credentials from configuration (.env / environment variables).</summary>
public sealed class OptionsCredentialSource(IOptions<SysIntegrationOptions> options) : ISysCredentialSource
{
    public Task<SysCredentials> GetAsync(CancellationToken ct) =>
        Task.FromResult(new SysCredentials(options.Value.Username, options.Value.Password, "env", false));
    public Task RejectedAsync(string version, string message, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>AES-GCM with a key kept outside the database (see DbCredentialSource.Key), so a database copy alone never reveals the password.</summary>
public static class SecretBox
{
    private const int Salt = 16, Nonce = 12, Tag = 16;

    public static string Seal(string plain, string key)
    {
        var data = Encoding.UTF8.GetBytes(plain);
        var buf = new byte[Salt + Nonce + Tag + data.Length];
        RandomNumberGenerator.Fill(buf.AsSpan(0, Salt + Nonce));
        using var aes = new AesGcm(Derive(key, buf.AsSpan(0, Salt)), Tag);
        aes.Encrypt(buf.AsSpan(Salt, Nonce), data, buf.AsSpan(Salt + Nonce + Tag), buf.AsSpan(Salt + Nonce, Tag));
        return Convert.ToBase64String(buf);
    }

    /// <summary>Null when the key is wrong or the value is damaged.</summary>
    public static string? Open(string sealedText, string key)
    {
        try
        {
            var buf = Convert.FromBase64String(sealedText);
            var plain = new byte[buf.Length - Salt - Nonce - Tag];
            using var aes = new AesGcm(Derive(key, buf.AsSpan(0, Salt)), Tag);
            aes.Decrypt(buf.AsSpan(Salt, Nonce), buf.AsSpan(Salt + Nonce + Tag), buf.AsSpan(Salt + Nonce, Tag), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException or OverflowException) { return null; }
    }

    private static byte[] Derive(string key, ReadOnlySpan<byte> salt) => Rfc2898DeriveBytes.Pbkdf2(key, salt, 100_000, HashAlgorithmName.SHA256, 32);
}

/// <summary>Credentials saved from the app (table sys_credential) win over configuration. Shared by API and Worker.</summary>
public sealed class DbCredentialSource(IServiceScopeFactory scopes, IOptions<SysIntegrationOptions> options, IConfiguration config) : ISysCredentialSource
{
    private readonly OptionsCredentialSource _fallback = new(options);

    /// <summary>Key material API and Worker already share: Credentials:Key if set, otherwise the database connection string.</summary>
    public static string? Key(IConfiguration c) =>
        c["Credentials:Key"] is { Length: > 0 } k ? k : c.GetConnectionString("Default") is { Length: > 0 } cs ? cs : null;

    public async Task<SysCredentials> GetAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetService<AppDbContext>();
        if (db is null) return await _fallback.GetAsync(ct);
        SysCredential? row;
        try { row = await db.SysCredentials.AsNoTracking().FirstOrDefaultAsync(ct); }
        catch (Exception e) when (e is not OperationCanceledException)
        {   // never fall back silently: signing in with another password could lock the account
            throw new SysIntegrationException(SysIntegrationException.Transient, $"The stored SYS account could not be read ({e.GetType().Name}); is the database migrated?");
        }
        if (row is null) return await _fallback.GetAsync(ct);
        var key = Key(config);
        var password = string.IsNullOrEmpty(key) ? null : SecretBox.Open(row.PasswordCipher, key);
        return new SysCredentials(row.Username, password ?? "", row.Version.ToString("N"), true,
            password is null ? "The saved SYS password cannot be decrypted (the database connection settings changed); save it again." : row.RejectedMessage);
    }

    public async Task RejectedAsync(string version, string message, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetService<AppDbContext>();
        if (db is null || !Guid.TryParse(version, out var v)) return;
        var row = await db.SysCredentials.FirstOrDefaultAsync(x => x.Version == v, ct);
        if (row is null) return;
        row.RejectedMessage = message; row.FailedAttempts++;
        await db.SaveChangesAsync(ct);
    }
}
