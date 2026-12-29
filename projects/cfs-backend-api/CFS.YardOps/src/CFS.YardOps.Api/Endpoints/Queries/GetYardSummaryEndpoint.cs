using CFS.YardOps.Application.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed class GetYardSummaryEndpoint(ISender sender) : EndpointWithoutRequest<YardSummaryResponse>
{
    public override void Configure()
    {
        Get("api/yard/summary");
        Policies("yard-inventory.view|yard-maps.view");
        Tags("yard");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var result = await sender.Send(new GetYardSummaryQuery(), ct);
        var response = new YardSummaryResponse(
            result.TotalBlocks,
            result.TotalSlots,
            result.Occupied,
            result.Available,
            result.OccupiedPercentage,
            result.AvailablePercentage,
            result.Blocks
        );

        await Send.OkAsync(response, ct);
    }
}
