using CFS.Alerts.Domain.Enums;

namespace CFS.Alerts.Domain.Entities;

/// <summary>
/// Live status of every monitored gate camera, stacker edge box/GPS/camera/sensor, CCTV, and network link.
/// Matches PDF page 12 backend fields exactly.
/// </summary>
public sealed class DeviceStatusRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DeviceType Type { get; set; }
    public string GateOrEquipment { get; set; } = string.Empty;
    public DeviceStatus Status { get; set; } = DeviceStatus.Online;
    public DeviceHealth Health { get; set; } = DeviceHealth.Good;

    /// <summary>JSON telemetry reading (FPS, CPU, memory, disk, temp, GPS accuracy, storage retention days, etc.).</summary>
    public string? ReadingJson { get; set; }

    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset StatusChangedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? Reason { get; set; }
    public string? ChangedBy { get; set; }

    // Maintenance window tracking
    public DateTimeOffset? MaintenanceStartedAt { get; set; }
    public DateTimeOffset? MaintenanceEndsAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Full status-change history for every device with start time, end time, and total downtime.
/// </summary>
public sealed class DeviceStatusHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public DeviceStatus PreviousStatus { get; set; }
    public DeviceStatus NewStatus { get; set; }
    public DeviceHealth Health { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; set; }
    public long? TotalDowntimeSeconds { get; set; }
    public string? Reason { get; set; }
    public string? ChangedBy { get; set; }
}

/// <summary>
/// Auditable log of every Portal, Email, and SMS dispatch attempt for an alert.
/// </summary>
public sealed class NotificationDispatchLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AlertId { get; set; }
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string Channel { get; set; } = "portal"; // portal, email, sms
    public string Recipient { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Status { get; set; } = "SENT"; // SENT, SKIPPED, FAILED
    public string? ErrorMessage { get; set; }
    public DateTimeOffset DispatchedAt { get; set; } = DateTimeOffset.UtcNow;
}
