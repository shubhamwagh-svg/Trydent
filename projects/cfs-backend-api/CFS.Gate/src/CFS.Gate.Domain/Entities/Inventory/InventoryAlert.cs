using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public sealed class InventoryAlert
{
    private InventoryAlert() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNo { get; private set; } = null!;
    public DateTimeOffset At { get; private set; }
    public string Level { get; private set; } = "Medium";
    public string Type { get; private set; } = "Dwell";
    public string Text { get; private set; } = null!;
    public string Status { get; private set; } = "Open";

    public static InventoryAlert Create(
        Guid clientId,
        Guid siteId,
        string containerNo,
        DateTimeOffset at,
        string level,
        string type,
        string text,
        string status)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(containerNo)) throw new DomainRuleException("Container number is required.");
        if (string.IsNullOrWhiteSpace(text)) throw new DomainRuleException("Alert text is required.");

        return new InventoryAlert
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ContainerNo = new string(containerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()),
            At = at,
            Level = string.IsNullOrWhiteSpace(level) ? "Medium" : level.Trim(),
            Type = string.IsNullOrWhiteSpace(type) ? "Dwell" : type.Trim(),
            Text = text.Trim(),
            Status = string.IsNullOrWhiteSpace(status) ? "Open" : status.Trim()
        };
    }

    public void UpdateStatus(string newStatus)
    {
        Status = newStatus.Trim();
    }
}

