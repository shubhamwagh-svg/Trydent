using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed record GetRecentYardEventsRequest
{
    [QueryParam]
    public int Count { get; init; } = 30;

    [QueryParam]
    public string? ContainerNumber { get; init; }

    [QueryParam]
    public string? VisitId { get; init; }

    [QueryParam]
    public string? EventType { get; init; }

    [QueryParam]
    public bool IncludeImages { get; init; } = true;
}
