using CFS.YardOps.Domain.Enums;
using NetTopologySuite.Geometries;

namespace CFS.YardOps.Domain.Entities;

public sealed class YardEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string SourceEventId { get; set; } = string.Empty;
    public string VisitId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public YardEventStatus EventStatus { get; set; }
    public string DeviceId { get; set; } = string.Empty;
    public DateTimeOffset CapturedAt { get; set; }
    public DateTimeOffset EventTimestamp { get; set; }
    public string ContainerNumber { get; set; } = string.Empty;
    public double ContainerConfidence { get; set; }
    public ContainerSize ContainerSize { get; set; }
    public Point GpsPoint { get; set; } = null!;
    public double? Altitude { get; set; }
    public double? AccuracyMeters { get; set; }
    public string? FixType { get; set; }
    public int? Satellites { get; set; }
    public double? Hdop { get; set; }
    public DateTimeOffset? GpsTimestamp { get; set; }
    public string? SensorType { get; set; }
    public string? SensorId { get; set; }
    public double? DistanceMm { get; set; }
    public bool? PickupDetected { get; set; }
    public bool? DropDetected { get; set; }
    public DateTimeOffset? SensorTimestamp { get; set; }
    public string? SensorsJson { get; set; }
    public Guid? ParkingSpotId { get; set; }
    public string? ParkingSpotName { get; set; }
    public string? Tier { get; set; }
    public Guid? PlacementId { get; set; }
    public string? TaskId { get; set; }
    public string? MachineId { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public string? CreatedBy { get; set; }
    public Guid? UpdatedByUserId { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? CompletedBy { get; set; }
    public bool IsGateOut { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<YardEventImage> Images { get; set; } = [];
}
