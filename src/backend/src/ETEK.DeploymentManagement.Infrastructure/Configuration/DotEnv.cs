namespace ETEK.DeploymentManagement.Infrastructure.Configuration;

/// <summary>
/// Loads a local, git-ignored <c>.env</c> file (KEY=VALUE per line) into process environment variables so that
/// credentials such as SysIntegration__Password are declared once on the machine instead of in code or appsettings.
/// Rules: variables that are already set in the environment always win (the file never overrides them);
/// blank lines and lines starting with '#' are ignored; an optional "export " prefix and matching surrounding quotes are
/// stripped. Values are never logged or returned; only the number of variables applied and the file path are reported.
/// </summary>
public static class DotEnv
{
    public sealed record Result(string? Path, int Applied, int Skipped);

    /// <summary>Finds <c>.env</c> in <paramref name="startDirectory"/> or its parents (the repository root) and applies it.</summary>
    public static Result LoadFromNearest(string? startDirectory = null)
    {
        var path = Find(startDirectory);
        return path is null ? new Result(null, 0, 0) : Apply(path);
    }

    /// <summary>
    /// Configuration entries from the nearest <c>.env</c> ("A__B" becomes "A:B"), for a configuration source added after the
    /// defaults. Keys already present as environment variables are left out so the real environment always wins.
    /// Returns nothing in the Testing environment, so automated tests never pick up a developer's real credentials.
    /// </summary>
    public static (string? Path, Dictionary<string, string?> Values) ForConfiguration(string environmentName, string? startDirectory = null)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (string.Equals(environmentName, "Testing", StringComparison.OrdinalIgnoreCase)) return (null, values);
        var path = Find(startDirectory);
        if (path is null) return (null, values);
        foreach (var (key, value) in Parse(File.ReadAllLines(path)))
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key))) continue;
            values[key.Replace("__", ":", StringComparison.Ordinal)] = value;
        }
        return (path, values);
    }

    private static string? Find(string? startDirectory)
    {
        var explicitPath = Environment.GetEnvironmentVariable("ETEK_ENV_FILE");
        if (!string.IsNullOrWhiteSpace(explicitPath)) return File.Exists(explicitPath) ? explicitPath : null;
        for (var dir = new DirectoryInfo(startDirectory ?? Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            var candidate = System.IO.Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public static Result Apply(string path)
    {
        int applied = 0, skipped = 0;
        foreach (var (key, value) in Parse(File.ReadAllLines(path)))
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key))) { skipped++; continue; }
            Environment.SetEnvironmentVariable(key, value);
            applied++;
        }
        return new Result(path, applied, skipped);
    }

    public static IEnumerable<(string Key, string Value)> Parse(IEnumerable<string> lines)
    {
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("export ", StringComparison.Ordinal)) line = line[7..].TrimStart();
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' && value[^1] == '"' || value[0] == '\'' && value[^1] == '\'')) value = value[1..^1];
            if (key.Length == 0 || key.Any(char.IsWhiteSpace)) continue;
            yield return (key, value);
        }
    }
}
