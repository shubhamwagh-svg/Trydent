using CFS.YardOps.Application.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed class ListParkingSpotsEndpoint(ISender sender) : EndpointWithoutRequest<IReadOnlyList<ParkingSpotResponse>>
{
    public override void Configure()
    {
        Get("api/parking-spots");
        Policies("yard-maps.view|yard-inventory.view");
        Tags("parking-spots");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var result = await sender.Send(new ListParkingSpotsQuery(), ct);
        var response = result
            .Select(x => new ParkingSpotResponse(
                x.Id,
                x.Name,
                x.Bay,
                x.StackNumber,
                x.Row,
                x.SourceRowNumber,
                x.MaxTier,
                x.ActiveContainers,
                x.CenterLongitude,
                x.CenterLatitude,
                x.Latitude1,
                x.Longitude1,
                x.Latitude2,
                x.Longitude2,
                x.Latitude3,
                x.Longitude3,
                x.Latitude4,
                x.Longitude4,
                x.Coordinates
            ))
            .ToList();

        await Send.OkAsync(response, ct);
    }
}
