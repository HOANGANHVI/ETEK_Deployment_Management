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
    /// <summary>One full sync per day at this Asia/Ho_Chi_Minh time (D-019). Empty = the older per-dataset intervals.</summary>
    public string DailyAt { get; set; } = "06:00";
    /// <summary>Opening a page re-reads its data only when older than this (D-019).</summary>
    public int OnDemandMinutes { get; set; } = 15;

    /// <summary>The latest daily slot at or before now (UTC), or null when DailyAt is not set.</summary>
    public DateTime? LastDailySlot(DateTime nowUtc)
    {
        if (!TimeOnly.TryParseExact(DailyAt, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var at)) return null;
        var vn = TimeSpan.FromHours(7);   // Asia/Ho_Chi_Minh has no daylight saving
        var local = nowUtc + vn;
        var slot = local.Date + at.ToTimeSpan();
        if (slot > local) slot = slot.AddDays(-1);
        return DateTime.SpecifyKind(slot - vn, DateTimeKind.Utc);
    }

    public TimeSpan IntervalFor(string dataset) =>
        TimeSpan.FromMinutes(Math.Max(1, DatasetIntervalMinutes.TryGetValue(dataset, out var m) ? m : IntervalMinutes));
}

public static class SyncScheduler
{
    // project must precede project_plan (plan iterates mirrored projects).
    private static readonly string[] Order = [SysDatasets.Project, SysDatasets.Solution, SysDatasets.CustomerRequirement, SysDatasets.FunnelYckh, SysDatasets.Employee, SysDatasets.EmployeeGroup, SysDatasets.ProjectEmployee, SysDatasets.ProjectPlan, SysDatasets.ProjectPayment];

    /// <summary>Datasets whose last attempt started at least one interval ago (or never ran). A failed run is retried only at the next slot/interval, not in a tight loop.</summary>
    public static IReadOnlyList<string> Due(DateTime nowUtc, IReadOnlyDictionary<string, DateTime?> lastStartedUtc, SyncScheduleOptions o)
    {
        var slot = o.LastDailySlot(nowUtc);
        return Order.Where(ds => !lastStartedUtc.TryGetValue(ds, out var last) || last is null
            || (slot is { } s ? last.Value < s : nowUtc - last.Value >= o.IntervalFor(ds))).ToList();
    }
}
