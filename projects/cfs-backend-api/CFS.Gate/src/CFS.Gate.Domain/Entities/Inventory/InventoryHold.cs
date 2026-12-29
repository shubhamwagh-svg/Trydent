using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public sealed class InventoryHold
{
    private InventoryHold() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNo { get; private set; } = null!;
    public string Ref { get; private set; } = null!;
    public string Type { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public string? Remarks { get; private set; }
    public string Status { get; private set; } = "Active";
    public string? Material { get; private set; }
    public string? Notes { get; private set; }
    public string CreatedBy { get; private set; } = null!;
    public Guid? CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? ReleasedBy { get; private set; }
    public Guid? ReleasedByUserId { get; private set; }
    public DateTimeOffset? ReleasedAt { get; private set; }
    public string? ReleaseNote { get; private set; }

    public static InventoryHold Create(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string @ref,
        string type,
        string reason,
        string? remarks,
        string createdBy,
        DateTimeOffset createdAt,
        string? material = null,
        string? notes = null,
        Guid? createdByUserId = null)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(containerNo)) throw new DomainRuleException("Container number is required.");
        if (string.IsNullOrWhiteSpace(type)) throw new DomainRuleException("Hold type is required.");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainRuleException("Reason is required.");

        var effectiveNotes = !string.IsNullOrWhiteSpace(notes) ? notes.Trim() : remarks?.Trim();
        var effectiveRemarks = !string.IsNullOrWhiteSpace(remarks) ? remarks.Trim() : effectiveNotes;

        return new InventoryHold
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ContainerNo = new string(containerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()),
            Ref = @ref.Trim(),
            Type = type.Trim(),
            Reason = reason.Trim(),
            Remarks = effectiveRemarks,
            Material = string.IsNullOrWhiteSpace(material) ? null : material.Trim(),
            Notes = effectiveNotes,
            Status = "Active",
            CreatedBy = string.IsNullOrWhiteSpace(createdBy) ? "System User" : createdBy.Trim(),
            CreatedByUserId = createdByUserId == Guid.Empty ? null : createdByUserId,
            CreatedAt = createdAt
        };
    }

    public void Release(
        string releasedBy,
        DateTimeOffset releasedAt,
        Guid? releasedByUserId = null,
        string? releaseNote = null)
    {
        Status = "Released";
        ReleasedBy = string.IsNullOrWhiteSpace(releasedBy) ? "System User" : releasedBy.Trim();
        ReleasedByUserId = releasedByUserId == Guid.Empty ? null : releasedByUserId;
        ReleasedAt = releasedAt;
        ReleaseNote = string.IsNullOrWhiteSpace(releaseNote) ? null : releaseNote.Trim();
    }
}

