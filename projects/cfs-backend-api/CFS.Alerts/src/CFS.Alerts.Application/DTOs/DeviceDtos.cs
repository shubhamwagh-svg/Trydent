namespace CFS.Alerts.Application.DTOs;

public sealed record DeviceStatusDto(
    string DeviceId,
    string Name,
    string Type,
    string GateOrEquipment,
    string Status,
    string Health,
    string? Reading,
    DateTimeOffset LastSeenAt,
    DateTimeOffset StatusChangedAt,
    string? Reason,
    string? ChangedBy,
    DateTimeOffset? MaintenanceEndsAt);

public sealed record DeviceStatusHistoryDto(
    Guid Id,
    string DeviceId,
    string PreviousStatus,
    string NewStatus,
    string Health,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    long? TotalDowntimeSeconds,
    string? Reason,
    string? ChangedBy);

public sealed record DeviceStatusChangedEventDto(
    Guid ClientId,
    Guid SiteId,
    DeviceStatusDto Device,
    string PreviousStatus,
    long? TotalDowntimeSeconds);

public sealed record SiteDeviceStatusHistoryReportDto(
    Guid Id,
    DateTimeOffset At,
    string DeviceId,
    string DeviceName,
    string Type,
    string Status,
    string PreviousStatus,
    string? Detail,
    DateTimeOffset? EndedAt,
    long? TotalDowntimeSeconds,
    string? ChangedBy);
