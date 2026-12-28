namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed record YardEventImageResponse(
    Guid Id,
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt,
    string Url,
    string ContentType,
    long SizeBytes
);
