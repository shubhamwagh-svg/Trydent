namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed record OccupancyItemResponse(
    string ContainerNumber,
    string Size,
    string Tier,
    string Position,
    DateTimeOffset PlacedAt,
    string ParkingLocation,
    int LogicalStack
);

public sealed record GetOccupancyResponse(
    Guid ParkingSpotId,
    string ParkingSpot,
    IReadOnlyList<OccupancyItemResponse> Containers
);
