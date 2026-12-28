namespace CFS.YardOps.Domain.Entities;

public sealed class TaskRule
{
    public string Id { get; set; } = string.Empty; // e.g. RL-101
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty; // "Container Types", "Movement Categories", "Special Handling"
    public string? Description { get; set; }

    public string ContainerTypesJson { get; set; } = "[]";
    public string ContainerSizesJson { get; set; } = "[]";
    public string MovementCategoriesJson { get; set; } = "[]";
    public string SpecialHandlingJson { get; set; } = "[]";
    public string BlocksJson { get; set; } = "[]";
    public string SlotsJson { get; set; } = "{}";
    public string ParkingLocationsJson { get; set; } = "[]";
    public string ParkingLocationsByBlockJson { get; set; } = "{}";
    public string? BayName { get; set; }
    public string? ParkingLocationName { get; set; }

    public int GroundSlots { get; set; }
    public string Priority { get; set; } = "Medium";
    public bool Active { get; set; } = true;

    public string? Icon { get; set; }
    public string? Tone { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsDeleted { get; set; }
}

