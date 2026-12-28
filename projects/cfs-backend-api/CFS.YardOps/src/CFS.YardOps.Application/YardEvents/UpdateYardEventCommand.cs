using MediatR;

namespace CFS.YardOps.Application.YardEvents;

public sealed record UpdateYardEventCommand(
    Guid? Id,
    string? SourceEventId,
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
    string? TaskId = null
) : IRequest<YardEventResult>;
