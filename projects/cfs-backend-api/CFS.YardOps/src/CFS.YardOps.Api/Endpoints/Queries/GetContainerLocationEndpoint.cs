using CFS.YardOps.Application.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed class GetContainerLocationEndpoint(ISender sender) : Endpoint<GetContainerLocationRequest, GetContainerLocationResponse>
{
    public override void Configure()
    {
        Get("api/containers/{ContainerNumber}/location");
        Policies("yard-inventory.view|tasks.view");
        Tags("containers");
    }

    public override async Task HandleAsync(GetContainerLocationRequest r, CancellationToken ct)
    {
        var result = await sender.Send(new GetContainerLocationQuery(r.ContainerNumber), ct);
        if (result is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var response = new GetContainerLocationResponse(
            result.ContainerNumber,
            result.ParkingSpot,
            result.Tier,
            result.Position,
            result.Size,
            result.Longitude,
            result.Latitude,
            result.PlacedAt,
            result.Bay,
            result.LogicalStack,
            result.Row,
            result.PhysicalStacks
        );

        await Send.OkAsync(response, ct);
    }
}
