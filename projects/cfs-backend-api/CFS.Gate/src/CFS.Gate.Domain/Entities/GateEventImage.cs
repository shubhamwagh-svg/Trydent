using CFS.Gate.Domain.Enums;

namespace CFS.Gate.Domain.Entities;

public sealed class GateEventImage
{
    private GateEventImage() { }

    public Guid Id { get; private set; }
    public Guid GateEventId { get; private set; }
    public Guid GateEventContainerId { get; private set; }
    public Guid VisitId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public ImageType ImageType { get; private set; }
    public string CameraId { get; private set; } = null!;
    public DateTimeOffset CapturedAt { get; private set; }
    public string? StorageKey { get; private set; }
    public string? ImageUrl { get; private set; }
    public string ContentType { get; private set; } = "image/jpeg";
    public byte[]? LegacyData { get; private set; }
    public int SizeBytes { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public byte[] Sha256 { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }

    internal static GateEventImage Create(
        GateEvent gateEvent,
        GateEventContainer container,
        ImageType imageType,
        string cameraId,
        DateTimeOffset capturedAt,
        string storageKey,
        string imageUrl,
        string contentType,
        int sizeBytes,
        int width,
        int height,
        byte[] sha256) => new()
        {
            Id = Guid.NewGuid(),
            GateEventId = gateEvent.Id,
            GateEventContainerId = container.Id,
            VisitId = gateEvent.VisitId,
            ClientId = gateEvent.ClientId,
            SiteId = gateEvent.SiteId,
            ImageType = imageType,
            CameraId = cameraId.Trim(),
            CapturedAt = capturedAt,
            StorageKey = storageKey,
            ImageUrl = imageUrl,
            ContentType = contentType,
            SizeBytes = sizeBytes,
            Width = width,
            Height = height,
            Sha256 = sha256,
            CreatedAt = DateTimeOffset.UtcNow
        };

    public void Update(
        ImageType imageType,
        string cameraId,
        DateTimeOffset capturedAt,
        string storageKey,
        string imageUrl,
        string contentType,
        int sizeBytes,
        int width,
        int height,
        byte[] sha256)
    {
        ImageType = imageType;
        CameraId = cameraId.Trim();
        CapturedAt = capturedAt;
        StorageKey = storageKey;
        ImageUrl = imageUrl;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Width = width;
        Height = height;
        Sha256 = sha256;
    }
}
