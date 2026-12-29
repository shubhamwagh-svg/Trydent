using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public sealed class InventoryCustoms
{
    private InventoryCustoms() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNo { get; private set; } = null!;
    public string? CustomsStatus { get; private set; }
    public string? Cha { get; private set; }
    public string? BillOfEntry { get; private set; }
    public DateTimeOffset? Examination { get; private set; }
    public string? DutyPayment { get; private set; }

    public static InventoryCustoms Create(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string? customsStatus,
        string? cha,
        string? billOfEntry,
        DateTimeOffset? examination,
        string? dutyPayment)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(containerNo)) throw new DomainRuleException("Container number is required.");

        return new InventoryCustoms
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ContainerNo = new string(containerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()),
            CustomsStatus = string.IsNullOrWhiteSpace(customsStatus) ? null : customsStatus.Trim(),
            Cha = string.IsNullOrWhiteSpace(cha) ? null : cha.Trim(),
            BillOfEntry = string.IsNullOrWhiteSpace(billOfEntry) ? null : billOfEntry.Trim(),
            Examination = examination,
            DutyPayment = string.IsNullOrWhiteSpace(dutyPayment) ? null : dutyPayment.Trim()
        };
    }

    public void Update(string? customsStatus, string? cha, string? billOfEntry, DateTimeOffset? examination, string? dutyPayment)
    {
        CustomsStatus = string.IsNullOrWhiteSpace(customsStatus) ? null : customsStatus.Trim();
        Cha = string.IsNullOrWhiteSpace(cha) ? null : cha.Trim();
        BillOfEntry = string.IsNullOrWhiteSpace(billOfEntry) ? null : billOfEntry.Trim();
        Examination = examination;
        DutyPayment = string.IsNullOrWhiteSpace(dutyPayment) ? null : dutyPayment.Trim();
    }
}

