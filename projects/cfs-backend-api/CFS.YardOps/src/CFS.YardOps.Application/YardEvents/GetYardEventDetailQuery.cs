using MediatR;

namespace CFS.YardOps.Application.YardEvents;

public sealed record GetYardEventDetailQuery(string Identifier) : IRequest<YardEventDetailDto>;

public sealed record YardEventTaskSummaryDto(
    string Id,
    string Type,
    string Priority,
    string Status,
    string ContainerNo,
    string? ContainerSize,
    string? ContainerType,
    string? IsoCode,
    string? Cycle,
    string Source,
    string Destination,
    string? EquipmentId,
    string? OperatorId,
    string? OperatorName,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? Due,
    string? GroupId,
    double? AiScore,
    string? Notes
);

public sealed record YardEventPlacementSummaryDto(
    Guid Id,
    string ContainerNumber,
    string Size,
    Guid ParkingSpotId,
    string ParkingLocation,
    string Bay,
    int LogicalStackNumber,
    string RowCode,
    int Tier,
    string Position,
    DateTimeOffset PlacedAt,
    DateTimeOffset? RemovedAt,
    string? RemovedByEventId,
    bool IsActive
);

public sealed record YardEventDetailImageDto(
    Guid Id,
    Guid YardEventId,
    string EventStatus,
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt,
    string Url,
    string ContentType,
    long SizeBytes
);

public sealed record YardEventDetailDto(
    string LookupIdentifier,
    string MatchedBy,
    YardEventDto? Event,
    YardEventTaskSummaryDto? Task,
    YardEventPlacementSummaryDto? Placement,
    IReadOnlyList<YardEventDto> Events,
    IReadOnlyList<YardEventDetailImageDto> Images
);
