using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Queries;

public sealed class GetYardOccupancyRequest
{
    public string? Block { get; set; }
}

public sealed class GetYardOccupancyEndpoint(IOperatorOperationsService service, IRequestContextAccessor ctx)
    : Endpoint<GetYardOccupancyRequest, IReadOnlyList<YardOccupancyItemDto>>
{
    public override void Configure()
    {
        Get("api/yard/occupancy");
        Policies("yard-maps.view|yard-inventory.view|tasks.view");
        Tags("Yard");
        Summary(s =>
        {
            s.Summary = "Get light yard occupancy rows";
            s.Description = "Returns active container placements with slot coordinates for light yard map and tablet views.";
        });
    }

    public override async Task HandleAsync(GetYardOccupancyRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetYardOccupancyAsync(c.ClientId, c.SiteId, r.Block, ct);
        await Send.OkAsync(result, ct);
    }
}
