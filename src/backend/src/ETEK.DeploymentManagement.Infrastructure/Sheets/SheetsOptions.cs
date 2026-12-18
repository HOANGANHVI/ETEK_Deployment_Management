namespace ETEK.DeploymentManagement.Infrastructure.Sheets;

/// <summary>
/// Published Google Sheet CSV links that hold what SYS does not (project revenue and stage, late causes, issues, applications).
/// A published link works like a password for that sheet, so these come only from environment/secret store, never from code or docs.
/// </summary>
public sealed class SheetsOptions
{
    public const string SectionName = "Sheets";
    public string? ProjectsUrl { get; set; }
    public string? LateUrl { get; set; }
    public string? IssuesUrl { get; set; }
    public string? AppsUrl { get; set; }
    public int CacheMinutes { get; set; } = 10;
    public int TimeoutSeconds { get; set; } = 20;

    public string? UrlFor(SheetKind kind) => kind switch
    {
        SheetKind.Projects => ProjectsUrl, SheetKind.Late => LateUrl, SheetKind.Issues => IssuesUrl, _ => AppsUrl,
    };
}

public enum SheetKind { Projects, Late, Issues, Apps }

/// <summary>Rows of one sheet. <see cref="Configured"/> is false when no link is set (not an error); <see cref="Error"/> is a message without the link.</summary>
public sealed record SheetResult(bool Configured, IReadOnlyList<IReadOnlyList<string>> Rows, string? Error = null)
{
    public static SheetResult NotConfigured { get; } = new(false, []);
    public bool Available => Configured && Error is null;
}

public interface ISheetSource
{
    Task<SheetResult> ReadAsync(SheetKind kind, CancellationToken ct);
}
