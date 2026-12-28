namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed record UpdateYardEventResponse(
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
