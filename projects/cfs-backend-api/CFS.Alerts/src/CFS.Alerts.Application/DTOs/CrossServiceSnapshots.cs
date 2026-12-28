namespace CFS.Alerts.Application.DTOs;

public sealed record TenantSiteScope(Guid ClientId, Guid SiteId);

public sealed record ServiceProbeResult(
    string ServiceName,
    bool IsHealthy,
    string? ErrorMessage = null);

// ---------------- CFS.Gate Snapshots ----------------
public sealed record GateVisitSnapshot(
    Guid VisitId,
    string VisitNumber,
    string ContainerNumber,
    double? ContainerConfidence,
    string TruckNumber,
    double? TruckConfidence,
    string Source,
    string? GatePassNo,
    string? DocsStatus,
    string? ReviewStatus,
    string? SealNo,
    string? TaskId,
    DateTimeOffset? ArrivedAt,
    DateTimeOffset? DepartedAt,
    DateTimeOffset CreatedAt,
    bool DamageFlag,
    bool OnHold,
    string? TrailerNumber);

public sealed record GateEventSnapshot(
    Guid EventId,
    Guid VisitId,
    string VisitNumber,
    string EventType, // GATE_IN | GATE_OUT
    string DeviceId,
    DateTimeOffset CapturedAt,
    DateTimeOffset ReceivedAt,
    Guid? CreatedByUserId,
    string DetectedContainerNumber,
    double? DetectedContainerConfidence,
    string DetectedTruckNumber,
    double? DetectedTruckConfidence,
    IReadOnlyList<string> ImageUrls);

public sealed record GatePassSnapshot(
    Guid Id,
    string GatePassNumber,
    string ContainerNumber,
    string GateType,
    string Status,
    DateTimeOffset CreatedAt);

public sealed record GateInventoryContainerSnapshot(
    Guid Id,
    string ContainerNo,
    string CurrentLocation,
    string YardStatus,
    string? Block,
    string? Bay,
    string? Row,
    string? Tier,
    string? Zone,
    string? SealNo,
    string? CustomerName,
    bool DamageFlag,
    bool Hazardous,
    DateTimeOffset? GateInAt,
    DateTimeOffset? GateOutAt,
    DateTimeOffset CreatedAt);

public sealed record GateHoldSnapshot(
    Guid Id,
    string ContainerNo,
    string Ref,
    string Type,
    string Reason,
    string Status, // Active | Released
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string? ReleasedBy,
    DateTimeOffset? ReleasedAt);

public sealed record GateCustomsSnapshot(
    string ContainerNo,
    string CustomsStatus,
    string? BillOfEntry);

public sealed record GateInventoryMoveSnapshot(
    Guid Id,
    string ContainerNo,
    string JobId,
    string? FromBlock,
    string ToBlock,
    string? Reason,
    string? Operator,
    string? Equipment,
    DateTimeOffset MovedAt);

public sealed record GateAuditSnapshot(
    Guid Id,
    string ContainerNo,
    DateTimeOffset At,
    string Actor,
    string Action,
    string Text,
    string? PreviousContainerNo,
    string? Reason);

public sealed record GateDocumentSnapshot(
    string ContainerNo,
    string Type,
    DateTimeOffset UploadedAt);

public sealed record GateDeviceTelemetrySnapshot(
    string DeviceId,
    string Location,
    int TotalCameras,
    int CamerasOn,
    int CamerasOff,
    string CamerasJson,
    DateTimeOffset Timestamp,
    DateTimeOffset ReceivedAt,
    string? EventId = null);

public sealed record GateEvaluationSnapshot(
    IReadOnlyList<GateVisitSnapshot> Visits,
    IReadOnlyList<GateEventSnapshot> Events,
    IReadOnlyList<GatePassSnapshot> GatePasses,
    IReadOnlyList<GateInventoryContainerSnapshot> InventoryContainers,
    IReadOnlyList<GateHoldSnapshot> Holds,
    IReadOnlyList<GateCustomsSnapshot> Customs,
    IReadOnlyList<GateInventoryMoveSnapshot> InventoryMoves,
    IReadOnlyList<GateAuditSnapshot> InventoryAudits,
    IReadOnlyList<GateDocumentSnapshot> Documents,
    IReadOnlyList<GateDeviceTelemetrySnapshot> DeviceTelemetry,
    IReadOnlyList<string> RegisteredGateDevices);

// ---------------- CFS.YardOps Snapshots ----------------
public sealed record YardTaskSnapshot(
    string Id,
    string Type,
    string Priority,
    string Status,
    string ContainerNo,
    string Source,
    string Destination,
    string? EquipmentId,
    string? OperatorId,
    string? OperatorName,
    DateTimeOffset? Due,
    string Sla,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    string? OverrideReason,
    string? GroupId,
    string? Notes);

public sealed record YardEventSnapshot(
    Guid Id,
    string VisitId,
    string EventType,
    int EventStatus, // 1 = Pick, 2 = Drop
    string DeviceId,
    DateTimeOffset CapturedAt,
    DateTimeOffset EventTimestamp,
    DateTimeOffset CreatedAt,
    string ContainerNumber,
    double ContainerConfidence,
    double? AccuracyMeters,
    string? FixType,
    double? Hdop,
    double? DistanceMm,
    string? SensorType,
    string? SensorId,
    Guid? ParkingSpotId,
    string? ParkingSpotName,
    string? Tier,
    string? TaskId,
    bool IsGateOut,
    double? Latitude,
    double? Longitude,
    IReadOnlyList<string> ImageUrls);

public sealed record YardPlacementSnapshot(
    Guid Id,
    string ContainerNumber,
    string Bay,
    string RowCode,
    int LogicalStack,
    int Tier,
    string ParkingLocation,
    DateTimeOffset PlacedAt);

public sealed record YardTaskApprovalSnapshot(
    Guid Id,
    string? TaskId,
    string ContainerNo,
    string FromSlot,
    string ToSlot,
    string Reason,
    string Status,
    string RequestedBy,
    DateTimeOffset CreatedAt,
    string? DecidedBy);

public sealed record YardTaskAuditSnapshot(
    Guid Id,
    string? TaskId,
    string Entity,
    string Action,
    string Details,
    string PerformedBy,
    DateTimeOffset PerformedAt);

public sealed record YardZoneSnapshot(
    string ZoneId,
    string ZoneName,
    string CategoryCode,
    string CategoryName,
    IReadOnlyList<string> Blocks);

public sealed record YardHoldSnapshot(
    Guid Id,
    string ContainerNo,
    string Type,
    string Reason,
    bool IsActive,
    DateTimeOffset Since);

public sealed record YardOpsEvaluationSnapshot(
    IReadOnlyList<YardTaskSnapshot> Tasks,
    IReadOnlyList<YardEventSnapshot> YardEvents,
    IReadOnlyList<YardPlacementSnapshot> ActivePlacements,
    IReadOnlyList<YardTaskApprovalSnapshot> Approvals,
    IReadOnlyList<YardTaskAuditSnapshot> TaskAudits,
    IReadOnlyList<YardZoneSnapshot> Zones,
    IReadOnlyList<YardHoldSnapshot> YardHolds,
    IReadOnlyList<string> ActiveEquipmentIds);

// ---------------- CFS.Admin Snapshots ----------------
public sealed record AdminAuditLogSnapshot(
    long Id,
    Guid? ActorUserId,
    string Action,
    string EntityType,
    string? EntityId,
    Guid? ClientId,
    Guid? SiteId,
    string? Detail,
    DateTimeOffset Timestamp);

public sealed record AdminUserLockoutSnapshot(
    Guid UserId,
    string UserName,
    string? Email,
    int FailedLoginCount,
    DateTimeOffset? LockoutEnd);

public sealed record AdminEvaluationSnapshot(
    IReadOnlyList<AdminAuditLogSnapshot> AuditLogs,
    IReadOnlyList<AdminUserLockoutSnapshot> UsersWithFailures);
