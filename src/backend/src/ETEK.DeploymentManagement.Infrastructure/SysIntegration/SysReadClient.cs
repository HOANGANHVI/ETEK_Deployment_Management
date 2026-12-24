using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.SysIntegration;

/// <summary>
/// Read-only SYS adapter. Every call is a POST to one of four allow-listed search/read endpoints.
/// Retries are bounded; a 401 triggers exactly one token refresh. Logs/exceptions never contain
/// tokens, credentials, request bodies or response bodies.
/// </summary>
public sealed class SysReadClient(
    HttpClient http, SysTokenProvider tokens, IOptions<SysIntegrationOptions> options, IClock clock,
    ILogger<SysReadClient> logger) : ISysReadClient
{
    public const string ProjectPath = "/api/Project/SearchProject";
    public const string SolutionPath = "/api/Solution/SearchSolution";
    public const string ProjectPlanPath = "/api/ScheduleDA/GetListPlanByProjectId";
    public const string CustomerRequirementPath = "/api/customer-requirement/search";
    public const string EmployeeGroupPath = "/api/ComboboxCommon/EmployeeGroup";   // read (combobox list of groups, response is a bare array)
    public const string GroupMembersPathPrefix = "/api/PersonnelGroup/GetEmployeesByGroup/";   // read; suffix must be a GUID
    public const string ProjectEmployeePath = "/api/ProjectEmployee/GetProjectEmployeeByProjectId";   // read; SYS answers POST (GET = 405) with ?projectId={guid}
    public const string FunnelPath = "/api/reportsalegroup/GetChiTiet";   // read (dashboard report). Same family as GetPipelineData/GetFunnelTotalQuotationValue; no write verbs exist here.
    public const string PaymentPath = "/api/Payment/SearchPaymentModel";   // read (collection milestones of one project); SYS answers POST with ?projectId={guid}
    public const string EmployeeCoefficientPath = "/api/Employees/CoefficientEmployee";   // read. NEVER Employees/UpdateCoefficientEmployee (write).

    /// <summary>Static read-only allow-list. Anything else is refused before any network I/O.</summary>
    public static readonly IReadOnlySet<string> AllowedPaths =
        new HashSet<string>(StringComparer.Ordinal) { ProjectPath, SolutionPath, ProjectPlanPath, CustomerRequirementPath, EmployeeCoefficientPath, EmployeeGroupPath, FunnelPath };

    public async Task<SysPage> SearchProjectsAsync(int pageNumber, CancellationToken ct)
    {
        var o = options.Value;
        var r = await PostAsync(ProjectPath, SysRequestBodies.Project(o, pageNumber), ct);
        return new(r.Items, pageNumber, o.ProjectPageSize, r.Total);
    }

    public async Task<SysPage> SearchSolutionsAsync(int pageNumber, CancellationToken ct)
    {
        var o = options.Value;
        var r = await PostAsync(SolutionPath, SysRequestBodies.Solution(o, pageNumber), ct);
        return new(r.Items, pageNumber, o.SolutionPageSize, r.Total);
    }

    public async Task<SysPage> SearchCustomerRequirementsAsync(int pageNumber, CancellationToken ct)
    {
        var o = options.Value;
        var r = await PostAsync(CustomerRequirementPath, SysRequestBodies.CustomerRequirement(o, pageNumber), ct);
        return new(r.Items, pageNumber, o.CustomerRequirementPageSize, r.Total);
    }

    public async Task<SysPage> SearchFunnelYckhAsync(int pageNumber, CancellationToken ct)
    {
        var o = options.Value;
        var year = Domain.Tasks.DueStateCalculator.TodayVn(clock.UtcNow).Year;
        var r = await PostAsync(FunnelPath, SysRequestBodies.FunnelYckh(o, year, pageNumber), ct);
        return new(r.Items, pageNumber, o.FunnelPageSize, r.Total);
    }

    public async Task<IReadOnlyList<JsonElement>> SearchEmployeesAsync(int year, CancellationToken ct) =>
        (await PostAsync(EmployeeCoefficientPath, SysRequestBodies.EmployeeCoefficient(options.Value, year), ct)).Items;

    public async Task<IReadOnlyList<JsonElement>> SearchEmployeeGroupsAsync(CancellationToken ct) =>
        (await PostAsync(EmployeeGroupPath, new JsonObject(), ct)).Items;

    public async Task<JsonElement> GetEmployeeGroupMembersAsync(string groupId, CancellationToken ct)
    {
        if (!Guid.TryParse(groupId, out var id)) throw new ArgumentException("A SYS group id (GUID) is required.", nameof(groupId));
        return (await PostAsync(GroupMembersPathPrefix + id.ToString("D"), new JsonObject(), ct)).Items[0];
    }

    public async Task<IReadOnlyList<JsonElement>> GetProjectEmployeesAsync(string projectId, CancellationToken ct)
    {
        if (!Guid.TryParse(projectId, out var id)) throw new ArgumentException("A SYS project id (GUID) is required.", nameof(projectId));
        return (await PostAsync(ProjectEmployeePath + "?projectId=" + id.ToString("D"), new JsonObject(), ct)).Items;
    }

    public async Task<JsonElement?> GetProjectPaymentsAsync(string projectId, CancellationToken ct)
    {
        if (!Guid.TryParse(projectId, out var id)) throw new ArgumentException("A SYS project id (GUID) is required.", nameof(projectId));
        return (await PostAsync(PaymentPath + "?projectId=" + id.ToString("D"), new JsonObject(), ct)).Items[0];
    }

    public async Task<IReadOnlyList<JsonElement>> GetPlanItemsByProjectAsync(string sysProjectId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(sysProjectId)) throw new ArgumentException("SYS project id is required.", nameof(sysProjectId));
        return (await PostAsync(ProjectPlanPath, SysRequestBodies.ProjectPlan(sysProjectId, clock.UtcNow), ct)).Items;
    }

    private sealed record Envelope(IReadOnlyList<JsonElement> Items, int? Total);

    private async Task<Envelope> PostAsync(string path, JsonObject body, CancellationToken ct)
    {
        var isGroupMembers = path.StartsWith(GroupMembersPathPrefix, StringComparison.Ordinal) && Guid.TryParse(path.AsSpan(GroupMembersPathPrefix.Length), out _);
        var isProjectEmployee = path.StartsWith(ProjectEmployeePath + "?projectId=", StringComparison.Ordinal) && Guid.TryParse(path.AsSpan(ProjectEmployeePath.Length + "?projectId=".Length), out _);
        var isPayment = path.StartsWith(PaymentPath + "?projectId=", StringComparison.Ordinal) && Guid.TryParse(path.AsSpan(PaymentPath.Length + "?projectId=".Length), out _);
        if (!AllowedPaths.Contains(path) && !isGroupMembers && !isProjectEmployee && !isPayment) throw new InvalidOperationException("Endpoint is not on the SYS read-only allow-list.");
        var o = options.Value;
        if (!o.Enabled) throw new SysIntegrationException(SysIntegrationException.Disabled, "SYS integration is disabled (SysIntegration__Enabled=false).");
        var json = body.ToJsonString();
        var retries = 0;
        var refreshed = false;

        while (true)
        {
            var token = await tokens.GetTokenAsync(ct);
            using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            HttpResponseMessage? resp = null;
            try { resp = await http.SendAsync(req, ct); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) { /* transient, handled below */ }

            using (resp)
            {
                if (resp is { StatusCode: HttpStatusCode.Unauthorized })
                {
                    if (refreshed) throw new SysIntegrationException(SysIntegrationException.AuthFailed, $"SYS rejected the token for {path} (HTTP 401) after refresh.");
                    refreshed = true;
                    tokens.Invalidate(token);
                    continue;
                }
                if (resp is null || IsTransient(resp.StatusCode))
                {
                    if (retries >= o.MaxRetries)
                        throw new SysIntegrationException(SysIntegrationException.Transient,
                            $"SYS {path} failed after {retries + 1} attempts ({(resp is null ? "network/timeout" : "HTTP " + (int)resp.StatusCode)}).");
                    retries++;
                    var delay = TimeSpan.FromMilliseconds(o.RetryBaseDelayMs * Math.Pow(2, retries - 1) * (0.5 + Random.Shared.NextDouble()));
                    logger.LogWarning("SYS {Path} transient failure, retry {Retry}/{Max} in {Delay} ms", path, retries, o.MaxRetries, (int)delay.TotalMilliseconds);
                    await Task.Delay(delay, ct);
                    continue;
                }
                if (!resp.IsSuccessStatusCode)
                    throw new SysIntegrationException(SysIntegrationException.HttpError, $"SYS {path} returned HTTP {(int)resp.StatusCode}.");

                try
                {
                    using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                    if (isGroupMembers)
                    {
                        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Employees", out var emps) || emps.ValueKind != JsonValueKind.Array)
                            throw new SysIntegrationException(SysIntegrationException.Contract, $"SYS group members response has no Employees array (response contract unconfirmed).");
                        return new Envelope([doc.RootElement.Clone()], null);
                    }
                    if (isPayment)
                    {
                        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("PaymentModels", out var pm) || pm.ValueKind != JsonValueKind.Array)
                            throw new SysIntegrationException(SysIntegrationException.Contract, "SYS payment response has no PaymentModels array (response contract unconfirmed).");
                        return new Envelope([doc.RootElement.Clone()], null);
                    }
                    if (isProjectEmployee)
                    {
                        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new SysIntegrationException(SysIntegrationException.Contract, "SYS project employee response is not an array (response contract unconfirmed).");
                        return new Envelope(doc.RootElement.EnumerateArray().Select(e => e.Clone()).ToList(), null);
                    }
                    return new Envelope(ExtractList(doc.RootElement, path), path is EmployeeCoefficientPath or EmployeeGroupPath ? null : ExtractTotal(doc.RootElement));
                }
                catch (JsonException) { throw new SysIntegrationException(SysIntegrationException.Contract, $"SYS {path} returned invalid JSON."); }
            }
        }
    }

    private static bool IsTransient(HttpStatusCode s) =>
        s is HttpStatusCode.TooManyRequests or HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    internal static int? ExtractTotal(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
            foreach (var p in root.EnumerateObject())
                if (string.Equals(p.Name, "TotalItem", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var n) && n >= 0) return n;
        return null;
    }

    /// <summary>Finds ListResult / listResult (casing differs per endpoint in the workflow). Missing => visible contract error.</summary>
    internal static IReadOnlyList<JsonElement> ExtractList(JsonElement root, string path)
    {
        if (path == EmployeeGroupPath && root.ValueKind == JsonValueKind.Array) return root.EnumerateArray().Select(e => e.Clone()).ToList();
        if (root.ValueKind == JsonValueKind.Object)
            foreach (var p in root.EnumerateObject())
                if (string.Equals(p.Name, path == EmployeeCoefficientPath ? "ListData" : path == FunnelPath ? "ListYCKH" : "ListResult", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Array)
                    return p.Value.EnumerateArray().Select(e => e.Clone()).ToList();
        throw new SysIntegrationException(SysIntegrationException.Contract, $"SYS {path} response has no list array (response contract unconfirmed).");
    }
}
