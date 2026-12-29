namespace CFS.Gate.Application.Visits.Dto;

public sealed record VisitListImageDto(
    Guid Id,
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt,
    string? ImageUrl);
