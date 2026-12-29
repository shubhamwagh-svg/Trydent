using MediatR;

namespace CFS.YardOps.Application.YardEvents;

public sealed record ContainerInput(
    string ContainerNumber,
    double ContainerNumberConfidence,
    string Size
);

public sealed record EventInput(
    string EventStatus,
    DateTimeOffset EventTimestamp
);

public sealed record GpsInput(
    double Latitude,
    double Longitude,
    double? Altitude,
    double? AccuracyMeters,
    string? FixType,
    int? Satellites,
    double? Hdop,
    DateTimeOffset? Timestamp
);

public sealed record SensorInput(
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

public sealed record ImageInput(
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt,
    string Image
);

public sealed record CreateYardEventCommand(
    string? VisitId,
    string? EventType,
    string? DeviceId,
    DateTimeOffset? CapturedAt,
    ContainerInput? Container,
    EventInput? Event,
    GpsInput? Gps,
    SensorInput? Sensor,
    IReadOnlyList<ImageInput>? Images,
    IReadOnlyList<SensorInput>? Sensors = null,
    string? Tier = null,
    string? MachineId = null,
    Guid? Id = null,
    string? SourceEventId = null,
    string? TaskId = null
) : IRequest<YardEventResult>;

public sealed record YardEventResult(
    Guid EventId,
    string SourceEventId,
    string ContainerNumber,
    string EventStatus,
    string? ParkingSpot,
    string? Tier,
    string? Position,
    string Status,
    DateTimeOffset ProcessedAt,
    string? MachineId = null,
    Guid? CreatedByUserId = null,
    string? CreatedBy = null,
    Guid? UpdatedByUserId = null,
    string? UpdatedBy = null,
    string? CompletedBy = null,
    string? TaskId = null
);
