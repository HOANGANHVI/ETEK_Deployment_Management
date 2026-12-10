using System.Text.Json;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static ETEK.DeploymentManagement.IntegrationTests.ScriptedClient;

namespace ETEK.DeploymentManagement.IntegrationTests;

/// <summary>Sync behaviour on a relational (SQLite) database with a scripted SYS client. No live SYS.</summary>
[Collection("sync-serial")]
public class SysSyncTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 2, 3, 0, 0, TimeSpan.Zero));

    public void Dispose() => _db.Dispose();

    private SysSyncService Svc(Application.Abstractions.ISysReadClient c, Action<SysIntegrationOptions>? tweak = null, AppDbContext? ctx = null) =>
        new(ctx ?? _db.NewContext(), c, _clock, Microsoft.Extensions.Options.Options.Create(Fake.Options(tweak)), NullLogger<SysSyncService>.Instance);

    /// <summary>Serves a fixed list in pages of <paramref name="size"/>, like a well-behaved SYS.</summary>
    private static Func<string, int, SysPage> Paged(int size, params JsonElement[] all) =>
        (_, n) => new SysPage(all.Skip((n - 1) * size).Take(size).ToList(), n, size);

    private static ScriptedClient Five(Func<string, int, SysPage>? pages = null) =>
        new() { Pages = pages ?? Paged(2, Rec("a"), Rec("b"), Rec("c"), Rec("d"), Rec("e")) };

    private int Count(string ds) { using var c = _db.NewContext(); return c.SysRecords.Count(r => r.Dataset == ds); }

    // ---------- pagination ----------
    [Fact]
    public async Task Reads_every_page_until_a_short_page()
    {
        var r = await Svc(Five()).SyncDatasetAsync("project", "test", default);
        Assert.Equal(SyncStatuses.Succeeded, r.Status);
        Assert.Equal(3, r.Pages);
        Assert.Equal(5, r.Fetched);
        Assert.Equal(5, r.Inserted);
        Assert.Equal(5, Count("project"));
    }

    [Fact]
    public async Task Exact_multiple_of_page_size_is_ended_by_the_empty_page()
    {
        var c = new ScriptedClient { Pages = Paged(2, Rec("a"), Rec("b"), Rec("c"), Rec("d")) };
        var r = await Svc(c).SyncDatasetAsync("solution", "test", default);
        Assert.Equal(3, r.Pages);   // 2 full pages + 1 empty
        Assert.Equal(4, r.Inserted);
    }

    [Fact]
    public async Task Source_ignoring_PageNumber_does_not_loop_forever()
    {
        var c = new ScriptedClient { Pages = (_, n) => new SysPage([Rec("a"), Rec("b")], n, 2) };
        var r = await Svc(c).SyncDatasetAsync("project", "test", default);
        Assert.Equal(2, r.Pages);
        Assert.Equal(2, r.Inserted);
        Assert.Equal(2, r.Duplicates);
    }

    [Fact]
    public async Task Hitting_MaxPages_with_full_pages_is_reported_as_Partial_and_keeps_fetched_data()
    {
        var c = new ScriptedClient { Pages = (_, n) => new SysPage([Rec($"p{n}a"), Rec($"p{n}b")], n, 2) };
        var r = await Svc(c, o => o.MaxPages = 3).SyncDatasetAsync("project", "test", default);
        Assert.Equal(SyncStatuses.Partial, r.Status);
        Assert.Equal("MaxPagesReached", r.ErrorCode);
        Assert.Equal(6, Count("project"));
    }

    // ---------- idempotency / history ----------
    [Fact]
    public async Task Rerunning_the_same_sync_creates_no_duplicates_and_no_new_revisions()
    {
        await Svc(Five()).SyncDatasetAsync("project", "test", default);
        var r2 = await Svc(Five()).SyncDatasetAsync("project", "test", default);
        Assert.Equal(0, r2.Inserted);
        Assert.Equal(0, r2.Updated);
        Assert.Equal(5, r2.Unchanged);
        Assert.Equal(5, Count("project"));
        using var c = _db.NewContext();
        Assert.Equal(5, c.SysRecordRevisions.Count());
    }

    [Fact]
    public async Task Changed_payload_updates_the_mirror_and_adds_a_revision()
    {
        await Svc(Five()).SyncDatasetAsync("project", "test", default);
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        var changed = new ScriptedClient { Pages = Paged(2, Rec("a", "RENAMED"), Rec("b"), Rec("c"), Rec("d"), Rec("e")) };
        var r = await Svc(changed).SyncDatasetAsync("project", "test", default);

        Assert.Equal(1, r.Updated);
        Assert.Equal(4, r.Unchanged);
        using var c = _db.NewContext();
        var rec = c.SysRecords.Single(x => x.SysId == "a");
        Assert.Contains("RENAMED", rec.PayloadJson);
        Assert.Equal(_clock.UtcNow.UtcDateTime, rec.LastChangedAt);
        Assert.True(rec.FirstSeenAt < rec.LastChangedAt);
        Assert.Equal(2, c.SysRecordRevisions.Count(v => v.SysRecordId == rec.Id));
        Assert.Equal(6, c.SysRecordRevisions.Count());
    }

    [Fact]
    public async Task Records_missing_from_a_later_response_are_never_deleted()
    {
        await Svc(Five()).SyncDatasetAsync("project", "test", default);
        var onlyA = new ScriptedClient { Pages = Paged(2, Rec("a")) };
        var r = await Svc(onlyA).SyncDatasetAsync("project", "test", default);
        Assert.Equal(SyncStatuses.Succeeded, r.Status);
        Assert.Equal(5, Count("project"));
    }

    [Fact]
    public async Task Same_id_in_two_datasets_is_kept_separately()
    {
        var c = new ScriptedClient { Pages = Paged(10, Rec("same")) };
        await Svc(c).SyncDatasetAsync("project", "test", default);
        await Svc(c).SyncDatasetAsync("solution", "test", default);
        Assert.Equal(1, Count("project"));
        Assert.Equal(1, Count("solution"));
    }

    // ---------- data quality ----------
    [Fact]
    public async Task Duplicate_ids_are_collapsed_and_records_without_id_are_skipped_and_counted()
    {
        var c = new ScriptedClient { Pages = Paged(10, Rec("a"), Rec("a"), Obj("""{"Name":"no id"}"""), Obj("""{"Id":""}"""), Rec("b")) };
        var r = await Svc(c).SyncDatasetAsync("project", "test", default);
        Assert.Equal(2, r.Inserted);
        Assert.Equal(1, r.Duplicates);
        Assert.Equal(2, r.SkippedNoId);
    }

    [Fact]
    public async Task Id_matching_is_case_insensitive_on_the_property_name_and_never_uses_the_display_name()
    {
        var c = new ScriptedClient { Pages = Paged(10, Obj("""{"id":"x1","Name":"Same Name"}"""), Obj("""{"Id":"x2","Name":"Same Name"}""")) };
        var r = await Svc(c).SyncDatasetAsync("project", "test", default);
        Assert.Equal(2, r.Inserted);   // identical names are still two distinct SYS records
    }

    // ---------- failure handling ----------
    [Fact]
    public async Task Failure_on_a_later_page_writes_nothing_and_is_visible()
    {
        var c = new ScriptedClient
        {
            Pages = (_, n) => n == 1 ? new SysPage([Rec("a"), Rec("b")], 1, 2)
                : throw new SysIntegrationException(SysIntegrationException.Transient, "SYS /x failed after 4 attempts."),
        };
        var r = await Svc(c).SyncDatasetAsync("project", "test", default);
        Assert.Equal(SyncStatuses.Failed, r.Status);
        Assert.Equal(SysIntegrationException.Transient, r.ErrorCode);
        Assert.Equal(0, Count("project"));
    }

    [Fact]
    public async Task Failed_run_keeps_last_good_data_and_does_not_overwrite_with_empty()
    {
        await Svc(Five()).SyncDatasetAsync("project", "test", default);
        var broken = new ScriptedClient { Pages = (_, _) => throw new SysIntegrationException(SysIntegrationException.HttpError, "HTTP 500") };
        var r = await Svc(broken).SyncDatasetAsync("project", "test", default);
        Assert.Equal(SyncStatuses.Failed, r.Status);
        Assert.Equal(5, Count("project"));
    }

    [Fact]
    public async Task Unexpected_exception_is_recorded_without_leaking_exception_text()
    {
        var c = new ScriptedClient { Pages = (_, _) => throw new InvalidOperationException($"secret {Fake.Password}") };
        var r = await Svc(c).SyncDatasetAsync("project", "test", default);
        Assert.Equal("Unexpected", r.ErrorCode);
        Assert.DoesNotContain(Fake.Password, r.ErrorMessage);
        using var db = _db.NewContext();
        Assert.DoesNotContain(Fake.Password, db.SyncRuns.Single().ErrorMessage);
    }

    [Fact]
    public async Task One_failing_dataset_does_not_erase_or_block_the_others()
    {
        await Svc(Five()).SyncDatasetAsync("project", "test", default);
        var c = new ScriptedClient
        {
            Pages = (ds, n) => ds == "project" ? throw new SysIntegrationException(SysIntegrationException.HttpError, "HTTP 500")
                : new SysPage(n == 1 ? [Rec("s1")] : [], n, 2),
            Plans = _ => [],
        };
        var results = await Svc(c).SyncAllAsync("test", default);

        Assert.Equal(SyncStatuses.Failed, results.Single(x => x.Dataset == "project").Status);
        Assert.Equal(SyncStatuses.Succeeded, results.Single(x => x.Dataset == "solution").Status);
        Assert.Equal(SyncStatuses.Succeeded, results.Single(x => x.Dataset == "customer_requirement").Status);
        Assert.Equal(5, Count("project"));
        Assert.Equal(1, Count("solution"));
    }

    [Fact]
    public async Task Cancellation_is_recorded_as_Cancelled()
    {
        using var cts = new CancellationTokenSource();
        var c = new ScriptedClient { Pages = (_, _) => { cts.Cancel(); throw new OperationCanceledException(cts.Token); } };
        var r = await Svc(c).SyncDatasetAsync("project", "test", cts.Token);
        Assert.Equal(SyncStatuses.Cancelled, r.Status);
    }

    // ---------- configuration gates ----------
    [Fact]
    public async Task Unconfigured_sync_fails_visibly_without_any_SYS_call()
    {
        var c = Five();
        var r = await Svc(c, o => { o.Username = ""; o.Password = ""; }).SyncDatasetAsync("project", "test", default);
        Assert.Equal(SyncStatuses.Failed, r.Status);
        Assert.Equal(SysIntegrationException.NotConfigured, r.ErrorCode);
        Assert.Equal(0, c.Calls);
        Assert.DoesNotContain(Fake.Password, r.ErrorMessage ?? "");
        using var db = _db.NewContext();
        Assert.Equal(1, db.SyncRuns.Count());   // the failed attempt is on record
    }

    [Fact]
    public async Task Disabled_integration_fails_visibly_without_any_SYS_call()
    {
        var c = Five();
        var r = await Svc(c, o => o.Enabled = false).SyncDatasetAsync("project", "test", default);
        Assert.Equal(SysIntegrationException.Disabled, r.ErrorCode);
        Assert.Equal(0, c.Calls);
    }

    [Fact]
    public async Task Unknown_dataset_is_rejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Svc(Five()).SyncDatasetAsync("employees", "test", default));
    }

    // ---------- run history ----------
    [Fact]
    public async Task Every_attempt_is_recorded_with_counts_and_timestamps()
    {
        await Svc(Five()).SyncDatasetAsync("project", "schedule", default);
        using var db = _db.NewContext();
        var run = db.SyncRuns.Single();
        Assert.Equal("schedule", run.Trigger);
        Assert.Equal(SyncStatuses.Succeeded, run.Status);
        Assert.Equal((3, 5, 5), (run.Pages, run.Fetched, run.Inserted));
        Assert.NotNull(run.FinishedAt);
    }

    [Fact]
    public async Task A_second_concurrent_run_of_the_same_dataset_is_refused()
    {
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var slow = new SlowClient(entered, release);
        var first = Svc(slow).SyncDatasetAsync("project", "test", default);
        await entered.Task;
        var second = await Svc(Five()).SyncDatasetAsync("project", "test", default);
        Assert.Equal(SyncStatuses.Skipped, second.Status);
        Assert.Equal("AlreadyRunning", second.ErrorCode);
        release.SetResult();
        Assert.Equal(SyncStatuses.Succeeded, (await first).Status);
    }

    private sealed class SlowClient(TaskCompletionSource entered, TaskCompletionSource release) : Application.Abstractions.ISysReadClient
    {
        public async Task<SysPage> SearchProjectsAsync(int n, CancellationToken ct) { entered.TrySetResult(); await release.Task; return new SysPage([], n, 2); }
        public Task<SysPage> SearchSolutionsAsync(int n, CancellationToken ct) => throw new NotSupportedException();
        public Task<SysPage> SearchCustomerRequirementsAsync(int n, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<JsonElement>> SearchEmployeesAsync(int year, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<JsonElement>> SearchEmployeeGroupsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> GetEmployeeGroupMembersAsync(string groupId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<JsonElement>> GetProjectEmployeesAsync(string projectId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<JsonElement>> GetPlanItemsByProjectAsync(string id, CancellationToken ct) => throw new NotSupportedException();
    }

    // ---------- project plans ----------
    [Fact]
    public async Task Plan_sync_needs_projects_first()
    {
        var c = new ScriptedClient();
        var r = await Svc(c).SyncDatasetAsync("project_plan", "test", default);
        Assert.Equal("DependencyMissing", r.ErrorCode);
        Assert.Equal(0, c.Calls);
    }

    [Fact]
    public async Task Plans_are_stored_one_record_per_project_keyed_by_project_id_and_are_idempotent()
    {
        var c = new ScriptedClient
        {
            Pages = Paged(10, Rec("p1"), Rec("p2")),
            Plans = id => [Obj($$"""{"PlanName":"plan of {{id}}","ResponsiblePersionName":"R"}"""), Obj("""{"PlanName":"second"}""")],
        };
        await Svc(c).SyncDatasetAsync("project", "test", default);
        var r1 = await Svc(c).SyncDatasetAsync("project_plan", "test", default);
        var r2 = await Svc(c).SyncDatasetAsync("project_plan", "test", default);

        Assert.Equal(SyncStatuses.Succeeded, r1.Status);
        Assert.Equal((2, 4), (r1.Inserted, r1.Fetched));
        Assert.Equal((0, 0, 2), (r2.Inserted, r2.Updated, r2.Unchanged));
        using var db = _db.NewContext();
        var rec = db.SysRecords.Single(x => x.Dataset == "project_plan" && x.SysId == "p1");
        Assert.Equal("p1", rec.ParentSysId);
        Assert.Equal(2, JsonDocument.Parse(rec.PayloadJson).RootElement.GetArrayLength());
    }

    [Fact]
    public async Task One_project_plan_failure_is_isolated_and_reported_as_Partial()
    {
        var c = new ScriptedClient
        {
            Pages = Paged(10, Rec("p1"), Rec("p2"), Rec("p3")),
            Plans = id => id == "p2" ? throw new SysIntegrationException(SysIntegrationException.HttpError, "HTTP 500") : [Obj("""{"PlanName":"x"}""")],
        };
        await Svc(c).SyncDatasetAsync("project", "test", default);
        var r = await Svc(c).SyncDatasetAsync("project_plan", "test", default);
        Assert.Equal(SyncStatuses.Partial, r.Status);
        Assert.Equal("PartialFailures", r.ErrorCode);
        Assert.Equal(2, Count("project_plan"));
    }

    [Fact]
    public async Task Auth_failure_during_plan_sync_aborts_instead_of_hammering_SYS_per_project()
    {
        var c = new ScriptedClient
        {
            Pages = Paged(10, Rec("p1"), Rec("p2"), Rec("p3")),
            Plans = _ => throw new SysIntegrationException(SysIntegrationException.AuthFailed, "HTTP 401"),
        };
        await Svc(c).SyncDatasetAsync("project", "test", default);
        var before = c.Calls;
        var r = await Svc(c).SyncDatasetAsync("project_plan", "test", default);
        Assert.Equal(SysIntegrationException.AuthFailed, r.ErrorCode);
        Assert.Equal(1, c.Calls - before);
    }

    // ---------- end to end through the real HTTP client (mocked transport) ----------
    [Fact]
    public async Task End_to_end_real_client_over_mock_transport_persists_and_reruns_idempotently()
    {
        var h = new ClientHarness(o => o.ProjectPageSize = 2);
        h.Handler.Routes["/api/Project/SearchProject"] = n => n switch
        {
            1 => FakeSysHandler.List("ListResult", """{"Id":"p1","Code":"PRJ-1","Name":"Alpha","Status":1}""", """{"Id":"p2","Code":"PRJ-2","Name":"Beta"}"""),
            _ => FakeSysHandler.List("ListResult", """{"Id":"p3","Code":"PRJ-3","Name":"Gamma"}"""),
        };
        SysSyncService Real() => new(_db.NewContext(), h.Client, _clock, Microsoft.Extensions.Options.Options.Create(Fake.Options(o => o.ProjectPageSize = 2)), NullLogger<SysSyncService>.Instance);

        var r1 = await Real().SyncDatasetAsync("project", "test", default);
        Assert.Equal((SyncStatuses.Succeeded, 3, 2), (r1.Status, r1.Inserted, r1.Pages));
        // second run: route counter continues (3rd and 4th call) -> reset to same data
        h.Handler.Routes["/api/Project/SearchProject"] = n => n % 2 == 1
            ? FakeSysHandler.List("ListResult", """{"Id":"p1","Code":"PRJ-1","Name":"Alpha","Status":1}""", """{"Id":"p2","Code":"PRJ-2","Name":"Beta"}""")
            : FakeSysHandler.List("ListResult", """{"Id":"p3","Code":"PRJ-3","Name":"Gamma"}""");
        var r2 = await Real().SyncDatasetAsync("project", "test", default);
        Assert.Equal((3, 0), (r2.Unchanged, r2.Inserted));
        Assert.Equal(3, Count("project"));
        Assert.All(h.Handler.ApiCalls, r => Assert.Equal("POST", r.Method));
    }
}
