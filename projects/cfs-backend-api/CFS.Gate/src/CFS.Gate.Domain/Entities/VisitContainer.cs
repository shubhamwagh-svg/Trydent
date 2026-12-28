using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities;

public sealed class VisitContainer
{
    private VisitContainer() { }

    public Guid Id { get; private set; }
    public Guid VisitId { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNumber { get; private set; } = null!;
    public decimal? ContainerNumberConfidence { get; private set; }
    public string? ContainerSize { get; private set; }
    public string? Position { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? Location { get; private set; }
    public bool DamageFlag { get; private set; }
    public string? GateType { get; private set; }
    public string? ContainerType { get; private set; }
    public string? ImportType { get; private set; }
    public string? IgmNumber { get; private set; }
    public string? ItemNumber { get; private set; }
    public bool Hazardous { get; private set; }
    public bool OnHold { get; private set; }
    public bool Buffer { get; private set; }
    public string? Machine { get; private set; }
    public string? TrailerNumber { get; private set; }
    public string? SealNo { get; private set; }
    public string? Notes { get; private set; }

    public void SetManualDetails(
        string? location,
        bool damageFlag,
        string? gateType,
        string? containerType,
        string? importType,
        string? igmNumber,
        string? itemNumber,
        bool hazardous,
        bool onHold,
        bool buffer,
        string? machine,
        string? trailerNumber,
        string? sealNo = null,
        string? notes = null)
    {
        Location = location?.Trim();
        DamageFlag = damageFlag;
        GateType = gateType?.Trim();
        ContainerType = containerType?.Trim().ToUpperInvariant();
        ImportType = importType?.Trim().ToUpperInvariant();
        IgmNumber = igmNumber?.Trim();
        ItemNumber = itemNumber?.Trim();
        Hazardous = hazardous;
        OnHold = onHold;
        Buffer = buffer;
        Machine = machine?.Trim();
        TrailerNumber = trailerNumber?.Trim().ToUpperInvariant();
        if (sealNo != null) SealNo = sealNo.Trim();
        if (notes != null) Notes = notes.Trim();
    }

    public void UpdateContainerNumber(string newContainerNumber)
    {
        if (string.IsNullOrWhiteSpace(newContainerNumber))
            throw new DomainRuleException("Container number is required.");
        ContainerNumber = NormalizeIdentifier(newContainerNumber);
    }

    public void SyncFromVisit(string containerNumber, string? size, string? sealNo, string? notes)
    {
        if (!string.IsNullOrWhiteSpace(containerNumber))
            ContainerNumber = NormalizeIdentifier(containerNumber);
        if (!string.IsNullOrWhiteSpace(size))
            ContainerSize = NormalizeOptional(size);
        if (sealNo != null)
            SealNo = sealNo.Trim();
        if (notes != null)
            Notes = notes.Trim();
    }

    public void UpdateDetails(string? containerNumber, decimal? confidence, string? size)
    {
        if (!string.IsNullOrWhiteSpace(containerNumber))
        {
            ContainerNumber = NormalizeIdentifier(containerNumber);
        }

        if (confidence.HasValue)
        {
            ContainerNumberConfidence = confidence.Value;
        }

        if (!string.IsNullOrWhiteSpace(size))
        {
            ContainerSize = NormalizeOptional(size);
        }
    }

    internal static VisitContainer Create(
        Visit visit,
        string containerNumber,
        decimal? containerNumberConfidence,
        string? containerSize,
        string? position,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(containerNumber))
            throw new DomainRuleException("Container number is required.");

        return new VisitContainer
        {
            Id = Guid.NewGuid(),
            VisitId = visit.Id,
            ClientId = visit.ClientId,
            SiteId = visit.SiteId,
            ContainerNumber = NormalizeIdentifier(containerNumber),
            ContainerNumberConfidence = containerNumberConfidence,
            ContainerSize = NormalizeOptional(containerSize),
            Position = NormalizeOptional(position),
            CreatedAt = now
        };
    }

    private static string NormalizeIdentifier(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();
}
