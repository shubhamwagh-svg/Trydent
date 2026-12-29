using CFS.YardOps.Application.YardEvents;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed record YardEventTaskSummaryResponse(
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

public sealed record YardEventPlacementSummaryResponse(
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

public sealed record YardEventDetailImageResponse(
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

public sealed record YardEventDetailResponse(
    string LookupIdentifier,
    string MatchedBy,
    YardEventResponse? Event,
    YardEventTaskSummaryResponse? Task,
    YardEventPlacementSummaryResponse? Placement,
    IReadOnlyList<YardEventResponse> Events,
    IReadOnlyList<YardEventDetailImageResponse> Images
)
{
    public static YardEventDetailResponse FromDto(YardEventDetailDto dto) => new(
        dto.LookupIdentifier,
        dto.MatchedBy,
        dto.Event is null ? null : YardEventResponse.FromDto(dto.Event),
        dto.Task is null ? null : new YardEventTaskSummaryResponse(
            dto.Task.Id,
            dto.Task.Type,
            dto.Task.Priority,
            dto.Task.Status,
            dto.Task.ContainerNo,
            dto.Task.ContainerSize,
            dto.Task.ContainerType,
            dto.Task.IsoCode,
            dto.Task.Cycle,
            dto.Task.Source,
            dto.Task.Destination,
            dto.Task.EquipmentId,
            dto.Task.OperatorId,
            dto.Task.OperatorName,
            dto.Task.CreatedAt,
            dto.Task.CreatedBy,
            dto.Task.UpdatedAt,
            dto.Task.CompletedAt,
            dto.Task.Due,
            dto.Task.GroupId,
            dto.Task.AiScore,
            dto.Task.Notes),
        dto.Placement is null ? null : new YardEventPlacementSummaryResponse(
            dto.Placement.Id,
            dto.Placement.ContainerNumber,
            dto.Placement.Size,
            dto.Placement.ParkingSpotId,
            dto.Placement.ParkingLocation,
            dto.Placement.Bay,
            dto.Placement.LogicalStackNumber,
            dto.Placement.RowCode,
            dto.Placement.Tier,
            dto.Placement.Position,
            dto.Placement.PlacedAt,
            dto.Placement.RemovedAt,
            dto.Placement.RemovedByEventId,
            dto.Placement.IsActive),
        dto.Events.Select(YardEventResponse.FromDto).ToList(),
        dto.Images.Select(img => new YardEventDetailImageResponse(
            img.Id,
            img.YardEventId,
            img.EventStatus,
            img.ImageType,
            img.CameraId,
            img.CapturedAt,
            img.Url,
            img.ContentType,
            img.SizeBytes)).ToList());
}
