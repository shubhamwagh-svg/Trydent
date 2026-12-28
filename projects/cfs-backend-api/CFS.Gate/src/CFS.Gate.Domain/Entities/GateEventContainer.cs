using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities;

public sealed class GateEventContainer
{
    private GateEventContainer() { }

    public Guid Id { get; private set; }
    public Guid GateEventId { get; private set; }
    public Guid VisitId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string DetectedContainerNumber { get; private set; } = null!;
    public decimal? DetectedContainerConfidence { get; private set; }
    public string? DetectedContainerSize { get; private set; }
    public string? Position { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public bool? IsGatePassCreated { get; private set; }
    public string? RawOcrContainerNumber { get; private set; }
    public List<GateEventImage> Images { get; } = [];

    public void CorrectContainerNumber(string correctedContainerNumber, bool isGatePassCreated)
    {
        if (string.IsNullOrWhiteSpace(correctedContainerNumber))
            throw new DomainRuleException("Corrected container number is required.");

        var normalized = NormalizeIdentifier(correctedContainerNumber);
        if (!string.Equals(DetectedContainerNumber, normalized, StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(RawOcrContainerNumber))
                RawOcrContainerNumber = DetectedContainerNumber;

            DetectedContainerNumber = normalized;
        }

        IsGatePassCreated = isGatePassCreated;
    }

    public void UpdateDetails(string? containerNumber, decimal? confidence, string? size)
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

    internal static GateEventContainer Create(
        GateEvent gateEvent,
        string detectedContainerNumber,
        decimal? detectedContainerConfidence,
        string? detectedContainerSize,
        string? position,
        DateTimeOffset now,
        bool? isGatePassCreated = null)
    {
        if (string.IsNullOrWhiteSpace(detectedContainerNumber))
            throw new DomainRuleException("Container number is required.");

        return new GateEventContainer
        {
            Id = Guid.NewGuid(),
            GateEventId = gateEvent.Id,
            VisitId = gateEvent.VisitId,
            ClientId = gateEvent.ClientId,
            SiteId = gateEvent.SiteId,
            DetectedContainerNumber = NormalizeIdentifier(detectedContainerNumber),
            DetectedContainerConfidence = detectedContainerConfidence,
            DetectedContainerSize = NormalizeOptional(detectedContainerSize),
            Position = NormalizeOptional(position),
            CreatedAt = now,
            IsGatePassCreated = isGatePassCreated
        };
    }

    internal void AddImage(GateEventImage image)
    {
        Images.Add(image);
    }

    private static string NormalizeIdentifier(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();
}
