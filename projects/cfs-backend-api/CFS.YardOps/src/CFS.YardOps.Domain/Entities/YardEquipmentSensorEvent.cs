namespace CFS.YardOps.Domain.Entities;

/// <summary>
/// Idempotent status-transition event history ingested from yard equipment edge devices.
/// Mirrors Gate DeviceEventRecord: stored on initial report and whenever sensor status changes.
/// </summary>
public sealed class YardEquipmentSensorEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public string EventId { get; set; } = string.Empty;
    public string EquipmentId { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;

    public int TotalSensors { get; set; }
    public int SensorsOn { get; set; }
    public int SensorsOff { get; set; }
    public string SensorsJson { get; set; } = "[]";

    public DateTimeOffset EventTimestamp { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}
