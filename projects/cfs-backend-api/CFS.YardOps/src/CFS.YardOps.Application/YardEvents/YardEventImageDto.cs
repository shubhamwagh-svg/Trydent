namespace CFS.YardOps.Application.YardEvents;

public sealed record YardEventImageDto(
    Guid Id,
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt,
    string Url,
    string ContentType,
    long SizeBytes
);
