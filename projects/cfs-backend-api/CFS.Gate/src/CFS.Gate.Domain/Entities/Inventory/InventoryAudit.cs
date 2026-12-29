using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public sealed class InventoryAudit
{
    private InventoryAudit() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNo { get; private set; } = null!;
    public DateTimeOffset At { get; private set; }
    public string Actor { get; private set; } = null!;
    public string Action { get; private set; } = null!;
    public string Text { get; private set; } = null!;
    public string? PreviousContainerNo { get; private set; }
    public string? Reason { get; private set; }

    public static InventoryAudit Create(
        Guid clientId,
        Guid siteId,
        string containerNo,
        DateTimeOffset at,
        string actor,
        string action,
        string text,
        string? previousContainerNo = null,
        string? reason = null)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(containerNo)) throw new DomainRuleException("Container number is required.");
        if (string.IsNullOrWhiteSpace(actor)) throw new DomainRuleException("Actor is required.");
        if (string.IsNullOrWhiteSpace(action)) throw new DomainRuleException("Action is required.");
        if (string.IsNullOrWhiteSpace(text)) throw new DomainRuleException("Text is required.");

        return new InventoryAudit
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ContainerNo = new string(containerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()),
            At = at,
            Actor = actor.Trim(),
            Action = action.Trim(),
            Text = text.Trim(),
            PreviousContainerNo = string.IsNullOrWhiteSpace(previousContainerNo)
                ? null
                : new string(previousContainerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()),
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
        };
    }

    public void UpdateContainerNo(string newContainerNo)
    {
        if (string.IsNullOrWhiteSpace(newContainerNo)) return;
        ContainerNo = new string(newContainerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    }
}

