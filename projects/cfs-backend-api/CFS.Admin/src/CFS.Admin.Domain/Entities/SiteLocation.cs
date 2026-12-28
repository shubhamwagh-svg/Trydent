namespace CFS.Admin.Domain;

public sealed class SiteLocation : Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public long SiteDatabaseId { get; set; }
    public Site Site { get; set; } = null!;
    public required string Name { get; set; }
    public required string Code { get; set; }
    public required string Type { get; set; } // Yard Block, Gate, Warehouse, Reefer Area, Admin Office
    public string Status { get; set; } = "Active";
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
}
