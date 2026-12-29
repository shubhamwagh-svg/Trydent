using CFS.Gate.Domain.Exceptions;

namespace CFS.Gate.Domain.Entities.Inventory;

public sealed class InventoryDocument
{
    private InventoryDocument() { }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public Guid SiteId { get; private set; }
    public string ContainerNo { get; private set; } = null!;
    public string Type { get; private set; } = null!;
    public string FileName { get; private set; } = null!;
    public string ContentType { get; private set; } = "application/pdf";
    public long SizeBytes { get; private set; }
    public string? StorageKey { get; private set; }
    public byte[]? FileData { get; private set; }
    public string UploadedBy { get; private set; } = null!;
    public DateTimeOffset UploadedAt { get; private set; }

    public static InventoryDocument Create(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string type,
        string fileName,
        string contentType,
        long sizeBytes,
        string? storageKey,
        byte[]? fileData,
        string uploadedBy,
        DateTimeOffset uploadedAt)
    {
        if (clientId == Guid.Empty) throw new DomainRuleException("Client is required.");
        if (siteId == Guid.Empty) throw new DomainRuleException("Site is required.");
        if (string.IsNullOrWhiteSpace(containerNo)) throw new DomainRuleException("Container number is required.");
        if (string.IsNullOrWhiteSpace(type)) throw new DomainRuleException("Document type is required.");
        if (string.IsNullOrWhiteSpace(fileName)) throw new DomainRuleException("FileName is required.");

        return new InventoryDocument
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ContainerNo = new string(containerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()),
            Type = type.Trim(),
            FileName = fileName.Trim(),
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType.Trim(),
            SizeBytes = sizeBytes,
            StorageKey = storageKey?.Trim(),
            FileData = fileData,
            UploadedBy = uploadedBy.Trim(),
            UploadedAt = uploadedAt
        };
    }
}

