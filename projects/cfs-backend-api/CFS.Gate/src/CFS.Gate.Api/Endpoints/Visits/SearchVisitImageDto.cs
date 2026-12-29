namespace CFS.Gate.Api.Endpoints.Visits;

public sealed record SearchVisitImageDto(
    Guid Id,
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt,
    string? ImageUrl);