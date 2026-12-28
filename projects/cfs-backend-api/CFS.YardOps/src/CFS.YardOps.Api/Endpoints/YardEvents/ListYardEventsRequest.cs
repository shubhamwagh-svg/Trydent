using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed record ListYardEventsRequest
{
    [QueryParam]
    public string? ContainerNumber { get; init; }

    [QueryParam]
    public string? VisitId { get; init; }

    [QueryParam]
    public string? EventType { get; init; }

    [QueryParam]
    public int Page { get; init; } = 1;

    [QueryParam]
    public int PageSize { get; init; } = 25;

    [QueryParam]
    public string? Q { get; init; }

    [QueryParam]
    public string? Detected { get; init; }

    [QueryParam]
    public string? ContainerNo { get; init; }

    [QueryParam]
    public string? Size { get; init; }

    [QueryParam]
    public string? Spot { get; init; }

    [QueryParam]
    public string? Tier { get; init; }

    [QueryParam]
    public string? Confidence { get; init; }

    [QueryParam]
    public DateTimeOffset? From { get; init; }

    [QueryParam]
    public DateTimeOffset? To { get; init; }

    [QueryParam]
    public bool IncludeImages { get; init; } = true;
}
