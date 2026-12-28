namespace CFS.YardOps.Domain.Entities;

/// <summary>
/// Represents one occupied physical 20FT footprint at one vertical tier.
/// A 20FT placement has one active cell. A 40FT placement has two active cells.
/// </summary>
public sealed class PlacementCell
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PlacementId { get; set; }
    public Guid ParkingSpotId { get; set; }
    public int Tier { get; set; }
    public DateTimeOffset OccupiedAt { get; set; }
    public DateTimeOffset? ReleasedAt { get; set; }
}
