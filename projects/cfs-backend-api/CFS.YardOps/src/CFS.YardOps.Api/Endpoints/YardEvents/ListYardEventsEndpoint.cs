using CFS.YardOps.Application.YardEvents;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed record YardEventsPagedResponse(
    IReadOnlyList<YardEventResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed class ListYardEventsEndpoint(ISender sender) : Endpoint<ListYardEventsRequest, YardEventsPagedResponse>
{
    public override void Configure()
    {
        Get("api/yard-events");
        Policies("yard-inventory.view|spot-requests.manage");
        Tags("yard-events");
        Summary(s =>
        {
            s.Summary = "List yard events with pagination";
            s.Description = "Returns a paged list of yard events with optional server-side filters (q, detected, containerNo, size, spot, tier, confidence, from, to, containerNumber, visitId, eventType).";
        });
    }

    public override async Task HandleAsync(ListYardEventsRequest r, CancellationToken ct)
    {
        var result = await sender.Send(
            new ListYardEventsPagedQuery(
                r.ContainerNumber,
                r.VisitId,
                r.EventType,
                r.Page,
                r.PageSize,
                r.Q,
                r.Detected,
                r.IncludeImages,
                r.ContainerNo,
                r.Size,
                r.Spot,
                r.Tier,
                r.Confidence,
                r.From,
                r.To),
            ct);

        var items = result.Items
            .Select(YardEventResponse.FromDto)
            .ToList();

        await Send.OkAsync(
            new YardEventsPagedResponse(items, result.Page, result.PageSize, result.TotalCount, result.TotalPages),
            ct);
    }
}
