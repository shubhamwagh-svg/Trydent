using NetTopologySuite.Geometries;

namespace CFS.YardOps.Domain.Entities;

public sealed class ParkingSpot
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public int SourceRowNumber { get; set; }

    // Canonical physical 20FT footprint name: Bay-Stack-Row (for example A-1-A).
    public string Name { get; set; } = string.Empty;
    public string Bay { get; set; } = string.Empty;
    public int StackNumber { get; set; }
    public string RowCode { get; set; } = string.Empty;

    public Polygon Boundary { get; set; } = null!;
    public Point? Center { get; set; }
    public int MaxTier { get; set; } = 4;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
