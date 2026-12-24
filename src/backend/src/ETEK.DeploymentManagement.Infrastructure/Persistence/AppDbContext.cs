using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ETEK.DeploymentManagement.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<SysRecord> SysRecords => Set<SysRecord>();
    public DbSet<SysRecordRevision> SysRecordRevisions => Set<SysRecordRevision>();
    public DbSet<SyncRun> SyncRuns => Set<SyncRun>();
    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();
    public DbSet<PlanItemSnapshot> PlanItemSnapshots => Set<PlanItemSnapshot>();
    public DbSet<SysCredential> SysCredentials => Set<SysCredential>();
    public DbSet<HrmToken> HrmTokens => Set<HrmToken>();
    public DbSet<HrmTask> HrmTasks => Set<HrmTask>();
    public DbSet<HrmMeeting> HrmMeetings => Set<HrmMeeting>();
    public DbSet<HrmMeetingMember> HrmMeetingMembers => Set<HrmMeetingMember>();
    public DbSet<HrmEmployeeLink> HrmEmployeeLinks => Set<HrmEmployeeLink>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("app");

        modelBuilder.Entity<SysRecord>(b =>
        {
            b.ToTable("sys_record");
            b.HasKey(x => x.Id);
            b.Property(x => x.Dataset).HasMaxLength(64);
            b.Property(x => x.SysId).HasMaxLength(128);
            b.Property(x => x.ParentSysId).HasMaxLength(128);
            b.Property(x => x.PayloadHash).HasMaxLength(64);
            b.HasIndex(x => new { x.Dataset, x.SysId }).IsUnique();   // idempotent upsert key
            b.HasIndex(x => new { x.Dataset, x.ParentSysId });
        });
        modelBuilder.Entity<SysRecordRevision>(b =>
        {
            b.ToTable("sys_record_revision");
            b.HasKey(x => x.Id);
            b.Property(x => x.PayloadHash).HasMaxLength(64);
            b.HasIndex(x => new { x.SysRecordId, x.CapturedAt });
            b.HasOne<SysRecord>().WithMany().HasForeignKey(x => x.SysRecordId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<HrmMeeting>(b =>
        {
            b.ToTable("hrm_meeting");
            b.HasKey(x => x.HrmMeetingId);
            b.Property(x => x.HrmMeetingId).HasMaxLength(64);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(1000);
            b.Property(x => x.TypeName).HasMaxLength(256);
            b.Property(x => x.StatusName).HasMaxLength(128);
            b.Property(x => x.Location).HasMaxLength(500);
            b.Property(x => x.RoomName).HasMaxLength(256);
            b.Property(x => x.StartTime).HasMaxLength(16);
            b.Property(x => x.EndTime).HasMaxLength(16);
            b.Property(x => x.CustomerName).HasMaxLength(500);
            b.Property(x => x.Creator).HasMaxLength(300);
        });
        modelBuilder.Entity<HrmMeetingMember>(b =>
        {
            b.ToTable("hrm_meeting_member");
            b.HasKey(x => new { x.HrmMeetingId, x.EmployeeHrmId });
            b.Property(x => x.HrmMeetingId).HasMaxLength(64);
            b.Property(x => x.EmployeeHrmId).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(300);
            b.Property(x => x.Role).HasMaxLength(128);
            b.Property(x => x.AttendanceStatus).HasMaxLength(64);
            b.HasIndex(x => x.EmployeeHrmId);
        });
        modelBuilder.Entity<HrmTask>(b =>
        {
            b.ToTable("hrm_task");
            b.HasKey(x => x.HrmTaskId);
            b.Property(x => x.HrmTaskId).HasMaxLength(64);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Title).HasMaxLength(1000);
            b.Property(x => x.TaskType).HasMaxLength(128);
            b.Property(x => x.StatusText).HasMaxLength(128);
            b.Property(x => x.AssigneeHrmId).HasMaxLength(64);
            b.Property(x => x.WorkspaceId).HasMaxLength(64);
            b.Property(x => x.WorkspaceName).HasMaxLength(300);
            b.Property(x => x.AssigneeName).HasMaxLength(300);
            b.Property(x => x.CreatedByName).HasMaxLength(300);
            b.Property(x => x.DueTime).HasMaxLength(16);
            b.Property(x => x.SolutionCode).HasMaxLength(128);
            b.Property(x => x.SolutionName).HasMaxLength(500);
            b.Property(x => x.ProspectiveProjectCode).HasMaxLength(128);
            b.Property(x => x.ProspectiveProjectName).HasMaxLength(500);
            b.Property(x => x.DeadlineStateText).HasMaxLength(128);
            b.HasIndex(x => x.AssigneeHrmId);
        });
        modelBuilder.Entity<HrmToken>(b =>
        {
            b.ToTable("hrm_token");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.TokenCipher).HasMaxLength(8000);
        });
        modelBuilder.Entity<SysCredential>(b =>
        {
            b.ToTable("sys_credential");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Username).HasMaxLength(256);
            b.Property(x => x.PasswordCipher).HasMaxLength(2000);
            b.Property(x => x.RejectedMessage).HasMaxLength(1000);
        });
        modelBuilder.Entity<HrmEmployeeLink>(b =>
        {
            b.ToTable("hrm_employee_link");
            b.HasKey(x => x.HrmEmployeeId);
            b.Property(x => x.HrmEmployeeId).HasMaxLength(64);
            b.Property(x => x.HrmName).HasMaxLength(300);
            b.Property(x => x.SysEmployeeId).HasMaxLength(64);
            b.Property(x => x.Status).HasMaxLength(16);
            b.Property(x => x.Method).HasMaxLength(16);
            b.Property(x => x.DecidedBy).HasMaxLength(256);
            b.Property(x => x.ProposedAt).HasConversion<UtcConverter>();
            b.Property(x => x.DecidedAt).HasConversion<UtcNullableConverter>();
            b.HasIndex(x => x.SysEmployeeId);
        });
        modelBuilder.Entity<PlanItemSnapshot>(b =>
        {
            b.ToTable("plan_item_snapshot");
            b.HasKey(x => new { x.ProjectId, x.ItemId });
            b.Property(x => x.ProjectId).HasMaxLength(128);
            b.Property(x => x.ItemId).HasMaxLength(128);
            b.Property(x => x.LastState).HasMaxLength(16);
            b.Property(x => x.FirstObservedState).HasMaxLength(16);
            b.Property(x => x.PlanDueDate).HasMaxLength(40);
            b.Property(x => x.FirstObservedAt).HasConversion<UtcConverter>();
            b.Property(x => x.LastObservedAt).HasConversion<UtcConverter>();
            b.Property(x => x.FirstOverdueAt).HasConversion<UtcNullableConverter>();
            b.Property(x => x.DoneObservedAt).HasConversion<UtcNullableConverter>();
        });
        modelBuilder.Entity<AuditLogEntry>(b =>
        {
            b.ToTable("audit_log");
            b.HasKey(x => x.Id);
            b.Property(x => x.Actor).HasMaxLength(128);
            b.Property(x => x.Action).HasMaxLength(64);
            b.Property(x => x.Target).HasMaxLength(128);
            b.Property(x => x.Outcome).HasMaxLength(32);
            b.Property(x => x.Detail).HasMaxLength(1000);
            b.HasIndex(x => x.At);
        });
        modelBuilder.Entity<SyncRun>(b =>
        {
            b.ToTable("sync_run");
            b.HasKey(x => x.Id);
            b.Property(x => x.Dataset).HasMaxLength(64);
            b.Property(x => x.Trigger).HasMaxLength(32);
            b.Property(x => x.Status).HasMaxLength(16);
            b.Property(x => x.ErrorCode).HasMaxLength(64);
            b.Property(x => x.ErrorMessage).HasMaxLength(1000);
            b.HasIndex(x => new { x.Dataset, x.StartedAt });
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // All timestamps are UTC; force Kind=Utc on read so they serialize with 'Z' on every provider.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcNullableConverter>();
    }

    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.ToUniversalTime(), v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class UtcNullableConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v == null ? v : v.Value.ToUniversalTime(), v => v == null ? v : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc));
}
