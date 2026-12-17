using System.Net;
using System.Net.Http.Json;
using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace ETEK.DeploymentManagement.IntegrationTests;

public class DailyScheduleTests
{
    // 06:00 in Asia/Ho_Chi_Minh = 23:00 UTC the previous day
    private static readonly DateTime Slot = new(2026, 12, 16, 23, 0, 0, DateTimeKind.Utc);
    private static Dictionary<string, DateTime?> All(DateTime t) => SysDatasets.All.ToDictionary(d => d, _ => (DateTime?)t);

    [Fact]
    public void Each_dataset_runs_once_per_day_at_six_in_the_morning()
    {
        var o = new SyncScheduleOptions();
        Assert.Equal(Slot, o.LastDailySlot(Slot.AddHours(5)));
        Assert.Equal(Slot.AddDays(-1), o.LastDailySlot(Slot.AddMinutes(-1)));
        Assert.Equal(SysDatasets.All.Count, SyncScheduler.Due(Slot.AddMinutes(1), All(Slot.AddHours(-2)), o).Count);
        Assert.Empty(SyncScheduler.Due(Slot.AddHours(20), All(Slot.AddMinutes(1)), o));
    }
}

public sealed class SysAccountApiTests : IDisposable
{
    private const string Key = "store-FAKE-key";
    private const string NewPassword = "new-FAKE-password-4471";
    private readonly TestDb _db = new();
    private readonly FakeSysHandler _sys = new();
    public void Dispose() => _db.Dispose();

    private WebApplicationFactory<Program> Factory(bool anonymous = true) => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseEnvironment("Testing");
        b.UseSetting("Database:MigrateOnStartup", "false");
        b.UseSetting("Access:AllowAnonymousRead", anonymous.ToString());
        b.UseSetting("Credentials:Key", Key);
        foreach (var (k, v) in new[] { ("Enabled", "true"), ("BaseUrl", "https://sys.invalid"), ("Username", "env-user"), ("Password", Fake.Password), ("DepartmentId", "d"), ("SbuId", "s") })
            b.UseSetting("SysIntegration:" + k, v);
        b.ConfigureTestServices(s =>
        {
            s.AddDbContext<AppDbContext>(o => o.UseSqlite(_db.Connection));
            s.AddHttpClient("sys").ConfigurePrimaryHttpMessageHandler(() => _sys);
        });
    });

    private static HttpRequestMessage Save(string password)
    {
        var m = new HttpRequestMessage(HttpMethod.Put, "/api/sys-account") { Content = JsonContent.Create(new { username = "new-user", password }) };
        return m;
    }

    [Fact]
    public async Task Without_sign_in_outside_local_development_nothing_can_be_saved_or_synced()
    {
        var c = Factory(anonymous: false).CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.SendAsync(Save(NewPassword))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/sys/sync-now", null)).StatusCode);
        Assert.Equal(0, _sys.TokenCalls);
        Assert.Empty(_db.NewContext().SysCredentials);
    }

    [Fact]
    public async Task A_saved_account_is_encrypted_used_for_sign_in_and_never_returned()
    {
        var c = Factory().CreateClient();
        var body = await (await c.SendAsync(Save(NewPassword))).Content.ReadAsStringAsync();
        Assert.Contains("\"ok\":true", body);
        Assert.Contains("username=new-user", _sys.Requests.Single(r => r.Path == "/token").Body);
        var row = _db.NewContext().SysCredentials.Single();
        Assert.DoesNotContain(NewPassword, row.PasswordCipher);
        Assert.Equal(NewPassword, SecretBox.Open(row.PasswordCipher, Key));
        var shown = await c.GetStringAsync("/api/sys-account");
        Assert.Contains("\"source\":\"app\"", shown);
        Assert.DoesNotContain(NewPassword, shown);
        Assert.DoesNotContain(row.PasswordCipher, shown);
    }

    [Fact]
    public async Task A_rejected_account_stays_paused_after_a_restart_and_saving_stops_after_three_failures()
    {
        _sys.Routes["/token"] = _ => FakeSysHandler.Json("""{"error":"invalid_grant"}""", HttpStatusCode.BadRequest);
        var first = Factory().CreateClient();
        Assert.Contains("\"ok\":false", await (await first.SendAsync(Save("bad"))).Content.ReadAsStringAsync());

        var restarted = Factory();   // new process: nothing in memory
        restarted.CreateClient();
        await Assert.ThrowsAsync<SysIntegrationException>(() => restarted.Services.GetRequiredService<SysTokenProvider>().GetTokenAsync(default));
        Assert.Equal(1, _sys.TokenCalls);

        await first.SendAsync(Save("bad2"));
        await first.SendAsync(Save("bad3"));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await first.SendAsync(Save("bad4"))).StatusCode);
        Assert.Equal(3, _sys.TokenCalls);
    }
}

[Collection("sync-serial")]
public sealed class PageRefreshTests : IDisposable
{
    private const string Pid = "11111111-1111-1111-1111-111111111111";
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 17, 3, 0, 0, TimeSpan.Zero));
    private readonly ScriptedClient _sys = new();
    public void Dispose() => _db.Dispose();

    private async Task<PageRefreshResult> Open(string page, string? id = null)
    {
        await using var ctx = _db.NewContext();
        var opts = Options.Create(Fake.Options());
        var schedule = Options.Create(new SyncScheduleOptions());
        var sync = new SysSyncService(ctx, _sys, _clock, opts, NullLogger<SysSyncService>.Instance, schedule);
        return await new PageRefreshService(ctx, sync, _clock, schedule, opts, NullLogger<PageRefreshService>.Instance).RefreshAsync(page, id, default);
    }

    [Fact]
    public async Task Reloading_within_fifteen_minutes_does_not_call_SYS_again()
    {
        _sys.Pages = (_, p) => new SysPage([ScriptedClient.Rec(Pid)], p, 100);
        var first = await Open("projects"); Assert.Null(first.Error); Assert.True(first.Changed);
        await Open("projects");
        _clock.UtcNow = _clock.UtcNow.AddMinutes(14);
        await Open("projects");
        Assert.Equal(1, _sys.Calls);
        _clock.UtcNow = _clock.UtcNow.AddMinutes(2);
        await Open("projects");
        Assert.Equal(2, _sys.Calls);
    }

    [Fact]
    public async Task A_project_page_reads_only_that_project()
    {
        _sys.Pages = (_, p) => new SysPage([ScriptedClient.Rec(Pid), ScriptedClient.Rec("22222222-2222-2222-2222-222222222222")], p, 100);
        await Open("projects");
        _sys.Calls = 0;
        await Open("project", Pid);
        Assert.Equal(2, _sys.Calls);   // its plan and its people; the list is still fresh
        await Open("project", Pid);
        Assert.Equal(2, _sys.Calls);
        await using var ctx = _db.NewContext();
        Assert.Equal(Pid, ctx.SysRecords.Single(r => r.Dataset == SysDatasets.ProjectPlan).SysId);
        Assert.DoesNotContain(ctx.SyncRuns, r => r.Dataset == SysDatasets.ProjectPlan);
    }
}
