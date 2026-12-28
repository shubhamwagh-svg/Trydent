using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public sealed class InventoryMove
{
    private InventoryMove() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNo { get; private set; } = null!;
    public string JobId { get; private set; } = null!;
    public string? FromBlock { get; private set; }
    public string? FromRow { get; private set; }
    public string? FromBay { get; private set; }
    public string? FromTier { get; private set; }
    public string ToBlock { get; private set; } = null!;
    public string ToRow { get; private set; } = null!;
    public string ToBay { get; private set; } = null!;
    public string ToTier { get; private set; } = null!;
    public string? Reason { get; private set; }
    public string? Operator { get; private set; }
    public string? Equipment { get; private set; }
    public DateTimeOffset MovedAt { get; private set; }

    public string? FromSlot => !string.IsNullOrEmpty(FromBlock) && !string.IsNullOrEmpty(FromRow) && !string.IsNullOrEmpty(FromBay) && !string.IsNullOrEmpty(FromTier)
        ? $"{FromBlock}-{FromRow}-{FromBay}-{FromTier}"
        : null;

    public string ToSlot => $"{ToBlock}-{ToRow}-{ToBay}-{ToTier}";

    public static InventoryMove Create(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string jobId,
        string? fromBlock,
        string? fromRow,
        string? fromBay,
        string? fromTier,
        string toBlock,
        string toRow,
        string toBay,
        string toTier,
        string? reason,
        string? @operator,
        string? equipment,
        DateTimeOffset movedAt)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(containerNo)) throw new DomainRuleException("Container number is required.");
        if (string.IsNullOrWhiteSpace(jobId)) throw new DomainRuleException("Job ID is required.");
        if (string.IsNullOrWhiteSpace(toBlock)) throw new DomainRuleException("ToBlock is required.");

        return new InventoryMove
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ContainerNo = new string(containerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()),
            JobId = jobId.Trim(),
            FromBlock = fromBlock?.Trim().ToUpperInvariant(),
            FromRow = fromRow?.Trim().ToUpperInvariant(),
            FromBay = fromBay?.Trim().ToUpperInvariant(),
            FromTier = fromTier?.Trim().ToUpperInvariant(),
            ToBlock = toBlock.Trim().ToUpperInvariant(),
            ToRow = toRow.Trim().ToUpperInvariant(),
            ToBay = toBay.Trim().ToUpperInvariant(),
            ToTier = toTier.Trim().ToUpperInvariant(),
            Reason = reason?.Trim(),
            Operator = @operator?.Trim() ?? "Yard Operator",
            Equipment = equipment?.Trim() ?? "RTG-01",
            MovedAt = movedAt
        };
    }
}

