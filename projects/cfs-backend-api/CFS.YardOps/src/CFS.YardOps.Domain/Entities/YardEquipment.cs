namespace CFS.YardOps.Domain.Entities;

public sealed class YardEquipment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public string EquipmentId { get; set; } = string.Empty; // e.g. RS-01
    public string Type { get; set; } = string.Empty; // Reach Stacker, RTG, Forklift, Tablet, EdgeBox, GPS Device, OCR Camera
    public string MakeModel { get; set; } = string.Empty;
    public string Status { get; set; } = "Active"; // Active, In Service, Maintenance, Offline
    public string? SerialNumber { get; set; }
    public string? AssignedOperator { get; set; }
    public string? CurrentLocation { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

