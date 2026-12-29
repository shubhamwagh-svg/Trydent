namespace CFS.Admin.Domain;

public sealed class Site : Entity 
{
    public Guid Id { get; set; } = Guid.CreateVersion7(); 
    public long ClientDatabaseId { get; set; } 
    public Client Client { get; set; } = null!; 
    public required string Name { get; set; } 
    public required string Code { get; set; } 
    public string? Type { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Region { get; set; }
    public string? Country { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string Status { get; set; } = "Active";
    public string? TimeZone { get; set; }
    public string? OperatingHours { get; set; }
    public string? DateFormat { get; set; }
    public int? DefaultContainerCapacity { get; set; }
    public bool GateOperationEnabled { get; set; } = true;
    public bool NotificationsEnabled { get; set; } = true;
    public string AutoTask { get; set; } = "off";
    public string? AutoTaskUpdatedBy { get; set; }
    public DateTimeOffset? AutoTaskUpdatedTime { get; set; }
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsActive { get; set; } = true; 
    public List<UserSite> UserSites { get; set; } = []; 
    public List<SiteLocation> Locations { get; set; } = [];
}
