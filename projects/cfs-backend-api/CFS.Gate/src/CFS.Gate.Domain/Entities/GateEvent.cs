using CFS.Gate.Domain.Enums;
using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities;

public sealed class GateEvent
{
    private GateEvent() { }

    public Guid Id { get; private set; }
    public Guid VisitId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public GateEventType EventType { get; private set; }
    public string SourceEventId { get; private set; } = null!;
    public string DeviceId { get; private set; } = null!;
    public DateTimeOffset CapturedAt { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public Guid? CreatedByUserId { get; private set; }

    // Legacy primary-container fields are intentionally retained so existing read endpoints
    // and persisted rows continue to behave exactly as before. The complete container set
    // is stored in Containers.
    public string DetectedContainerNumber { get; private set; } = null!;
    public decimal? DetectedContainerConfidence { get; private set; }
    public string? DetectedContainerSize { get; private set; }

    public string DetectedTruckNumber { get; private set; } = null!;
    public decimal? DetectedTruckConfidence { get; private set; }
    public bool? IsGatePassCreated { get; private set; }
    public string? RawOcrContainerNumber { get; private set; }
    public string? GateStatus { get; private set; }
    public List<GateEventContainer> Containers { get; } = [];
    public List<GateEventImage> Images { get; } = [];

    public GateEventContainer CorrectContainer(string originalContainerNumber, string correctedContainerNumber, bool isGatePassCreated)
    {
        var normalizedOriginal = NormalizeIdentifier(originalContainerNumber);
        var normalizedCorrected = NormalizeIdentifier(correctedContainerNumber);

        var container = Containers.FirstOrDefault(c =>
            string.Equals(c.DetectedContainerNumber, normalizedOriginal, StringComparison.OrdinalIgnoreCase) ||
            (c.RawOcrContainerNumber != null && string.Equals(c.RawOcrContainerNumber, normalizedOriginal, StringComparison.OrdinalIgnoreCase)));

        if (container is null)
            throw new DomainRuleException($"Container '{originalContainerNumber}' was not found in Gate Event '{Id}'.");

        if (Containers.Any(c => c.Id != container.Id && string.Equals(c.DetectedContainerNumber, normalizedCorrected, StringComparison.OrdinalIgnoreCase)))
            throw new DomainRuleException($"Container '{correctedContainerNumber}' already exists on this Gate Event.");

        container.CorrectContainerNumber(correctedContainerNumber, isGatePassCreated);

        if (string.Equals(NormalizeIdentifier(DetectedContainerNumber), normalizedOriginal, StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(RawOcrContainerNumber))
                RawOcrContainerNumber = DetectedContainerNumber;

            DetectedContainerNumber = normalizedCorrected;
        }

        IsGatePassCreated = Containers.Count > 0 && Containers.All(c => c.IsGatePassCreated == true);

        return container;
    }

    public void UpdateContainerDetails(
        GateEventContainer container,
        string? containerNumber,
        decimal? confidence,
        string? size)
    {
        if (container.GateEventId != Id)
            throw new DomainRuleException("The container does not belong to this Gate event.");

        if (!string.IsNullOrWhiteSpace(containerNumber))
        {
            var normalizedCorrected = NormalizeIdentifier(containerNumber);
            if (Containers.Any(c => c.Id != container.Id && string.Equals(c.DetectedContainerNumber, normalizedCorrected, StringComparison.OrdinalIgnoreCase)))
                throw new DomainRuleException($"Container '{containerNumber}' already exists on this Gate Event.");
        }

        var originalNumber = container.DetectedContainerNumber;
        container.UpdateDetails(containerNumber, confidence, size);

        // If this container is the primary container for the GateEvent, sync the primary fields
        if ((Containers.Count > 0 && Containers[0].Id == container.Id) ||
            string.Equals(NormalizeIdentifier(DetectedContainerNumber), NormalizeIdentifier(originalNumber), StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(containerNumber))
            {
                var normalized = NormalizeIdentifier(containerNumber);
                if (!string.Equals(DetectedContainerNumber, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(RawOcrContainerNumber))
                        RawOcrContainerNumber = DetectedContainerNumber;

                    DetectedContainerNumber = normalized;
                }
            }

            if (confidence.HasValue)
            {
                DetectedContainerConfidence = confidence.Value;
            }

            if (!string.IsNullOrWhiteSpace(size))
            {
                DetectedContainerSize = NormalizeOptional(size);
            }
        }
    }

    internal static GateEvent Create(
        Guid visitId,
        Guid clientId,
        Guid siteId,
        GateEventType eventType,
        string sourceEventId,
        string deviceId,
        DateTimeOffset capturedAt,
        DateTimeOffset receivedAt,
        Guid? createdByUserId,
        string detectedContainerNumber,
        decimal? detectedContainerConfidence,
        string? detectedContainerSize,
        string detectedTruckNumber,
        decimal? detectedTruckConfidence,
        string? gateStatus = null) => new()
        {
            Id = Guid.NewGuid(),
            VisitId = visitId,
            ClientId = clientId,
            SiteId = siteId,
            EventType = eventType,
            SourceEventId = sourceEventId,
            DeviceId = deviceId.Trim(),
            CapturedAt = capturedAt,
            ReceivedAt = receivedAt,
            CreatedByUserId = createdByUserId,
            DetectedContainerNumber = detectedContainerNumber,
            DetectedContainerConfidence = detectedContainerConfidence,
            DetectedContainerSize = detectedContainerSize,
            DetectedTruckNumber = detectedTruckNumber,
            DetectedTruckConfidence = detectedTruckConfidence,
            GateStatus = gateStatus
        };

    public void SetGateStatus(string? gateStatus)
    {
        GateStatus = string.IsNullOrWhiteSpace(gateStatus)
            ? null
            : Visit.NormalizeGateStatus(gateStatus);
    }

    public void SetGatePassStatus(bool? isGatePassCreated)
    {
        IsGatePassCreated = isGatePassCreated;
    }

    public GateEventContainer AddContainer(
        string detectedContainerNumber,
        decimal? detectedContainerConfidence,
        string? detectedContainerSize,
        string? position,
        DateTimeOffset now,
        bool? isGatePassCreated = null)
    {
        var normalizedNumber = NormalizeIdentifier(detectedContainerNumber);
        if (Containers.Any(x => x.DetectedContainerNumber == normalizedNumber))
            throw new DomainRuleException("Container already exists for this Gate event.");

        var container = GateEventContainer.Create(
            this,
            detectedContainerNumber,
            detectedContainerConfidence,
            detectedContainerSize,
            position,
            now,
            isGatePassCreated);

        Containers.Add(container);
        return container;
    }

    public GateEventImage AddImage(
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
        byte[] sha256)
    {
        if (container.GateEventId != Id)
            throw new DomainRuleException("The image container does not belong to this Gate event.");

        var image = GateEventImage.Create(
            this,
            container,
            imageType,
            cameraId,
            capturedAt,
            storageKey,
            imageUrl,
            contentType,
            sizeBytes,
            width,
            height,
            sha256);

        container.AddImage(image);
        Images.Add(image);
        return image;
    }

    private static string NormalizeIdentifier(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();
}
