namespace CFS.YardOps.Application.Abstractions;

public interface IImageStorage
{
    Task<StoredImage> UploadAsync(ImageUpload request, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public sealed record ImageUpload(
    string Base64Image,
    Guid ClientId,
    Guid SiteId,
    string VisitId,
    Guid EventId,
    string ContainerNumber,
    string ImageType,
    string CameraId,
    DateTimeOffset CapturedAt
);

public sealed record StoredImage(
    string StorageKey,
    string Url,
    string ContentType,
    long SizeBytes
);
