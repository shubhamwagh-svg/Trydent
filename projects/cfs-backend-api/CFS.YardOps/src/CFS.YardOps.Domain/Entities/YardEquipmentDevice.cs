namespace CFS.YardOps.Domain.Entities;

/// <summary>
/// Edge device binding and live connectivity state for a registered yard equipment unit.
/// Stored separately from <see cref="YardEquipment"/> to keep existing Equipment Master schema compatible.
/// </summary>
public sealed class YardEquipmentDevice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public Guid EquipmentPk { get; set; }
    public string EquipmentId { get; set; } = string.Empty;

    public string? EdgeDeviceId { get; set; }
    public bool IsActive { get; set; } = true;
    public string ConnectivityStatus { get; set; } = "UNKNOWN"; // ONLINE, DEGRADED, OFFLINE, UNKNOWN
    public DateTimeOffset? LastHeartbeatAt { get; set; }
    public int HeartbeatTimeoutSeconds { get; set; } = 120;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
