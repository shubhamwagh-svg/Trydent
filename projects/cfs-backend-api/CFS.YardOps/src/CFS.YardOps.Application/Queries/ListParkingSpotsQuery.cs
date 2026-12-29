using CFS.YardOps.Application.Tasks.DTOs;
using MediatR;

namespace CFS.YardOps.Application.Queries;

public sealed record ListParkingSpotsQuery : IRequest<IReadOnlyList<ParkingSpotDto>>;

public sealed record ParkingSpotDto(
    Guid Id,
    string Name,
    string Bay,
    int StackNumber,
    string Row,
    int SourceRowNumber,
    int MaxTier,
    int ActiveContainers,
    double? CenterLongitude,
    double? CenterLatitude,
    double? Latitude1 = null,
    double? Longitude1 = null,
    double? Latitude2 = null,
    double? Longitude2 = null,
    double? Latitude3 = null,
    double? Longitude3 = null,
    double? Latitude4 = null,
    double? Longitude4 = null,
    IReadOnlyList<PolygonPointDto>? Coordinates = null
)
{
    public bool IsOccupied => ActiveContainers > 0;
}
