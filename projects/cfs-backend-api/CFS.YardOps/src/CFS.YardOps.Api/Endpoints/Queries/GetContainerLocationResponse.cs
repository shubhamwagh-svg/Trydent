namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed record GetContainerLocationResponse(
    string ContainerNumber,
    string ParkingSpot,
    string Tier,
    string Position,
    string Size,
    double Longitude,
    double Latitude,
    DateTimeOffset PlacedAt,
    string Bay,
    int LogicalStack,
    string Row,
    IReadOnlyList<int> PhysicalStacks
);
