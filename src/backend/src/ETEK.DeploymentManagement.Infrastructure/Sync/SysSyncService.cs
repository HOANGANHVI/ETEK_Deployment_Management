using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ETEK.DeploymentManagement.Infrastructure.Sync;

/// <summary>
/// Idempotent, read-only sync from SYS into the local mirror.
/// - Upsert by (dataset, SYS Id); same payload hash = no write; changed payload = update + revision row.
/// - Records absent from a response are NEVER deleted.
/// - A page failure aborts that dataset's run without writing anything (last good data is kept).
/// - Datasets are independent: one failing dataset never erases or blocks the others.
/// - Concurrent runs of the same dataset are refused (in-process lock; multi-instance locking is a known limitation).
/// </summary>
public sealed class SysSyncService(
    AppDbContext db, ISysReadClient sys, IClock clock, IOptions<SysIntegrationOptions> options,
    ILogger<SysSyncService> logger, IOptions<SyncScheduleOptions>? schedule = null, ISysCredentialSource? credentials = null) : ISysSyncService
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    public async Task<IReadOnlyList<SyncRunResult>> SyncAllAsync(string trigger, CancellationToken ct)
    {
        var results = new List<SyncRunResult>();
        // Order matters only for project_plan, which iterates the mirrored projects.
        foreach (var ds in new[] { SysDatasets.Project, SysDatasets.Solution, SysDatasets.CustomerRequirement, SysDatasets.FunnelYckh, SysDatasets.Employee, SysDatasets.EmployeeGroup, SysDatasets.ProjectEmployee, SysDatasets.ProjectPlan, SysDatasets.ProjectPayment })
        {
            ct.ThrowIfCancellationRequested();
            results.Add(await SyncDatasetAsync(ds, trigger, ct));
        }
        return results;
    }

    public async Task<SyncRunResult> SyncDatasetAsync(string dataset, string trigger, CancellationToken ct)
    {
        if (!SysDatasets.All.Contains(dataset)) throw new ArgumentException($"Unknown dataset '{dataset}'.", nameof(dataset));
        var gate = Locks.GetOrAdd(dataset, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0, CancellationToken.None))
            return new SyncRunResult(dataset, SyncStatuses.Skipped, trigger, clock.UtcNow.UtcDateTime, clock.UtcNow.UtcDateTime,
                0, 0, 0, 0, 0, 0, 0, "AlreadyRunning", "A sync for this dataset is already running.");
        try
        {
            // Cross-instance guard: another process (e.g. API + Worker) may already be syncing this dataset.
            var now = clock.UtcNow.UtcDateTime;
            var stale = now.AddMinutes(-(schedule?.Value.StaleRunMinutes ?? 30));
            foreach (var abandoned in await db.SyncRuns.Where(r => r.Dataset == dataset && r.Status == SyncStatuses.Running && r.StartedAt <= stale).ToListAsync(CancellationToken.None))
            { abandoned.Status = SyncStatuses.Failed; abandoned.ErrorCode = "Abandoned"; abandoned.ErrorMessage = "Run did not finish (process stopped?)."; abandoned.FinishedAt = now; }
            await db.SaveChangesAsync(CancellationToken.None);
            if (await db.SyncRuns.AnyAsync(r => r.Dataset == dataset && r.Status == SyncStatuses.Running, CancellationToken.None))
                return new SyncRunResult(dataset, SyncStatuses.Skipped, trigger, now, now, 0, 0, 0, 0, 0, 0, 0, "AlreadyRunning", "Another instance is already syncing this dataset.");
            return await RunAsync(dataset, trigger, ct);
        }
        finally { gate.Release(); }
    }

    private async Task<SyncRunResult> RunAsync(string dataset, string trigger, CancellationToken ct)
    {
        var run = new SyncRun { Dataset = dataset, Trigger = trigger, Status = SyncStatuses.Running, StartedAt = clock.UtcNow.UtcDateTime };
        db.SyncRuns.Add(run);
        await db.SaveChangesAsync(CancellationToken.None);
        try
        {
            var o = options.Value;
            if (!o.Enabled) throw new SysIntegrationException(SysIntegrationException.Disabled, "SYS integration is disabled (SysIntegration__Enabled=false).");
            var account = credentials is null ? null : await credentials.GetAsync(ct);
            var missing = account is null ? o.MissingSettings() : o.MissingSettings(account.Username, account.Password);
            if (account?.Rejected is { } why) throw new SysIntegrationException(SysIntegrationException.AuthFailed, why);
            if (missing.Count > 0) throw new SysIntegrationException(SysIntegrationException.NotConfigured, "SYS integration is not configured: " + string.Join(", ", missing));

            if (dataset == SysDatasets.ProjectPlan) { await SyncPlansAsync(run, ct); await RecordSnapshotsAsync(run, ct); }
            else if (dataset == SysDatasets.Employee) await SyncEmployeesAsync(run, ct);
            else if (dataset == SysDatasets.EmployeeGroup) await SyncEmployeeGroupsAsync(run, ct);
            else if (dataset == SysDatasets.ProjectEmployee) await SyncProjectEmployeesAsync(run, ct);
            else if (dataset == SysDatasets.ProjectPayment) await SyncProjectPaymentsAsync(run, ct);
            else await SyncPagedAsync(run, dataset, ct);
        }
        catch (SysIntegrationException e) { Fail(run, e.Code, e.Message); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { run.Status = SyncStatuses.Cancelled; }
        catch (Exception e)
        {
            // Type name only: exception text could contain URLs/values we have not vetted for secrets.
            logger.LogError("Sync {Dataset} failed unexpectedly: {Type}", dataset, e.GetType().Name);
            Fail(run, "Unexpected", $"Unexpected error ({e.GetType().Name}). See server log.");
        }
        finally
        {
            run.FinishedAt = clock.UtcNow.UtcDateTime;
            if (run.Status == SyncStatuses.Running) run.Status = SyncStatuses.Succeeded;
            await db.SaveChangesAsync(CancellationToken.None);
        }
        logger.LogInformation("Sync {Dataset} {Status}: pages={Pages} fetched={Fetched} inserted={Ins} updated={Upd} unchanged={Unch} code={Code}",
            dataset, run.Status, run.Pages, run.Fetched, run.Inserted, run.Updated, run.Unchanged, run.ErrorCode);
        return ToResult(run);
    }

    /// <summary>History for workload / late counts (D-016). A snapshot problem never hides the synced data, but it is visible as Partial.</summary>
    private async Task RecordSnapshotsAsync(SyncRun run, CancellationToken ct)
    {
        if (run.Status == SyncStatuses.Failed) return;
        try { await PlanSnapshotRecorder.RecordAsync(db, clock.UtcNow, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            logger.LogError("Plan snapshot failed: {Type}", e.GetType().Name);
            if (run.Status == SyncStatuses.Running) run.Status = SyncStatuses.Partial;
            run.ErrorCode ??= "SnapshotFailed";
            run.ErrorMessage ??= "Plan data synced but the history snapshot failed (" + e.GetType().Name + ").";
        }
    }

    private static void Fail(SyncRun run, string code, string message)
    {
        run.Status = SyncStatuses.Failed; run.ErrorCode = code;
        run.ErrorMessage = message.Length > 1000 ? message[..1000] : message;
    }

    // ---- paged datasets (project, solution, customer_requirement) ----
    private async Task SyncPagedAsync(SyncRun run, string dataset, CancellationToken ct)
    {
        var o = options.Value;
        var items = new List<(string Id, JsonElement El)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var complete = false;
        int? reportedTotal = null;

        for (var page = 1; page <= o.MaxPages; page++)
        {
            var p = dataset switch
            {
                SysDatasets.Project => await sys.SearchProjectsAsync(page, ct),
                SysDatasets.Solution => await sys.SearchSolutionsAsync(page, ct),
                SysDatasets.FunnelYckh => await sys.SearchFunnelYckhAsync(page, ct),
                _ => await sys.SearchCustomerRequirementsAsync(page, ct),
            };
            run.Pages++;
            run.Fetched += p.Items.Count;
            reportedTotal ??= p.TotalItems;
            if (p.Items.Count == 0) { complete = true; break; }

            var newOnPage = 0;
            foreach (var el in p.Items)
            {
                var id = SysJson.ExtractId(el);
                if (id is null) { run.SkippedNoId++; continue; }
                if (!seen.Add(id)) { run.Duplicates++; continue; }
                items.Add((id, el)); newOnPage++;
            }
            // SYS ignoring PageNumber would return the same page forever: stop when a page adds nothing new.
            if (newOnPage == 0) { complete = true; break; }
            if (p.Items.Count < p.PageSize) { complete = true; break; }
        }

        // Only reached when every requested page succeeded (exceptions above abort without writing).
        await UpsertAsync(run, dataset, items.Select(i => (i.Id, (string?)null, SysJson.Compact(i.El))).ToList(), ct);
        // SYS reports its own total (TotalItem): if we hold fewer distinct records than it claims, say so loudly.
        if (complete && reportedTotal is int total && items.Count + run.SkippedNoId < total)
        {
            run.Status = SyncStatuses.Partial; run.ErrorCode = "IncompleteVsTotal";
            run.ErrorMessage = $"SYS reported TotalItem={total} but only {items.Count} distinct records with an Id were read.";
        }
        else if (!complete)
        {
            run.Status = SyncStatuses.Partial; run.ErrorCode = "MaxPagesReached";
            run.ErrorMessage = $"Stopped after {o.MaxPages} pages while SYS still returned full pages; data is incomplete.";
        }
    }

    // ---- department employee list (id, name, code ONLY) ----
    // The SYS response also carries per-employee capability coefficients. Their meaning is not approved and they must never be
    // used as a performance score, so they are dropped here and never stored. The response has no total/paging fields: it is read
    // as a single list (completeness cannot be cross-checked against a total).
    private async Task SyncEmployeesAsync(SyncRun run, CancellationToken ct)
    {
        var year = options.Value.EmployeeYear > 0 ? options.Value.EmployeeYear : DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Year;
        var list = await sys.SearchEmployeesAsync(year, ct);
        run.Pages = 1; run.Fetched = list.Count;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<(string Id, string? Parent, string Payload)>();
        foreach (var el in list)
        {
            var id = SysJson.Str(el, "EmployeeId")?.Trim();
            if (string.IsNullOrEmpty(id)) { run.SkippedNoId++; continue; }
            if (!seen.Add(id)) { run.Duplicates++; continue; }
            var slim = new System.Text.Json.Nodes.JsonObject
            {
                ["EmployeeId"] = id, ["EmployeeName"] = SysJson.Str(el, "EmployeeName"), ["EmployeeCode"] = SysJson.Str(el, "EmployeeCode"),
            };
            items.Add((id, null, slim.ToJsonString()));
        }
        await UpsertAsync(run, SysDatasets.Employee, items, ct);
    }

    // ---- employee groups (combobox): Id / Code / Name only ----
    private async Task SyncEmployeeGroupsAsync(SyncRun run, CancellationToken ct)
    {
        var list = await sys.SearchEmployeeGroupsAsync(ct);
        run.Pages = 1; run.Fetched = list.Count;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<(string Id, string? Parent, string Payload)>();
        var failed = 0; string? firstCode = null;
        foreach (var el in list)
        {
            ct.ThrowIfCancellationRequested();
            var id = SysJson.Str(el, "Id")?.Trim();
            if (string.IsNullOrEmpty(id)) { run.SkippedNoId++; continue; }
            if (!seen.Add(id)) { run.Duplicates++; continue; }
            // members come from a second read per group; a group whose members cannot be read keeps its previous record (never half-written)
            JsonElement detail;
            try { detail = await sys.GetEmployeeGroupMembersAsync(id, ct); run.Pages++; }
            catch (SysIntegrationException e) when (e.Code is not (SysIntegrationException.NotConfigured or SysIntegrationException.AuthFailed or SysIntegrationException.Disabled))
            { failed++; firstCode ??= e.Code; continue; }
            var members = new System.Text.Json.Nodes.JsonArray();
            var memberIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in detail.GetProperty("Employees").EnumerateArray())
            {
                var mid = SysJson.Str(m, "EmployeeId")?.Trim();
                if (string.IsNullOrEmpty(mid) || !memberIds.Add(mid)) continue;
                members.Add(new System.Text.Json.Nodes.JsonObject { ["EmployeeId"] = mid, ["EmployeeName"] = SysJson.Str(m, "EmployeeName"), ["EmployeeCode"] = SysJson.Str(m, "EmployeeCode") });
            }
            var slim = new System.Text.Json.Nodes.JsonObject
            {
                ["Id"] = id, ["Code"] = SysJson.Str(el, "Code"), ["Name"] = SysJson.Str(el, "Name"), ["Capacity"] = SysJson.Str(detail, "Capacity"), ["Members"] = members,
            };
            items.Add((id, null, slim.ToJsonString()));
        }
        await UpsertAsync(run, SysDatasets.EmployeeGroup, items, ct);
        if (failed > 0 && items.Count == 0) Fail(run, firstCode ?? "HttpError", $"All {failed} group member requests failed.");
        else if (failed > 0)
        {
            run.Status = SyncStatuses.Partial; run.ErrorCode = "PartialFailures";
            run.ErrorMessage = $"{failed} of {failed + items.Count} group member requests failed (first error: {firstCode}).";
        }
    }

    // ---- people assigned to each project: one record per project (SysId = project id) ----
    // Stored slim: EmployeeId, name, code, role, department, dates, status. Phone, e-mail, picture and pay fields (Subsidy, Evaluate) are never stored.
    // A project whose read fails keeps its previous record (never half-written); the run is Partial and says so.
    private async Task SyncProjectEmployeesAsync(SyncRun run, CancellationToken ct)
    {
        var projectIds = await db.SysRecords.Where(r => r.Dataset == SysDatasets.Project).Select(r => r.SysId).OrderBy(x => x).ToListAsync(ct);
        if (projectIds.Count == 0) { Fail(run, "DependencyMissing", "No projects are mirrored yet; sync 'project' first."); return; }
        var failed = 0; string? firstCode = null;
        foreach (var pid in projectIds)
        {
            ct.ThrowIfCancellationRequested();
            if (!Guid.TryParse(pid, out _)) { run.SkippedNoId++; continue; }
            try { await ReadProjectEmployeesAsync(run, pid, ct); }
            catch (SysIntegrationException e) when (e.Code is not (SysIntegrationException.NotConfigured or SysIntegrationException.AuthFailed or SysIntegrationException.Disabled))
            { failed++; firstCode ??= e.Code; }
        }
        if (failed == projectIds.Count) Fail(run, firstCode ?? "HttpError", $"All {failed} project employee requests failed.");
        else if (failed > 0)
        {
            run.Status = SyncStatuses.Partial; run.ErrorCode = "PartialFailures";
            run.ErrorMessage = $"{failed} of {projectIds.Count} project employee requests failed (first error: {firstCode}).";
        }
    }

    // ---- collection milestones of each project: one slim record per project (SysId = project id) ----
    // Kept: milestone name, planned date/amount, collected amount (sum of the five actual amounts) and the last actual date. Nothing else is stored.
    // A project whose read fails keeps its previous record; the run is Partial and says so.
    private async Task SyncProjectPaymentsAsync(SyncRun run, CancellationToken ct)
    {
        var projectIds = await db.SysRecords.Where(r => r.Dataset == SysDatasets.Project).Select(r => r.SysId).OrderBy(x => x).ToListAsync(ct);
        if (projectIds.Count == 0) { Fail(run, "DependencyMissing", "No projects are mirrored yet; sync 'project' first."); return; }
        var failed = 0; string? firstCode = null;
        foreach (var pid in projectIds)
        {
            ct.ThrowIfCancellationRequested();
            if (!Guid.TryParse(pid, out _)) { run.SkippedNoId++; continue; }
            try
            {
                var root = await sys.GetProjectPaymentsAsync(pid, ct);
                if (root is not { } r) continue;
                run.Pages++;
                await UpsertAsync(run, SysDatasets.ProjectPayment, [(pid, pid, SlimPayments(pid, r, out var n))], ct);
                run.Fetched += n;
            }
            catch (SysIntegrationException e) when (e.Code is not (SysIntegrationException.NotConfigured or SysIntegrationException.AuthFailed or SysIntegrationException.Disabled))
            { failed++; firstCode ??= e.Code; }
        }
        if (failed == projectIds.Count) Fail(run, firstCode ?? "HttpError", $"All {failed} project payment requests failed.");
        else if (failed > 0)
        {
            run.Status = SyncStatuses.Partial; run.ErrorCode = "PartialFailures";
            run.ErrorMessage = $"{failed} of {projectIds.Count} project payment requests failed (first error: {firstCode}).";
        }
    }

    public static string SlimPayments(string projectId, JsonElement root, out int models)
    {
        static double Num(JsonElement e, string k) => SysJson.Prop(e, k) is { ValueKind: JsonValueKind.Number } v && v.TryGetDouble(out var d) ? d : 0;
        var list = new System.Text.Json.Nodes.JsonArray();
        if (SysJson.Prop(root, "PaymentModels") is { ValueKind: JsonValueKind.Array } arr)
            foreach (var m in arr.EnumerateArray())
            {
                if (m.ValueKind != JsonValueKind.Object) continue;
                double collected = 0; string? last = null;
                for (var i = 1; i <= 5; i++)
                {
                    collected += Num(m, "ActualAmount" + i);
                    var d = SysJson.Str(m, "ActualPaymentDate" + i);
                    if (d is not null && (last is null || string.CompareOrdinal(d, last) > 0)) last = d;
                }
                list.Add(new System.Text.Json.Nodes.JsonObject
                {
                    ["Name"] = SysJson.Str(m, "Name"), ["PlanPaymentDate"] = SysJson.Str(m, "PlanPaymentDate"), ["PlanAmount"] = Num(m, "PlanAmount"),
                    ["Collected"] = collected, ["LastPaymentDate"] = last,
                });
            }
        models = list.Count;
        return new System.Text.Json.Nodes.JsonObject
        {
            ["ProjectId"] = projectId, ["TotalPlanAmount"] = Num(root, "TotalPlanAmount"), ["ActualPlanAmount"] = Num(root, "ActualPlanAmount"), ["Models"] = list,
        }.ToJsonString();
    }

    // ---- project plans: one record per SYS project (payload = array of plan items) ----
    private async Task SyncPlansAsync(SyncRun run, CancellationToken ct)
    {
        var projectIds = await db.SysRecords.Where(r => r.Dataset == SysDatasets.Project).Select(r => r.SysId).OrderBy(x => x).ToListAsync(ct);
        if (projectIds.Count == 0)
        {
            Fail(run, "DependencyMissing", "No projects are mirrored yet; sync 'project' first.");
            return;
        }
        var failed = 0; string? firstCode = null;
        foreach (var pid in projectIds)
        {
            ct.ThrowIfCancellationRequested();
            try { await ReadPlanAsync(run, pid, ct); }
            catch (SysIntegrationException e) when (e.Code is not (SysIntegrationException.NotConfigured or SysIntegrationException.AuthFailed or SysIntegrationException.Disabled))
            {
                failed++; firstCode ??= e.Code;   // isolate per-project failures
            }
        }
        if (failed == projectIds.Count) Fail(run, firstCode ?? "HttpError", $"All {failed} project plan requests failed.");
        else if (failed > 0)
        {
            run.Status = SyncStatuses.Partial; run.ErrorCode = "PartialFailures";
            run.ErrorMessage = $"{failed} of {projectIds.Count} project plan requests failed (first error: {firstCode}).";
        }
    }

    private async Task ReadPlanAsync(SyncRun run, string pid, CancellationToken ct)
    {
        var plan = await sys.GetPlanItemsByProjectAsync(pid, ct);
        run.Pages++; run.Fetched += plan.Count;
        var payload = "[" + string.Join(",", plan.Select(SysJson.Compact)) + "]";
        await UpsertAsync(run, SysDatasets.ProjectPlan, [(pid, pid, payload)], ct);
    }

    private async Task ReadProjectEmployeesAsync(SyncRun run, string pid, CancellationToken ct)
    {
            var rows = await sys.GetProjectEmployeesAsync(pid, ct);
            run.Pages++; run.Fetched += rows.Count;
            var members = new System.Text.Json.Nodes.JsonArray();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in rows)
            {
                var eid = SysJson.Str(m, "EmployeeId")?.Trim();
                if (string.IsNullOrEmpty(eid) || !seen.Add(eid)) { if (string.IsNullOrEmpty(eid)) run.SkippedNoId++; else run.Duplicates++; continue; }
                members.Add(new System.Text.Json.Nodes.JsonObject
                {
                    ["EmployeeId"] = eid, ["EmployeeName"] = SysJson.Str(m, "EmployeeName"), ["EmployeeCode"] = SysJson.Str(m, "Code"),
                    ["RoleId"] = SysJson.Str(m, "RoleId"), ["RoleName"] = SysJson.Str(m, "RoleName"), ["DepartmentName"] = SysJson.Str(m, "DepartmentName"),
                    ["StartTime"] = SysJson.Str(m, "StartTime"), ["EndTime"] = SysJson.Str(m, "EndTime"),
                    ["Status"] = SysJson.Prop(m, "Status") is { ValueKind: JsonValueKind.True or JsonValueKind.False } st ? st.GetBoolean() : null,
                });
            }
            var payload = new System.Text.Json.Nodes.JsonObject { ["ProjectId"] = pid, ["Members"] = members }.ToJsonString();
            await UpsertAsync(run, SysDatasets.ProjectEmployee, [(pid, pid, payload)], ct);
    }

    /// <summary>
    /// Re-reads one project's plan and people (opening its page). No sync_run row: a single project must not count as a
    /// run of the whole dataset for the daily schedule. Failures are thrown to the caller, which shows them.
    /// </summary>
    public async Task<int> SyncProjectAsync(string projectId, CancellationToken ct)
    {
        var run = new SyncRun { Dataset = SysDatasets.ProjectPlan, Trigger = "page", Status = SyncStatuses.Running, StartedAt = clock.UtcNow.UtcDateTime };
        await ReadPlanAsync(run, projectId, ct);
        await ReadProjectEmployeesAsync(run, projectId, ct);
        await db.SaveChangesAsync(ct);
        return run.Inserted + run.Updated;
    }

    private async Task UpsertAsync(SyncRun run, string dataset, IReadOnlyList<(string Id, string? Parent, string Payload)> items, CancellationToken ct)
    {
        var now = clock.UtcNow.UtcDateTime;
        var ids = items.Select(i => i.Id).ToList();
        var existing = (await db.SysRecords.Where(r => r.Dataset == dataset && ids.Contains(r.SysId)).ToListAsync(ct))
            .ToDictionary(r => r.SysId, StringComparer.Ordinal);

        foreach (var (id, parent, payload) in items)
        {
            var hash = Hash(payload);
            if (existing.TryGetValue(id, out var rec))
            {
                rec.LastSeenAt = now;
                if (rec.PayloadHash == hash) { run.Unchanged++; continue; }
                rec.PayloadJson = payload; rec.PayloadHash = hash; rec.LastChangedAt = now; rec.ParentSysId = parent;
                db.SysRecordRevisions.Add(new SysRecordRevision { SysRecordId = rec.Id, PayloadHash = hash, PayloadJson = payload, CapturedAt = now });
                run.Updated++;
            }
            else
            {
                rec = new SysRecord { Dataset = dataset, SysId = id, ParentSysId = parent, PayloadJson = payload, PayloadHash = hash, FirstSeenAt = now, LastSeenAt = now, LastChangedAt = now };
                db.SysRecords.Add(rec);
                db.SysRecordRevisions.Add(new SysRecordRevision { SysRecordId = rec.Id, PayloadHash = hash, PayloadJson = payload, CapturedAt = now });
                run.Inserted++;
            }
        }
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    internal static SyncRunResult ToResult(SyncRun r) => new(r.Dataset, r.Status, r.Trigger, r.StartedAt, r.FinishedAt,
        r.Pages, r.Fetched, r.Inserted, r.Updated, r.Unchanged, r.SkippedNoId, r.Duplicates, r.ErrorCode, r.ErrorMessage);
}

/// <summary>Tolerant JSON helpers: SYS field casing/types are not fully confirmed, so nothing here throws on odd shapes.</summary>
public static class SysJson
{
    public static string Compact(JsonElement e) => JsonSerializer.Serialize(e);

    public static JsonElement? Prop(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in e.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    /// <summary>String view of a scalar property (null for missing/null). Raw values only; no interpretation.</summary>
    public static string? Str(JsonElement e, string name)
    {
        var v = Prop(e, name);
        if (v is null) return null;
        return v.Value.ValueKind switch
        {
            JsonValueKind.String => v.Value.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => v.Value.GetRawText(),
        };
    }

    public static string? ExtractId(JsonElement e)
    {
        var id = Str(e, "Id")?.Trim();
        return string.IsNullOrEmpty(id) ? null : id;
    }
}
