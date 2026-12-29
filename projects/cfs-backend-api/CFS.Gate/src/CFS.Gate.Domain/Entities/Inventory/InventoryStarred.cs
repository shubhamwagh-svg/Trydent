using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public sealed class InventoryStarred
{
    private InventoryStarred() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public Guid UserId { get; private set; }
    public string ContainerNo { get; private set; } = null!;
    public DateTimeOffset StarredAt { get; private set; }

    public static InventoryStarred Create(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string containerNo,
        DateTimeOffset starredAt)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (userId == Guid.Empty) throw new DomainRuleException("User is required.");
        if (string.IsNullOrWhiteSpace(containerNo)) throw new DomainRuleException("Container number is required.");

        return new InventoryStarred
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            UserId = userId,
            ContainerNo = new string(containerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()),
            StarredAt = starredAt
        };
    }
}

