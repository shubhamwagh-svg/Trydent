using CFS.YardOps.Application.Common;

namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record EquipmentDto(
    string EquipmentId,
    string Type,
    string MakeModel,
    string Status,
    string? SerialNumber,
    string? AssignedOperator,
    string? CurrentLocation = null,
    bool? IsActive = null,
    string? EdgeDeviceId = null,
    string? ConnectivityStatus = null,
    DateTimeOffset? LastHeartbeatAt = null,
    int? HeartbeatTimeoutSeconds = null,
    int? TotalSensors = null,
    int? SensorsOnline = null,
    int? SensorsOffline = null);

public sealed record EquipmentPagedResponse(
    IReadOnlyList<EquipmentDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record OperatorDto(
    string Id,
    string Name,
    string Status,
    string Role = "Operator");

public sealed record YardSlotDto(
    string Slot,
    string Block,
    string Row,
    string Tier,
    bool IsAvailable,
    string? Name = null,
    string? Bay = null,
    IReadOnlyList<PolygonPointDto>? Polygon = null,
    bool Occupied = false,
    string? ContainerNo = null,
    string? AllottedRuleId = null,
    int? TierNo = null,
    string? TierCode = null)
{
    public YardSlotDto(
        string Slot,
        string Block,
        string Row,
        int Tier,
        bool IsAvailable,
        string? Name = null,
        string? Bay = null,
        IReadOnlyList<PolygonPointDto>? Polygon = null,
        bool Occupied = false,
        string? ContainerNo = null,
        string? AllottedRuleId = null)
        : this(
            Slot,
            Block,
            Row,
            ParkingTierRules.FormatTier(Tier),
            IsAvailable,
            Name,
            Bay,
            Polygon,
            Occupied,
            ContainerNo,
            AllottedRuleId,
            Tier,
            ParkingTierRules.FormatTier(Tier))
    {
    }
}

public sealed record TempAreaDto(
    string Id,
    string Name,
    string Block,
    int Capacity,
    int Occupied);

public sealed record SiteDto(
    string SiteId,
    string Name,
    string Code);

public sealed record CreateManualMoveRequest(
    string ContainerNo,
    string? From,
    string To,
    string? Reason,
    string? Notes = null,
    string? EquipmentId = null,
    string? OperatorId = null,
    string? Operator = null);

public sealed record ManualMoveResponse(
    string TaskId,
    DateTimeOffset MovedAt,
    string ContainerNo,
    string From,
    string To,
    Guid? YardEventId = null,
    Guid? PlacementId = null);

public sealed record OperatorProfileDto(
    string Id,
    string Name,
    string? Badge,
    string? EquipmentId,
    string? EquipmentName,
    string? Zone,
    string ShiftStart,
    string ShiftEnd,
    int? BatteryPercent = null);

public sealed record OperatorShiftBreakDto(
    DateTimeOffset StartAt,
    DateTimeOffset? EndAt);

public sealed record OperatorShiftDto(
    DateTimeOffset? StartedAt,
    DateTimeOffset? EndedAt,
    IReadOnlyList<OperatorShiftBreakDto> Breaks,
    int TotalBreakMinutes);

public sealed record YardOccupancyItemDto(
    string Slot,
    string Block,
    string Row,
    int Bay,
    int Tier,
    string ContainerNo,
    string Size,
    double Lat,
    double Lng,
    DateTimeOffset DroppedAt);

public sealed record OperatorMoveDto(
    DateTimeOffset At,
    string ContainerNo,
    string Action,
    string Slot,
    string? TaskId);

public sealed record OperatorSessionDto(
    string Name,
    string? Badge,
    string? Equipment,
    bool Online,
    string? Location,
    int TasksDone,
    int TasksTotal,
    int? BatteryPercent = null);

public sealed record OperatorTaskCountsDto(
    int All,
    int Assigned,
    int Unassigned,
    int Completed,
    int Review,
    int Alerts = 0);



