using NetTopologySuite.Geometries;

namespace CFS.YardOps.Domain.Entities;

public sealed class Geofence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ClientId { get; set; }
    public Guid? SiteId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? LocationType { get; set; } = "GATE";
    public string? ParentName { get; set; }
    public int? Capacity { get; set; }

    public double Latitude1 { get; set; }
    public double Longitude1 { get; set; }
    public double Latitude2 { get; set; }
    public double Longitude2 { get; set; }
    public double Latitude3 { get; set; }
    public double Longitude3 { get; set; }
    public double Latitude4 { get; set; }
    public double Longitude4 { get; set; }

    public double? CenterLatitude { get; set; }
    public double? CenterLongitude { get; set; }

    public double? CircleRadius { get; set; }
    public string? CircleCenter { get; set; }

    public Polygon? Boundary { get; set; }
    public Point? Center { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
