using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Rules;

public sealed class GetSlotAllocationsRequest
{
    public string? Block { get; set; }
}

public sealed class GetSlotAllocationsEndpoint(IRuleService service, IRequestContextAccessor ctx) : Endpoint<GetSlotAllocationsRequest, IReadOnlyList<SlotAllocationDto>>
{
    public override void Configure()
    {
        Get("api/rules/slot-allocations");
        Policies("tasks.view");
        Tags("Rules");
        Summary(s =>
        {
            s.Summary = "Get slots allotted to other rules";
            s.Description = "Returns slots already allotted to active rules to prevent double booking on the map.";
        });
    }

    public override async Task HandleAsync(GetSlotAllocationsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetSlotAllocationsAsync(c.ClientId, c.SiteId, r.Block, ct);
        await Send.OkAsync(result, ct);
    }
}

