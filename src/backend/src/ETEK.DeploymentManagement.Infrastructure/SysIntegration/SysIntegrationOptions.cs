namespace ETEK.DeploymentManagement.Infrastructure.SysIntegration;

public sealed class SysIntegrationOptions
{
    public const string SectionName = "SysIntegration";

    public string BaseUrl { get; set; } = "";
    public bool Enabled { get; set; }
    public int RequestTimeoutSeconds { get; set; } = 30;

    // Auth. Secrets come ONLY from environment / secret manager, never from files in the repo.
    public string ClientId { get; set; } = "QLTK_Web";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string ClientSecret { get; set; } = "";

    // Scope filters captured in the n8n workflow; must be configured explicitly and validated per environment.
    public string DepartmentId { get; set; } = "";
    public string SbuId { get; set; } = "";

    // Page sizes default to the captured request bodies (100 / 300 / 500).
    public int ProjectPageSize { get; set; } = 100;
    public int SolutionPageSize { get; set; } = 300;
    public int CustomerRequirementPageSize { get; set; } = 500;
    /// <summary>reportsalegroup/GetChiTiet was only observed with PageSize 20 (HAR 2026-12-24).</summary>
    public int FunnelPageSize { get; set; } = 20;
    public int MaxPages { get; set; } = 200;
    /// <summary>Year sent to Employees/CoefficientEmployee. 0 = current year in Asia/Ho_Chi_Minh.</summary>
    public int EmployeeYear { get; set; }

    // Bounded retry (transient network, 429, 502/503/504).
    public int MaxRetries { get; set; } = 3;
    public int RetryBaseDelayMs { get; set; } = 500;

    /// <summary>Names of required settings that are empty. Never returns values.</summary>
    public IReadOnlyList<string> MissingSettings() => MissingSettings(Username, Password);

    /// <summary>Same check with the sign-in actually in effect (it may have been saved from the app).</summary>
    public IReadOnlyList<string> MissingSettings(string username, string password)
    {
        var m = new List<string>();
        void Need(string v, string n) { if (string.IsNullOrWhiteSpace(v)) m.Add($"{SectionName}__{n}"); }
        Need(BaseUrl, nameof(BaseUrl)); Need(ClientId, nameof(ClientId)); Need(username, nameof(Username));
        Need(password, nameof(Password));   // ClientSecret is optional: omitted from /token when empty
        Need(DepartmentId, nameof(DepartmentId)); Need(SbuId, nameof(SbuId));
        return m;
    }
}
