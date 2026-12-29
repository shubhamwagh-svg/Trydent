using System.Text;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.Alerts.Infrastructure.Data;

public sealed class AlertsDbContext(DbContextOptions<AlertsDbContext> options)
    : DbContext(options), IAlertsDbContext
{
    private static long _inMemorySequence;

    public DbSet<AlertRecord> Alerts => Set<AlertRecord>();
    public DbSet<AlertHistoryEntry> AlertHistory => Set<AlertHistoryEntry>();
    public DbSet<AlertNote> AlertNotes => Set<AlertNote>();
    public DbSet<AlertRuleConfig> AlertRules => Set<AlertRuleConfig>();
    public DbSet<AlertRuleHistoryEntry> AlertRuleHistory => Set<AlertRuleHistoryEntry>();
    public DbSet<SiteAlertSettings> SiteAlertSettings => Set<SiteAlertSettings>();
    public DbSet<SystemSecurityHold> SystemSecurityHolds => Set<SystemSecurityHold>();
    public DbSet<DeviceStatusRecord> DeviceStatuses => Set<DeviceStatusRecord>();
    public DbSet<DeviceStatusHistory> DeviceStatusHistory => Set<DeviceStatusHistory>();
    public DbSet<NotificationDispatchLog> NotificationDispatchLogs => Set<NotificationDispatchLog>();
    public DbSet<CustomReportRecord> CustomReports => Set<CustomReportRecord>();
    public DbSet<ReportScheduleRecord> ReportSchedules => Set<ReportScheduleRecord>();
    public DbSet<ReportDeliveryLogRecord> ReportDeliveryLogs => Set<ReportDeliveryLogRecord>();
    public DbSet<ReportDeliveryRecipientRecord> ReportDeliveryRecipients => Set<ReportDeliveryRecipientRecord>();

    public async Task<long> NextAlertSequenceAsync(CancellationToken ct = default)
    {
        if (!Database.IsRelational())
        {
            return Interlocked.Increment(ref _inMemorySequence);
        }

        return await Database
            .SqlQueryRaw<long>("SELECT nextval('public.alert_number_seq') AS \"Value\"")
            .SingleAsync(ct);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("public");
        modelBuilder.HasSequence<long>("alert_number_seq", "public").StartsAt(1).IncrementsBy(1);

        modelBuilder.Entity<AlertRecord>(e =>
        {
            e.ToTable("alerts");
            e.HasKey(x => x.Id);
            e.Property(x => x.AlertNumber).HasMaxLength(32).IsRequired();
            e.Property(x => x.Code).HasMaxLength(80).IsRequired();
            e.Property(x => x.Module).HasConversion<string>().HasMaxLength(40).IsRequired();
            e.Property(x => x.Level).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Basis).HasConversion<string>().HasMaxLength(30).IsRequired();
            e.Property(x => x.Title).HasMaxLength(250).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000).IsRequired();
            e.Property(x => x.SystemAction).HasMaxLength(100).IsRequired();
            e.Property(x => x.ContainerNo).HasMaxLength(30);
            e.Property(x => x.TaskId).HasMaxLength(60);
            e.Property(x => x.YardEventId).HasMaxLength(80);
            e.Property(x => x.VisitId).HasMaxLength(80);
            e.Property(x => x.HoldId).HasMaxLength(80);
            e.Property(x => x.ExpectedValue).HasMaxLength(500);
            e.Property(x => x.ActualValue).HasMaxLength(500);
            e.Property(x => x.Location).HasMaxLength(150);
            e.Property(x => x.Gps).HasMaxLength(100);
            e.Property(x => x.OperatorId).HasMaxLength(100);
            e.Property(x => x.EquipmentId).HasMaxLength(100);
            e.Property(x => x.DeviceId).HasMaxLength(100);
            e.Property(x => x.UserId).HasMaxLength(150);
            e.Property(x => x.CustomerName).HasMaxLength(150);
            e.Property(x => x.AssignedTo).HasMaxLength(150);
            e.Property(x => x.AcknowledgedBy).HasMaxLength(150);
            e.Property(x => x.EscalatedTo).HasMaxLength(150);
            e.Property(x => x.ActionTaken).HasMaxLength(1000);
            e.Property(x => x.ClosureReason).HasMaxLength(500);
            e.Property(x => x.ClosedBy).HasMaxLength(150);
            e.Property(x => x.DeduplicationKey).HasMaxLength(250).IsRequired();
            e.Property(x => x.VerificationSummary).HasMaxLength(1000);
            e.Property(x => x.SourceService).HasMaxLength(80);

            e.HasIndex(x => x.AlertNumber).IsUnique();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.Status, x.RaisedAt });
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.DeduplicationKey });
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo });
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.DeviceId });
            e.HasIndex(x => new { x.Status, x.DueAt });

            e.HasMany(x => x.History).WithOne().HasForeignKey(x => x.AlertId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Notes).WithOne().HasForeignKey(x => x.AlertId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AlertHistoryEntry>(e =>
        {
            e.ToTable("alert_history");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(50).IsRequired();
            e.Property(x => x.FromStatus).HasMaxLength(30);
            e.Property(x => x.ToStatus).HasMaxLength(30);
            e.Property(x => x.OldValue).HasMaxLength(500);
            e.Property(x => x.NewValue).HasMaxLength(500);
            e.Property(x => x.Details).HasMaxLength(2000).IsRequired();
            e.Property(x => x.PerformedBy).HasMaxLength(150).IsRequired();
            e.HasIndex(x => new { x.AlertId, x.PerformedAt });
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.PerformedAt });
        });

        modelBuilder.Entity<AlertNote>(e =>
        {
            e.ToTable("alert_notes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Text).HasMaxLength(2000);
            e.Property(x => x.CreatedBy).HasMaxLength(150).IsRequired();
            e.HasIndex(x => new { x.AlertId, x.CreatedAt });
        });

        modelBuilder.Entity<AlertRuleConfig>(e =>
        {
            e.ToTable("alert_rules");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(80).IsRequired();
            e.Property(x => x.Module).HasConversion<string>().HasMaxLength(40).IsRequired();
            e.Property(x => x.Level).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.ThresholdUnit).HasMaxLength(50);
            e.Property(x => x.EscalateTo).HasMaxLength(150).IsRequired();
            e.Property(x => x.NotifyRoles).HasDefaultValue(false);
            e.Property(x => x.SystemAction).HasMaxLength(100).IsRequired();
            e.Property(x => x.UpdatedBy).HasMaxLength(150);
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<AlertRuleHistoryEntry>(e =>
        {
            e.ToTable("alert_rule_history");
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(80).IsRequired();
            e.Property(x => x.Module).HasConversion<string>().HasMaxLength(40).IsRequired();
            e.Property(x => x.ChangesJson).IsRequired();
            e.Property(x => x.ChangedBy).HasMaxLength(150).IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.Module, x.ChangedAt });
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.ChangedAt });
        });

        modelBuilder.Entity<SiteAlertSettings>(e =>
        {
            e.ToTable("site_alert_settings");
            e.HasKey(x => x.Id);
            e.Property(x => x.TimeZoneId).HasMaxLength(100).IsRequired();
            e.Property(x => x.UpdatedBy).HasMaxLength(150);
            e.HasIndex(x => new { x.ClientId, x.SiteId }).IsUnique();
        });

        modelBuilder.Entity<SystemSecurityHold>(e =>
        {
            e.ToTable("system_security_holds");
            e.HasKey(x => x.Id);
            e.Property(x => x.ContainerNo).HasMaxLength(30).IsRequired();
            e.Property(x => x.TriggeredByAlertNumber).HasMaxLength(32);
            e.Property(x => x.TriggerAlertCode).HasMaxLength(80).IsRequired();
            e.Property(x => x.HoldType).HasMaxLength(50).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.PlacedBy).HasMaxLength(150).IsRequired();
            e.Property(x => x.ReleasedBy).HasMaxLength(150);
            e.Property(x => x.ReleaseReference).HasMaxLength(100);
            e.Property(x => x.ReleaseReason).HasMaxLength(500);
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo, x.Status });
        });

        modelBuilder.Entity<DeviceStatusRecord>(e =>
        {
            e.ToTable("device_statuses");
            e.HasKey(x => x.Id);
            e.Property(x => x.DeviceId).HasMaxLength(100).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(50).IsRequired();
            e.Property(x => x.GateOrEquipment).HasMaxLength(100).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
            e.Property(x => x.Health).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.ChangedBy).HasMaxLength(150);
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.DeviceId }).IsUnique();
        });

        modelBuilder.Entity<DeviceStatusHistory>(e =>
        {
            e.ToTable("device_status_history");
            e.HasKey(x => x.Id);
            e.Property(x => x.DeviceId).HasMaxLength(100).IsRequired();
            e.Property(x => x.PreviousStatus).HasConversion<string>().HasMaxLength(30).IsRequired();
            e.Property(x => x.NewStatus).HasConversion<string>().HasMaxLength(30).IsRequired();
            e.Property(x => x.Health).HasConversion<string>().HasMaxLength(20).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.ChangedBy).HasMaxLength(150);
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.DeviceId, x.StartedAt });
        });

        modelBuilder.Entity<NotificationDispatchLog>(e =>
        {
            e.ToTable("notification_dispatch_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Channel).HasMaxLength(20).IsRequired();
            e.Property(x => x.Recipient).HasMaxLength(250).IsRequired();
            e.Property(x => x.Subject).HasMaxLength(300).IsRequired();
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.ErrorMessage).HasMaxLength(1000);
            e.HasIndex(x => new { x.AlertId, x.DispatchedAt });
        });

        modelBuilder.Entity<CustomReportRecord>(e =>
        {
            e.ToTable("custom_reports");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Source).HasMaxLength(64).IsRequired();
            e.Property(x => x.ColsJson).IsRequired();
            e.Property(x => x.Period).HasMaxLength(20).IsRequired();
            e.Property(x => x.RulesJson).IsRequired();
            e.Property(x => x.GroupBysJson).IsRequired();
            e.Property(x => x.Chart).HasMaxLength(20).IsRequired();
            e.Property(x => x.SortBy).HasMaxLength(64).IsRequired();
            e.Property(x => x.Format).HasMaxLength(10).IsRequired();
            e.Property(x => x.Schedule).HasMaxLength(30);
            e.Property(x => x.RecipientsJson).IsRequired();
            e.Property(x => x.CreatedBy).HasMaxLength(150).IsRequired();
            e.Property(x => x.CreatedByName).HasMaxLength(150).IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.OwnerUserId, x.UpdatedAt });
        });

        modelBuilder.Entity<ReportScheduleRecord>(e =>
        {
            e.ToTable("report_schedules");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(20).IsRequired();
            e.Property(x => x.Report).HasMaxLength(120).IsRequired();
            e.Property(x => x.ReportName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Frequency).HasMaxLength(20).IsRequired();
            e.Property(x => x.TimeHhMm).HasMaxLength(5).IsRequired();
            e.Property(x => x.Timezone).HasMaxLength(100).IsRequired();
            e.Property(x => x.Format).HasMaxLength(10).IsRequired();
            e.Property(x => x.RecipientsJson).IsRequired();
            e.Property(x => x.LastRunStatus).HasMaxLength(20);
            e.Property(x => x.CreatedBy).HasMaxLength(150).IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.UpdatedAt });
            e.HasIndex(x => new { x.Active, x.NextRunAt });
        });

        modelBuilder.Entity<ReportDeliveryLogRecord>(e =>
        {
            e.ToTable("report_delivery_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.ScheduleId).HasMaxLength(64).IsRequired();
            e.Property(x => x.ScheduleName).HasMaxLength(120).IsRequired();
            e.Property(x => x.Kind).HasMaxLength(20).IsRequired();
            e.Property(x => x.Report).HasMaxLength(120).IsRequired();
            e.Property(x => x.Trigger).HasMaxLength(20).IsRequired();
            e.Property(x => x.Format).HasMaxLength(10).IsRequired();
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.ErrorMessage).HasMaxLength(2000);
            e.Property(x => x.ParentLogId).HasMaxLength(64);
            e.Property(x => x.TriggeredBy).HasMaxLength(150).IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.StartedAt });
            e.HasIndex(x => new { x.ScheduleId, x.StartedAt });
            e.HasMany(x => x.Recipients).WithOne().HasForeignKey(x => x.LogId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReportDeliveryRecipientRecord>(e =>
        {
            e.ToTable("report_delivery_recipients");
            e.HasKey(x => x.Id);
            e.Property(x => x.LogId).HasMaxLength(64).IsRequired();
            e.Property(x => x.Email).HasMaxLength(255).IsRequired();
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.ProviderMessageId).HasMaxLength(255);
            e.Property(x => x.ErrorMessage).HasMaxLength(1000);
            e.HasIndex(x => x.LogId);
        });

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
            }
        }
    }

    private static string ToSnakeCase(string input)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < input.Length; i++)
        {
            var c = input[i];
            if (i > 0 && (char.IsUpper(c) || (char.IsDigit(c) && !char.IsDigit(input[i - 1]))))
            {
                sb.Append('_');
            }
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
