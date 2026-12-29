using MediatR;

namespace CFS.YardOps.Application.Queries;

public sealed record GetOccupancyQuery(Guid ParkingSpotId) : IRequest<OccupancyDto>;

public sealed record OccupancyItem(
    string ContainerNumber,
    string Size,
    string Tier,
    string Position,
    DateTimeOffset PlacedAt,
    string ParkingLocation,
    int LogicalStack
);

public sealed record OccupancyDto(
    Guid ParkingSpotId,
    string ParkingSpot,
    IReadOnlyList<OccupancyItem> Containers
);
