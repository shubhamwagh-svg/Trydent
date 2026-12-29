namespace CFS.YardOps.Application.YardEvents;

public sealed record YardEventGpsDto(
    double Latitude,
    double Longitude,
    double? Altitude = null,
    double? AccuracyMeters = null,
    string? FixType = null,
    int? Satellites = null,
    double? Hdop = null,
    DateTimeOffset? Timestamp = null
);

public sealed record YardEventDto(
    Guid Id,
    string SourceEventId,
    string VisitId,
    string EventType,
    string EventStatus,
    string DeviceId,
    DateTimeOffset CapturedAt,
    DateTimeOffset EventTimestamp,
    string ContainerNumber,
    double ContainerConfidence,
    string ContainerSize,
    double Latitude,
    double Longitude,
    double? Altitude,
    double? AccuracyMeters,
    string? FixType,
    int? Satellites,
    double? Hdop,
    DateTimeOffset? GpsTimestamp,
    string? SensorType,
    string? SensorId,
    double? DistanceMm,
    bool? PickupDetected,
    bool? DropDetected,
    DateTimeOffset? SensorTimestamp,
    Guid? ParkingSpotId,
    string? ParkingSpotName,
    Guid? PlacementId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<YardEventImageDto> Images,
    IReadOnlyList<YardEventSensorDto>? Sensors = null,
    YardEventGpsDto? Gps = null,
    string? Tier = null,
    bool IsGateOut = false,
    string? MachineId = null,
    Guid? CreatedByUserId = null,
    string? CreatedBy = null,
    Guid? UpdatedByUserId = null,
    string? UpdatedBy = null,
    DateTimeOffset? UpdatedAt = null,
    string? CompletedBy = null,
    string? TaskId = null
)
{
    public YardEventGpsDto Gps { get; init; } = Gps ?? new(Latitude, Longitude, Altitude, AccuracyMeters, FixType, Satellites, Hdop, GpsTimestamp);
}

public sealed record YardEventSensorDto(
    string? SensorType,
    string? SensorId,
    double? DistanceMm,
    bool? PickupDetected,
    bool? DropDetected,
    DateTimeOffset? Timestamp,
    double? Pitch = null,
    double? Roll = null,
    double? TiltAngle = null,
    double? Value = null,
    string? Unit = null,
    Dictionary<string, object>? Data = null
);
