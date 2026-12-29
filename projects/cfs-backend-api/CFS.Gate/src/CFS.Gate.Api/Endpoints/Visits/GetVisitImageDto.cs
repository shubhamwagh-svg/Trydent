namespace CFS.Gate.Api.Endpoints.Visits;

public sealed record GetVisitImageDto(Guid Id, string ImageType, string CameraId, DateTimeOffset CapturedAt, string? ImageUrl, int SizeBytes, int Width, int Height);
