namespace CFS.Gate.Application.Abstractions.Images;

public sealed record ImageUploadRequest(
    string Base64Image,
    Guid ClientId,
    Guid SiteId,
    string VisitId,
    Guid GateEventId,
    Guid GateEventContainerId,
    string ContainerNumber,
    string EventType,
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt,
    string? SourceTag = null);
