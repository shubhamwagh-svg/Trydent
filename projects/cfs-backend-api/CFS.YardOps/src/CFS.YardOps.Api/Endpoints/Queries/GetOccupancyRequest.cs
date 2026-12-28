namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed class GetOccupancyRequest
{
    public Guid ParkingSpotId { get; set; }
}

// Backward-compatible alias
public sealed class OccupancyRequest
{
    public Guid ParkingSpotId { get; set; }
}
