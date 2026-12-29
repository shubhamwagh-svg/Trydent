namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed record CreateYardEventResponse(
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
    string? CompletedBy = null,
    string? TaskId = null
);
