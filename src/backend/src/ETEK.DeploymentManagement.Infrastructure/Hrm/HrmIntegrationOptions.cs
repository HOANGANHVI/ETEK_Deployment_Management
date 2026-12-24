namespace ETEK.DeploymentManagement.Infrastructure.Hrm;

/// <summary>
/// HRM is a second, read-only source (D-026). The session token is pasted by a person into the environment
/// (HrmIntegration__Token) because HRM login uses a captcha; the app never logs in to HRM and never stores or logs the token.
/// </summary>
public sealed class HrmIntegrationOptions
{
    public const string SectionName = "HrmIntegration";
    public string BaseUrl { get; set; } = "";
    public string Token { get; set; } = "";
    public int RequestTimeoutSeconds { get; set; } = 30;
}
