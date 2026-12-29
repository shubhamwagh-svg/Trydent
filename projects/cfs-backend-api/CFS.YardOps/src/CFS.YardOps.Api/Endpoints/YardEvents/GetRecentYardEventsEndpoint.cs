using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Enums;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class GetRecentYardEventsEndpoint(ISender sender)
    : Endpoint<GetRecentYardEventsRequest, IReadOnlyList<YardEventResponse>>
{
    private const int MaxRecentCount = 5000;

    public override void Configure()
    {
        Get("api/yard-events/recent");
        Policies("yard-inventory.view|spot-requests.manage");
        Tags("yard-events");
        Summary(s =>
        {
            s.Summary = "Get live DROP yard events currently in yard parking locations";
            s.Description = "Returns up to 'count' (default 30, max 5000) DROP yard events for containers currently live at their yard parking locations, excluding picked, relocated/stale, and gated-out containers, ordered newest-first.";
        });
    }

    public override async Task HandleAsync(GetRecentYardEventsRequest r, CancellationToken ct)
    {
        if (r.Count <= 0)
        {
            throw new BadRequestException("Count must be greater than 0.");
        }

        var effectiveCount = Math.Min(r.Count, MaxRecentCount);
        var result = await sender.Send(
            new ListYardEventsQuery(
                r.ContainerNumber,
                r.VisitId,
                r.EventType,
                Limit: effectiveCount,
                EventStatus: YardEventStatus.Drop,
                ExcludeUnknown: true,
                ExcludeGateOut: true,
                DistinctByContainer: true,
                OnlyLiveInYard: true,
                IncludeImages: r.IncludeImages),
            ct);

        var response = result
            .Select(YardEventResponse.FromDto)
            .ToList();

        await Send.OkAsync(response, ct);
    }
}
