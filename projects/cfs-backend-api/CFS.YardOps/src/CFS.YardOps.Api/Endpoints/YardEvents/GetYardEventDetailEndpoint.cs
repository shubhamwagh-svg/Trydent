using CFS.YardOps.Application.YardEvents;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class GetYardEventDetailRequest
{
    public string Identifier { get; init; } = string.Empty;
}

public sealed class GetYardEventDetailEndpoint(ISender sender) : Endpoint<GetYardEventDetailRequest, YardEventDetailResponse>
{
    public override void Configure()
    {
        Get("api/yard-events/{identifier}");
        Policies("yard-inventory.view|spot-requests.manage|tasks.view");
        Tags("yard-events");
        Summary(s =>
        {
            s.Summary = "Get complete yard event details and images by event ID or task ID";
            s.Description = "Resolves a yard event GUID, SourceEventId (AUTO-...), or generated TaskId (TSK-...) and returns full event telemetry, user/machine attribution, linked task/placement metadata, sibling events, and all images.";
        });
    }

    public override async Task HandleAsync(GetYardEventDetailRequest r, CancellationToken ct)
    {
        var dto = await sender.Send(new GetYardEventDetailQuery(r.Identifier), ct);
        await Send.OkAsync(YardEventDetailResponse.FromDto(dto), ct);
    }
}
