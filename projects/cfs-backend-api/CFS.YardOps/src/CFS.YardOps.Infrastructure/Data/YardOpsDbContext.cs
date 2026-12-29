using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Infrastructure.Data;

public sealed class YardOpsDbContext(DbContextOptions<YardOpsDbContext> options)
    : DbContext(options), IYardOpsDbContext
{
    public DbSet<ParkingSpot> ParkingSpots => Set<ParkingSpot>();
    public DbSet<ContainerPlacement> ContainerPlacements => Set<ContainerPlacement>();
    public DbSet<PlacementCell> PlacementCells => Set<PlacementCell>();
    public DbSet<YardEvent> YardEvents => Set<YardEvent>();
    public DbSet<YardEventImage> YardEventImages => Set<YardEventImage>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<YardTask> Tasks => Set<YardTask>();
    public DbSet<YardTaskStep> TaskSteps => Set<YardTaskStep>();
    public DbSet<YardTaskValidation> TaskValidations => Set<YardTaskValidation>();
    public DbSet<YardEquipment> Equipment => Set<YardEquipment>();
    public DbSet<YardEquipmentDevice> EquipmentDevices => Set<YardEquipmentDevice>();
    public DbSet<YardEquipmentSensor> EquipmentSensors => Set<YardEquipmentSensor>();
    public DbSet<YardEquipmentSensorEvent> EquipmentSensorEvents => Set<YardEquipmentSensorEvent>();
    public DbSet<YardOperator> Operators => Set<YardOperator>();
    public DbSet<TaskApproval> Approvals => Set<TaskApproval>();
    public DbSet<RehandleSettings> RehandleSettings => Set<RehandleSettings>();
    public DbSet<TaskAuditLog> AuditLogs => Set<TaskAuditLog>();
    public DbSet<YardTaskBulkUpload> TaskBulkUploads => Set<YardTaskBulkUpload>();
    public DbSet<ContainerHoldRecord> ContainerHolds => Set<ContainerHoldRecord>();
    public DbSet<TaskRule> TaskRules => Set<TaskRule>();
    public DbSet<UserTaskDisplaySettings> UserDisplaySettings => Set<UserTaskDisplaySettings>();
    public DbSet<UserDisplaySettings> DisplaySettings => Set<UserDisplaySettings>();
    public DbSet<Geofence> Geofences => Set<Geofence>();
    public DbSet<ZoneCategory> ZoneCategories => Set<ZoneCategory>();
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<OperatorShift> OperatorShifts => Set<OperatorShift>();
    public DbSet<OperatorShiftBreak> OperatorShiftBreaks => Set<OperatorShiftBreak>();
    public DbSet<TaskIdempotencyRecord> TaskIdempotencyRecords => Set<TaskIdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("public");

        modelBuilder.Entity<ParkingSpot>(e =>
        {
            e.ToTable("parking_spots", t => t.HasCheckConstraint("ck_parking_spots_stack_odd", "stack_number > 0 AND stack_number % 2 = 1"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Bay).HasMaxLength(20).IsRequired();
            e.Property(x => x.RowCode).HasMaxLength(20).IsRequired();
            e.Property(x => x.Boundary).HasColumnType("geometry (polygon, 4326)").IsRequired();
            e.Property(x => x.Center).HasColumnType("geometry (point, 4326)");
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.SourceRowNumber }).IsUnique();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.Bay, x.RowCode, x.StackNumber }).IsUnique();
            e.HasIndex(x => x.Boundary).HasMethod("gist");
        });

        modelBuilder.Entity<ContainerPlacement>(e =>
        {
            e.ToTable("container_placements");
            e.HasKey(x => x.Id);
            e.Property(x => x.ContainerNumber).HasMaxLength(20);
            e.Property(x => x.ParkingSpotName).HasMaxLength(150);
            e.Property(x => x.Bay).HasMaxLength(20).IsRequired();
            e.Property(x => x.RowCode).HasMaxLength(20).IsRequired();
            e.Property(x => x.ParkingLocation).HasMaxLength(150).IsRequired();
            e.Property(x => x.Position).HasMaxLength(20);
            e.Property(x => x.PlacementPoint).HasColumnType("geometry (point, 4326)");
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNumber }).HasFilter("removed_at IS NULL").IsUnique();
            e.HasMany(x => x.Cells).WithOne().HasForeignKey(x => x.PlacementId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PlacementCell>(e =>
        {
            e.ToTable("placement_cells", t => t.HasCheckConstraint("ck_placement_cells_tier_positive", "tier > 0"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ParkingSpotId, x.Tier }).HasFilter("released_at IS NULL").IsUnique();
        });

        modelBuilder.Entity<YardEvent>(e =>
        {
            e.ToTable("yard_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.SourceEventId).HasMaxLength(150);
            e.Property(x => x.GpsPoint).HasColumnType("geometry (point, 4326)");
            e.Property(x => x.SensorsJson).HasColumnType("text");
            e.Property(x => x.Tier).HasMaxLength(20);
            e.Property(x => x.TaskId).HasMaxLength(50);
            e.Property(x => x.MachineId).HasMaxLength(100);
            e.Property(x => x.CreatedBy).HasMaxLength(200);
            e.Property(x => x.UpdatedBy).HasMaxLength(200);
            e.Property(x => x.CompletedBy).HasMaxLength(200);
            e.Property(x => x.IsGateOut).HasDefaultValue(false);
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.SourceEventId }).IsUnique();
            e.HasIndex(x => x.TaskId);
            e.HasIndex(x => x.MachineId);
            e.HasIndex(x => x.CreatedByUserId);
            e.HasMany(x => x.Images).WithOne().HasForeignKey(x => x.YardEventId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<YardEventImage>(e =>
        {
            e.ToTable("yard_event_images");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
        });

        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable("outbox_messages");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ProcessedAt);
        });

        modelBuilder.Entity<YardTask>(e =>
        {
            e.ToTable("yard_tasks");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(50);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.Sla).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.ContainerNo).HasMaxLength(20).IsRequired();
            e.Property(x => x.Source).HasMaxLength(100).IsRequired();
            e.Property(x => x.Destination).HasMaxLength(100).IsRequired();
            e.Property(x => x.EquipmentId).HasMaxLength(50);
            e.Property(x => x.OperatorId).HasMaxLength(50);
            e.Property(x => x.OperatorName).HasMaxLength(150);
            e.Property(x => x.CreatedBy).HasMaxLength(150);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.Property(x => x.ContainerSize).HasMaxLength(20);
            e.Property(x => x.ContainerType).HasMaxLength(50);
            e.Property(x => x.IsoCode).HasMaxLength(20);
            e.Property(x => x.Cycle).HasMaxLength(50);
            e.Property(x => x.GroupId).HasMaxLength(50);
            e.Property(x => x.OverrideReason).HasMaxLength(200);
            e.Property(x => x.CompletedAt);
            e.Property(x => x.StatusHistoryJson);
            e.Property(x => x.PlannedStartTime);
            e.Property(x => x.CustomerReference).HasMaxLength(150);
            e.Property(x => x.MovementCategory).HasMaxLength(100);
            e.Property(x => x.SpecialHandling).HasMaxLength(100);

            e.HasIndex(x => new { x.ClientId, x.SiteId });
            e.HasIndex(x => x.ContainerNo);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.GroupId);
            e.HasIndex(x => x.Due);

            e.HasMany(x => x.Steps).WithOne().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Validations).WithOne().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<YardTaskStep>(e =>
        {
            e.ToTable("yard_task_steps");
            e.HasKey(x => x.Id);
            e.Property(x => x.TaskId).HasMaxLength(50).IsRequired();
            e.Property(x => x.Label).HasMaxLength(250).IsRequired();
            e.Property(x => x.State).HasConversion<string>().HasMaxLength(50);
            e.HasIndex(x => new { x.TaskId, x.No });
        });

        modelBuilder.Entity<YardTaskValidation>(e =>
        {
            e.ToTable("yard_task_validations");
            e.HasKey(x => x.Id);
            e.Property(x => x.TaskId).HasMaxLength(50).IsRequired();
            e.Property(x => x.Code).HasMaxLength(100).IsRequired();
            e.Property(x => x.Label).HasMaxLength(250).IsRequired();
            e.HasIndex(x => new { x.TaskId, x.Code });
        });

        modelBuilder.Entity<YardEquipment>(e =>
        {
            e.ToTable("yard_equipment");
            e.HasKey(x => x.Id);
            e.Property(x => x.EquipmentId).HasMaxLength(50).IsRequired();
            e.Property(x => x.Type).HasMaxLength(50).IsRequired();
            e.Property(x => x.MakeModel).HasMaxLength(150);
            e.Property(x => x.Status).HasMaxLength(50).IsRequired();
            e.Property(x => x.SerialNumber).HasMaxLength(100);
            e.Property(x => x.AssignedOperator).HasMaxLength(100);
            e.Property(x => x.CurrentLocation).HasColumnName("current_location").HasMaxLength(100);
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.EquipmentId }).IsUnique();
        });

        modelBuilder.Entity<YardEquipmentDevice>(e =>
        {
            e.ToTable("yard_equipment_devices");
            e.HasKey(x => x.Id);
            e.Property(x => x.EquipmentId).HasMaxLength(50).IsRequired();
            e.Property(x => x.EdgeDeviceId).HasMaxLength(100);
            e.Property(x => x.ConnectivityStatus).HasMaxLength(30).IsRequired();
            e.HasIndex(x => x.EquipmentPk).IsUnique();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.EquipmentId }).IsUnique();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.EdgeDeviceId });
            e.HasOne<YardEquipment>()
                .WithMany()
                .HasForeignKey(x => x.EquipmentPk)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<YardEquipmentSensor>(e =>
        {
            e.ToTable("yard_equipment_sensors");
            e.HasKey(x => x.Id);
            e.Property(x => x.EquipmentId).HasMaxLength(50).IsRequired();
            e.Property(x => x.SensorId).HasMaxLength(100).IsRequired();
            e.Property(x => x.SensorType).HasMaxLength(60).IsRequired();
            e.Property(x => x.SensorName).HasMaxLength(150).IsRequired();
            e.Property(x => x.IpOrAddress).HasMaxLength(100);
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
            e.Property(x => x.StatusReason).HasMaxLength(250);
            e.Property(x => x.MetricsJson).HasColumnType("text");
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.EquipmentId, x.SensorId }).IsUnique();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.EquipmentId });
            e.HasOne<YardEquipment>()
                .WithMany()
                .HasForeignKey(x => x.EquipmentPk)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<YardEquipmentSensorEvent>(e =>
        {
            e.ToTable("yard_equipment_sensor_events");
            e.HasKey(x => x.Id);
            e.Property(x => x.EventId).HasMaxLength(100).IsRequired();
            e.Property(x => x.EquipmentId).HasMaxLength(50).IsRequired();
            e.Property(x => x.DeviceId).HasMaxLength(100).IsRequired();
            e.Property(x => x.SensorsJson).HasColumnType("text").IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.EventId }).IsUnique();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.EquipmentId, x.EventTimestamp });
        });

        modelBuilder.Entity<YardOperator>(e =>
        {
            e.ToTable("yard_operators");
            e.HasKey(x => x.Id);
            e.Property(x => x.OperatorId).HasMaxLength(50).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Status).HasMaxLength(50).IsRequired();
            e.Property(x => x.Role).HasMaxLength(50).IsRequired();
            e.HasIndex(x => new { x.ClientId, x.OperatorId });
        });

        modelBuilder.Entity<TaskApproval>(e =>
        {
            e.ToTable("task_approvals");
            e.HasKey(x => x.Id);
            e.Property(x => x.ContainerNo).HasMaxLength(20).IsRequired();
            e.Property(x => x.FromSlot).HasMaxLength(100).IsRequired();
            e.Property(x => x.ToSlot).HasMaxLength(100).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(200).IsRequired();
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.RequestedBy).HasMaxLength(150).IsRequired();
            e.Property(x => x.DecidedBy).HasMaxLength(150);
            e.Property(x => x.RejectionReason).HasMaxLength(200);
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.Status });
        });

        modelBuilder.Entity<RehandleSettings>(e =>
        {
            e.ToTable("rehandle_settings");
            e.HasKey(x => x.Id);
            e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(50);
            e.Property(x => x.TempArea).HasMaxLength(50).IsRequired();
            e.Property(x => x.WeightsJson).HasMaxLength(1000).IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId }).IsUnique();
        });

        modelBuilder.Entity<TaskAuditLog>(e =>
        {
            e.ToTable("task_audit_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.TaskId).HasMaxLength(50);
            e.Property(x => x.Entity).HasMaxLength(50).IsRequired();
            e.Property(x => x.Action).HasMaxLength(50).IsRequired();
            e.Property(x => x.Details).HasMaxLength(1000).IsRequired();
            e.Property(x => x.PerformedBy).HasMaxLength(150).IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.TaskId });
            e.HasIndex(x => x.Entity);
            e.HasIndex(x => x.PerformedAt);
        });

        modelBuilder.Entity<YardTaskBulkUpload>(e =>
        {
            e.ToTable("yard_task_bulk_uploads");
            e.HasKey(x => x.Id);
            e.Property(x => x.FileName).HasMaxLength(255).IsRequired();
            e.Property(x => x.FileContent).HasColumnType("text");
            e.Property(x => x.UploadedBy).HasMaxLength(150).IsRequired();
            e.Property(x => x.CreatedTasksJson).HasColumnType("text").IsRequired();
            e.Property(x => x.RejectedRowsJson).HasColumnType("text").IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.UploadedAt });
        });

        modelBuilder.Entity<ContainerHoldRecord>(e =>
        {
            e.ToTable("container_holds");
            e.HasKey(x => x.Id);
            e.Property(x => x.ContainerNo).HasMaxLength(20).IsRequired();
            e.Property(x => x.Type).HasMaxLength(100).IsRequired();
            e.Property(x => x.Reason).HasMaxLength(250).IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo });
        });

        modelBuilder.Entity<TaskRule>(e =>
        {
            e.ToTable("task_rules");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(50).IsRequired();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Category).HasMaxLength(100).IsRequired();
            e.Property(x => x.Priority).HasMaxLength(50).IsRequired();
            e.Property(x => x.Icon).HasMaxLength(50);
            e.Property(x => x.Tone).HasMaxLength(50);
            e.Property(x => x.BayName).HasMaxLength(100);
            e.Property(x => x.ParkingLocationName).HasMaxLength(200);
            e.Property(x => x.ParkingLocationsJson);
            e.Property(x => x.ParkingLocationsByBlockJson);
            e.HasIndex(x => new { x.ClientId, x.SiteId });
            e.HasIndex(x => new { x.SiteId, x.Name });
        });

        modelBuilder.Entity<UserTaskDisplaySettings>(e =>
        {
            e.ToTable("user_task_display_settings");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.UserId }).IsUnique();
        });

        modelBuilder.Entity<UserDisplaySettings>(e =>
        {
            e.ToTable("user_display_settings");
            e.HasKey(x => x.Id);
            e.Property(x => x.UserId).HasMaxLength(150).IsRequired();
            e.Property(x => x.Module).HasMaxLength(50).IsRequired();
            e.Property(x => x.SettingsJson).IsRequired();
            e.HasIndex(x => new { x.UserId, x.Module }).IsUnique();
        });

        modelBuilder.Entity<Geofence>(e =>
        {
            e.ToTable("geofences");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.LocationType).HasMaxLength(50);
            e.Property(x => x.ParentName).HasMaxLength(100);
            e.Property(x => x.CircleCenter).HasMaxLength(100);
            e.Property(x => x.Latitude1).HasColumnName("latitude_1");
            e.Property(x => x.Longitude1).HasColumnName("longitude_1");
            e.Property(x => x.Latitude2).HasColumnName("latitude_2");
            e.Property(x => x.Longitude2).HasColumnName("longitude_2");
            e.Property(x => x.Latitude3).HasColumnName("latitude_3");
            e.Property(x => x.Longitude3).HasColumnName("longitude_3");
            e.Property(x => x.Latitude4).HasColumnName("latitude_4");
            e.Property(x => x.Longitude4).HasColumnName("longitude_4");
            e.Property(x => x.CenterLatitude).HasColumnName("center_latitude");
            e.Property(x => x.CenterLongitude).HasColumnName("center_longitude");
            e.Property(x => x.CircleRadius).HasColumnName("circle_radius");
            e.Property(x => x.CircleCenter).HasColumnName("circle_center");
            e.Property(x => x.Boundary).HasColumnType("geometry (polygon, 4326)");
            e.Property(x => x.Center).HasColumnType("geometry (point, 4326)");
            e.HasIndex(x => new { x.ClientId, x.SiteId });
            e.HasIndex(x => x.Name);
        });

        modelBuilder.Entity<ZoneCategory>(e =>
        {
            e.ToTable("zone_categories");
            e.HasKey(x => x.Id);
            e.Property(x => x.CategoryCode).HasMaxLength(20).IsRequired();
            e.Property(x => x.CategoryName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.ColorHex).HasMaxLength(7);
            e.Property(x => x.Priority).HasMaxLength(20).HasDefaultValue("Normal").IsRequired();
            e.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("Active").IsRequired();
            e.Property(x => x.CreatedBy).HasMaxLength(150).HasDefaultValue(string.Empty).IsRequired();
            e.Property(x => x.UpdatedBy).HasMaxLength(150).HasDefaultValue(string.Empty).IsRequired();
            e.HasIndex(x => x.SiteId);
        });

        modelBuilder.Entity<Zone>(e =>
        {
            e.ToTable("zones");
            e.HasKey(x => x.Id);
            e.Property(x => x.ZoneId).HasMaxLength(20).IsRequired();
            e.Property(x => x.ZoneName).HasMaxLength(100).IsRequired();
            e.Property(x => x.ColorHex).HasMaxLength(7);
            e.Property(x => x.Blocks).HasColumnType("text[]").IsRequired();
            e.Property(x => x.Stacks).HasColumnType("integer[]").IsRequired();
            e.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("Active").IsRequired();
            e.Property(x => x.CreatedBy).HasMaxLength(150).HasDefaultValue(string.Empty).IsRequired();
            e.Property(x => x.UpdatedBy).HasMaxLength(150).HasDefaultValue(string.Empty).IsRequired();
            e.HasOne(x => x.Category)
                .WithMany(c => c.Zones)
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.SiteId, x.CategoryId });
        });

        modelBuilder.Entity<OperatorShift>(e =>
        {
            e.ToTable("operator_shifts");
            e.HasKey(x => x.Id);
            e.Property(x => x.UserId).HasMaxLength(150).IsRequired();
            e.Property(x => x.OperatorId).HasMaxLength(100);
            e.Property(x => x.OperatorName).HasMaxLength(150);
            e.Property(x => x.ShiftDate).HasMaxLength(20).IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.UserId, x.ShiftDate });
            e.HasMany(x => x.Breaks)
                .WithOne()
                .HasForeignKey(x => x.ShiftId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OperatorShiftBreak>(e =>
        {
            e.ToTable("operator_shift_breaks");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ShiftId);
        });

        modelBuilder.Entity<TaskIdempotencyRecord>(e =>
        {
            e.ToTable("task_idempotency_records");
            e.HasKey(x => x.Id);
            e.Property(x => x.TaskId).HasMaxLength(50).IsRequired();
            e.Property(x => x.Operation).HasMaxLength(30).IsRequired();
            e.Property(x => x.IdempotencyKey).HasMaxLength(150).IsRequired();
            e.Property(x => x.ResponseJson).HasColumnType("text").IsRequired();
            e.HasIndex(x => new { x.ClientId, x.SiteId, x.TaskId, x.Operation, x.IdempotencyKey }).IsUnique();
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
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < input.Length; i++)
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
