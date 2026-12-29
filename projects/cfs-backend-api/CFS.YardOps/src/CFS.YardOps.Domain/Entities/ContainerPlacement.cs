using CFS.YardOps.Domain.Enums;
using NetTopologySuite.Geometries;

namespace CFS.YardOps.Domain.Entities;

public sealed class ContainerPlacement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    // Anchor physical parking spot. For 40FT this is the lower odd physical stack of the fixed pair.
    public Guid ParkingSpotId { get; set; }

    // Kept for API/backward compatibility; now contains the full canonical parking location.
    public string ParkingSpotName { get; set; } = string.Empty;

    public string ContainerNumber { get; set; } = string.Empty;
    public ContainerSize Size { get; set; }

    public string Bay { get; set; } = string.Empty;
    public int LogicalStackNumber { get; set; }
    public string RowCode { get; set; } = string.Empty;
    public int Tier { get; set; }
    public string ParkingLocation { get; set; } = string.Empty;

    // Kept for response compatibility. It now contains the logical stack number as text.
    public string Position { get; set; } = string.Empty;

    public Point PlacementPoint { get; set; } = null!;
    public DateTimeOffset PlacedAt { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
    public string? RemovedByEventId { get; set; }
    public List<PlacementCell> Cells { get; set; } = [];

    public bool IsActive => RemovedAt is null;
}
