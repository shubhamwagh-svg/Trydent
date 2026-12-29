using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.GateEvents.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class GetGateCountsSeriesRequest : TenantScopedRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string Bucket { get; set; } = "hour";
    public string? Tz { get; set; }
}

public sealed class GetGateCountsSeriesEndpoint(ISender sender)
    : Endpoint<GetGateCountsSeriesRequest, GateCountsSeriesResponse>
{
    public override void Configure()
    {
        Get("gate/counts/series");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.visits.read");
        Tags("GateEvents");
        Summary(s =>
        {
            s.Summary = "Get time-series Gate In, Gate Out, and In Yard counts grouped by hour or day";
            s.Description = "Returns timezone-aligned hourly or daily buckets with gateIn, gateOut, and end-of-bucket inYard counts.";
        });
    }

    public override async Task HandleAsync(GetGateCountsSeriesRequest req, CancellationToken ct)
    {
        var result = await sender.Send(
            new GetGateCountsSeriesQuery(req.From, req.To, req.Bucket, req.Tz),
            ct);
        await Send.OkAsync(result, ct);
    }
}
