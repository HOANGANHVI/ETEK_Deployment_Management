using ETEK.DeploymentManagement.Application.Sys;

namespace ETEK.DeploymentManagement.Infrastructure.Sync;

/// <summary>Bound from the "Sync" section. D-011: default 30 minutes, overridable per dataset.</summary>
public sealed class SyncScheduleOptions
{
    public const string SectionName = "Sync";
    public int IntervalMinutes { get; set; } = 30;
    /// <summary>Per-dataset override, e.g. Sync__DatasetIntervalMinutes__customer_requirement=120.</summary>
    public Dictionary<string, int> DatasetIntervalMinutes { get; set; } = new() { [SysDatasets.EmployeeGroup] = 360, [SysDatasets.ProjectEmployee] = 120 };   // one read per group; membership changes rarely (override with Sync__DatasetIntervalMinutes__employee_group)
    /// <summary>A Running row older than this is treated as abandoned (crashed process) and no longer blocks new runs.</summary>
    public int StaleRunMinutes { get; set; } = 30;
    public int TickSeconds { get; set; } = 60;

    public TimeSpan IntervalFor(string dataset) =>
        TimeSpan.FromMinutes(Math.Max(1, DatasetIntervalMinutes.TryGetValue(dataset, out var m) ? m : IntervalMinutes));
}

public static class SyncScheduler
{
    // project must precede project_plan (plan iterates mirrored projects).
    private static readonly string[] Order = [SysDatasets.Project, SysDatasets.Solution, SysDatasets.CustomerRequirement, SysDatasets.Employee, SysDatasets.EmployeeGroup, SysDatasets.ProjectEmployee, SysDatasets.ProjectPlan];

    /// <summary>Datasets whose last attempt started at least one interval ago (or never ran). A failed run is retried only at the next interval, not in a tight loop.</summary>
    public static IReadOnlyList<string> Due(DateTime nowUtc, IReadOnlyDictionary<string, DateTime?> lastStartedUtc, SyncScheduleOptions o) =>
        Order.Where(ds => !lastStartedUtc.TryGetValue(ds, out var last) || last is null || nowUtc - last.Value >= o.IntervalFor(ds)).ToList();
}
