using ETEK.DeploymentManagement.Application.Abstractions;
using ETEK.DeploymentManagement.Infrastructure.Persistence;
using ETEK.DeploymentManagement.Infrastructure.Sheets;
using ETEK.DeploymentManagement.Infrastructure.Sync;
using ETEK.DeploymentManagement.Infrastructure.SysIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

namespace ETEK.DeploymentManagement.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SysIntegrationOptions>().Bind(configuration.GetSection(SysIntegrationOptions.SectionName));
        services.AddOptions<SyncScheduleOptions>().Bind(configuration.GetSection(SyncScheduleOptions.SectionName));
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<ETEK.DeploymentManagement.Application.Security.IOrgDirectory, UnconfiguredOrgDirectory>();

        var connectionString = configuration.GetConnectionString("Default");
        if (!string.IsNullOrWhiteSpace(connectionString))
            services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

        services.AddSysIntegrationClients();
        services.AddScoped<SysSyncService>();
        services.AddScoped<ISysSyncService>(sp => sp.GetRequiredService<SysSyncService>());
        services.AddScoped<PageRefreshService>();
        services.AddScoped<ETEK.DeploymentManagement.Infrastructure.Hrm.HrmEmployeeLinkService>();
        services.AddOptions<ETEK.DeploymentManagement.Infrastructure.Hrm.HrmIntegrationOptions>().Bind(configuration.GetSection(ETEK.DeploymentManagement.Infrastructure.Hrm.HrmIntegrationOptions.SectionName));
        services.AddHttpClient(ETEK.DeploymentManagement.Infrastructure.Hrm.HrmEmployeeClient.ClientName).ConfigureHttpClient((sp, c) => c.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<ETEK.DeploymentManagement.Infrastructure.Hrm.HrmIntegrationOptions>>().Value.RequestTimeoutSeconds));
        services.AddScoped<ETEK.DeploymentManagement.Infrastructure.Hrm.HrmEmployeeClient>();
        services.AddScoped<ETEK.DeploymentManagement.Infrastructure.Hrm.HrmTaskService>();
        services.AddScoped<ETEK.DeploymentManagement.Infrastructure.Hrm.HrmWorkspaceService>();
        services.AddScoped<ETEK.DeploymentManagement.Infrastructure.Hrm.HrmMeetingService>();
        services.AddOptions<SheetsOptions>().Bind(configuration.GetSection(SheetsOptions.SectionName));
        services.AddHttpClient("sheets");
        services.AddSingleton<ISheetSource, HttpSheetSource>();
        services.AddScoped<OnePageReportBuilder>();
        services.AddOptions<WorkloadOptions>().Bind(configuration.GetSection(WorkloadOptions.SectionName));
        services.AddScoped<ISysDataQueries, SysDataQueries>();
        services.AddScoped<IWorkloadQueries, WorkloadQueries>();
        services.AddScoped<IAuditLog, DbAuditLog>();
        return services;
    }

    /// <summary>Registers the read-only SYS HTTP clients. BaseAddress may be empty until configured; calls then fail with NotConfigured.</summary>
    public static IServiceCollection AddSysIntegrationClients(this IServiceCollection services)
    {
        void Configure(IServiceProvider sp, HttpClient c)
        {
            var o = sp.GetRequiredService<IOptions<SysIntegrationOptions>>().Value;
            if (Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var u)) c.BaseAddress = u;
            c.Timeout = TimeSpan.FromSeconds(Math.Max(1, o.RequestTimeoutSeconds));
        }
        services.AddHttpClient("sys", Configure)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        services.AddSingleton<ISysCredentialSource, DbCredentialSource>();
        // Singleton so the cached token is shared by every sync run.
        services.AddSingleton(sp => new SysTokenProvider(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient("sys"),
            sp.GetRequiredService<IOptions<SysIntegrationOptions>>(), sp.GetRequiredService<IClock>(), sp.GetService<ISysCredentialSource>()));
        services.AddScoped<ISysReadClient>(sp => new SysReadClient(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient("sys"), sp.GetRequiredService<SysTokenProvider>(),
            sp.GetRequiredService<IOptions<SysIntegrationOptions>>(), sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SysReadClient>>()));
        return services;
    }
}
