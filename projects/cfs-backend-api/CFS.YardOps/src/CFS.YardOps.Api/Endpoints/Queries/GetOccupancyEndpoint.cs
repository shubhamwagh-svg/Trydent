using CFS.YardOps.Application.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed class GetOccupancyEndpoint(ISender sender) : Endpoint<GetOccupancyRequest, GetOccupancyResponse>
{
    public override void Configure()
    {
        Get("api/parking-spots/{ParkingSpotId}/occupancy");
        Policies("yard-maps.view|yard-inventory.view");
        Tags("parking-spots");
    }

    public override async Task HandleAsync(GetOccupancyRequest r, CancellationToken ct)
    {
        var result = await sender.Send(new GetOccupancyQuery(r.ParkingSpotId), ct);
        var response = new GetOccupancyResponse(
            result.ParkingSpotId,
            result.ParkingSpot,
            result.Containers.Select(c => new OccupancyItemResponse(
                c.ContainerNumber,
                c.Size,
                c.Tier,
                c.Position,
                c.PlacedAt,
                c.ParkingLocation,
                c.LogicalStack
            )).ToList()
        );

        await Send.OkAsync(response, ct);
    }
}
