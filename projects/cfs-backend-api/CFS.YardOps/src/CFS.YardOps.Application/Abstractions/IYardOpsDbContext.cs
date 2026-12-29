using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Abstractions;

public interface IYardOpsDbContext
{
    DbSet<ParkingSpot> ParkingSpots { get; }
    DbSet<ContainerPlacement> ContainerPlacements { get; }
    DbSet<PlacementCell> PlacementCells { get; }
    DbSet<YardEvent> YardEvents { get; }
    DbSet<YardEventImage> YardEventImages { get; }
    DbSet<OutboxMessage> OutboxMessages { get; }

    DbSet<YardTask> Tasks { get; }
    DbSet<YardTaskStep> TaskSteps { get; }
    DbSet<YardTaskValidation> TaskValidations { get; }
    DbSet<YardEquipment> Equipment { get; }
    DbSet<YardEquipmentDevice> EquipmentDevices { get; }
    DbSet<YardEquipmentSensor> EquipmentSensors { get; }
    DbSet<YardEquipmentSensorEvent> EquipmentSensorEvents { get; }
    DbSet<YardOperator> Operators { get; }
    DbSet<TaskApproval> Approvals { get; }
    DbSet<RehandleSettings> RehandleSettings { get; }
    DbSet<TaskAuditLog> AuditLogs { get; }
    DbSet<YardTaskBulkUpload> TaskBulkUploads { get; }
    DbSet<ContainerHoldRecord> ContainerHolds { get; }
    DbSet<TaskRule> TaskRules { get; }
    DbSet<UserTaskDisplaySettings> UserDisplaySettings { get; }
    DbSet<UserDisplaySettings> DisplaySettings { get; }
    DbSet<Geofence> Geofences { get; }
    DbSet<ZoneCategory> ZoneCategories { get; }
    DbSet<Zone> Zones { get; }
    DbSet<OperatorShift> OperatorShifts { get; }
    DbSet<OperatorShiftBreak> OperatorShiftBreaks { get; }
    DbSet<TaskIdempotencyRecord> TaskIdempotencyRecords { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
