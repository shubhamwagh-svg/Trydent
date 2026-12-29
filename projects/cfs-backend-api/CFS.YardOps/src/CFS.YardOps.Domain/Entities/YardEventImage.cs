namespace CFS.YardOps.Domain.Entities;

public sealed class YardEventImage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid YardEventId { get; set; }
    public string ImageType { get; set; } = string.Empty;
    public string CameraId { get; set; } = string.Empty;
    public DateTimeOffset CapturedAt { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
}
