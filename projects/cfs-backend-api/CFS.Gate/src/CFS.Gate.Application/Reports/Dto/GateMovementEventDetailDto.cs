namespace CFS.Gate.Application.Reports.Dto;

public sealed record GateMovementEventDetailDto(
    Guid EventId,
    string SourceEventId,
    string EventType,
    string DeviceId,
    DateTimeOffset CapturedAt,
    DateTimeOffset ReceivedAt,
    Guid? CreatedByUserId,
    string DetectedTruckNumber,
    decimal? DetectedTruckConfidence,
    string DetectedContainerNumber,
    decimal? DetectedContainerConfidence,
    string? DetectedContainerSize,
    IReadOnlyList<GateMovementImageDto> Images);
