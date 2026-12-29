using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Reference;

public sealed class GetYardBlocksEndpoint(IRuleService service, IRequestContextAccessor ctx) : EndpointWithoutRequest<IReadOnlyList<YardBlockDto>>
{
    public override void Configure()
    {
        Get("api/yard/blocks");
        Policies("yard-maps.view|tasks.view");
        Tags("Yard");
        Summary(s =>
        {
            s.Summary = "Get yard blocks with total and empty slot counts";
            s.Description = "Returns block list (A to I) with total and empty slot counts for dynamic dropdowns and yard navigation.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetYardBlocksAsync(c.ClientId, c.SiteId, ct);
        await Send.OkAsync(result, ct);
    }
}

