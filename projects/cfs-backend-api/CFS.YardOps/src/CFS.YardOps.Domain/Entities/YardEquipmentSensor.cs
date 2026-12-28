namespace CFS.YardOps.Domain.Entities;

/// <summary>
/// Registered hardware sensor or edge component attached to a registered yard equipment unit.
/// Tracks the latest live connectivity/health snapshot and last heartbeat per sensor.
/// </summary>
public sealed class YardEquipmentSensor
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public Guid EquipmentPk { get; set; }
    public string EquipmentId { get; set; } = string.Empty;

    public string SensorId { get; set; } = string.Empty;
    public string SensorType { get; set; } = string.Empty;
    public string SensorName { get; set; } = string.Empty;
    public string? IpOrAddress { get; set; }

    public bool Enabled { get; set; } = true;
    public bool IsCritical { get; set; }
    public string Status { get; set; } = "UNKNOWN"; // ONLINE, OFFLINE, FAULT, DISABLED, UNKNOWN
    public string? StatusReason { get; set; }
    public string? MetricsJson { get; set; }

    public DateTimeOffset? LastSuccessfulCheck { get; set; }
    public DateTimeOffset? LastStatusChangeAt { get; set; }
    public DateTimeOffset? LastHeartbeatAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
