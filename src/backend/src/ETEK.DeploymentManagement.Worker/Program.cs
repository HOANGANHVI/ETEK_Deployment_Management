using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Infrastructure;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);
// Local, git-ignored .env (SYS credentials etc.). Real environment variables always win; ignored in Testing.
var dotEnv = ETEK.DeploymentManagement.Infrastructure.Configuration.DotEnv.ForConfiguration(builder.Environment.EnvironmentName, builder.Environment.ContentRootPath);
if (dotEnv.Values.Count > 0) builder.Configuration.AddInMemoryCollection(dotEnv.Values);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<SyncWorker>();

await builder.Build().RunAsync();

/// <summary>
/// Periodic read-only sync (D-011): each dataset has its own interval (default 30 min, Sync__DatasetIntervalMinutes__[dataset]).
/// A tick only starts datasets that are due; a failed run is retried at its next interval, never in a tight loop.
/// Does nothing unless SysIntegration:Enabled=true. Overlap is prevented in-process and via sync_run (Running rows).
/// The worker never crashes on SYS errors; failures are recorded in sync_run.
/// </summary>
internal sealed class SyncWorker(IServiceScopeFactory scopes, IConfiguration config, IOptions<SyncScheduleOptions> schedule, ILogger<SyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = schedule.Value;
        logger.LogInformation("Sync worker started (default interval {Minutes} min, tick {Tick}s)", o.IntervalMinutes, o.TickSeconds);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, o.TickSeconds)));
        do
        {
            if (!config.GetValue<bool>("SysIntegration:Enabled")) continue;
            try
            {
                using var scope = scopes.CreateScope();
                var queries = scope.ServiceProvider.GetRequiredService<ISysDataQueries>();
                var sync = scope.ServiceProvider.GetRequiredService<ISysSyncService>();
                var status = await queries.GetSourceStatusAsync(stoppingToken);
                var last = status.Datasets.ToDictionary(d => d.Dataset, d => d.LastRun?.StartedAt as DateTime?);
                foreach (var ds in SyncScheduler.Due(DateTime.UtcNow, last, o))
                {
                    var r = await sync.SyncDatasetAsync(ds, "schedule", stoppingToken);
                    logger.LogInformation("Sync {Dataset}: {Status} {Code}", r.Dataset, r.Status, r.ErrorCode);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogError("Sync cycle crashed: {Type}", e.GetType().Name); }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer t, CancellationToken ct)
    {
        try { return await t.WaitForNextTickAsync(ct); } catch (OperationCanceledException) { return false; }
    }
}
