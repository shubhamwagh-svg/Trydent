using MediatR;

namespace CFS.YardOps.Application.Queries;

public sealed record GetContainerLocationQuery(string ContainerNumber) : IRequest<ContainerLocationDto?>;

public sealed record ContainerLocationDto(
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
