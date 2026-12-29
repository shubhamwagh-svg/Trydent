using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.Dwell;

public sealed class GetDwellSummaryRequest : TenantScopedRequest
{
    public DateTimeOffset? At { get; set; }
    public int? CompareDays { get; set; }
    public int[]? TierDays { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public sealed class GetDwellSummaryEndpoint(ISender sender) : Endpoint<GetDwellSummaryRequest, DwellSummaryDto>
{
    public override void Configure()
    {
        Get("inventory/dwell/summary");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read|detention-tracking.view");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Dwell summary and tier distribution";
            s.Description = "Returns in-yard total, average dwell days, dwell tier breakdown (0-3, 4-7, 8-14, 15-30, >30), and comparison to prior period.";
        });
    }

    public override async Task HandleAsync(GetDwellSummaryRequest request, CancellationToken ct)
    {
        var result = await sender.Send(
            new GetDwellSummaryQuery(request.At, request.CompareDays, request.TierDays, request.From, request.To),
            ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetDwellAgingRequest : TenantScopedRequest
{
    public int? MinDays { get; set; } = 15;
    public int? Limit { get; set; } = 5;
}

public sealed class GetDwellAgingEndpoint(ISender sender) : Endpoint<GetDwellAgingRequest, IReadOnlyList<DwellAgingItemDto>>
{
    public override void Configure()
    {
        Get("inventory/dwell/aging");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read|detention-tracking.view");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Oldest containers in yard";
            s.Description = "Returns oldest in-yard containers exceeding the threshold, ordered oldest first.";
        });
    }

    public override async Task HandleAsync(GetDwellAgingRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetDwellAgingQuery(request.MinDays, request.Limit), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetDwellHeatmapRequest : TenantScopedRequest
{
}

public sealed class GetDwellHeatmapEndpoint(ISender sender) : Endpoint<GetDwellHeatmapRequest, IReadOnlyList<DwellHeatmapItemDto>>
{
    public override void Configure()
    {
        Get("inventory/dwell/heatmap");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read|detention-tracking.view");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Dwell heatmap by yard block";
            s.Description = "Returns one row per yard block plus Unassigned row with count arrays matching the 5 dwell tiers.";
        });
    }

    public override async Task HandleAsync(GetDwellHeatmapRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetDwellHeatmapQuery(), ct);
        await Send.OkAsync(result, ct);
    }
}
