using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.Overview;

public sealed class GetSummaryRequest : TenantScopedRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public sealed class GetSummaryEndpoint(ISender sender) : Endpoint<GetSummaryRequest, InventorySummaryDto>
{
    public override void Configure()
    {
        Get("inventory/summary");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Inventory summary counts and KPIs";
            s.Description = "Returns KPI counts for total containers, by cargo breakdown, overstay, gate in/out, and optional date-range changes.";
        });
    }

    public override async Task HandleAsync(GetSummaryRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetInventorySummaryQuery(request.From, request.To), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetYardSummaryRequest : TenantScopedRequest
{
    public DateTimeOffset? At { get; set; }
    public string? Tz { get; set; }
}

public sealed class GetYardSummaryEndpoint(ISender sender) : Endpoint<GetYardSummaryRequest, YardSummaryDto>
{
    public override void Configure()
    {
        Get("inventory/yard/summary");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Snapshot summary of containers in yard, average dwell time, and cargo breakdown";
            s.Description = "Returns in-yard count, average dwell days, and cargo/hazardous breakdown at the requested snapshot time and time zone.";
        });
    }

    public override async Task HandleAsync(GetYardSummaryRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetYardSummaryQuery(request.At, request.Tz), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetInventoryByLineSummaryRequest : TenantScopedRequest
{
    public string? Location { get; set; } = "In Yard";
    public int Top { get; set; } = 8;
    public string? CargoType { get; set; }
    public string? Hazardous { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public sealed class GetInventoryByLineSummaryEndpoint(ISender sender)
    : Endpoint<GetInventoryByLineSummaryRequest, InventoryByLineSummaryDto>
{
    public override void Configure()
    {
        Get("inventory/summary/by-line");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Inventory container counts grouped by shipping line and container size";
            s.Description = "Returns total and top shipping line counts broken down by 20FT, 40FT, and 45FT container sizes.";
        });
    }

    public override async Task HandleAsync(GetInventoryByLineSummaryRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetInventoryByLineSummaryQuery(
            request.Location,
            request.Top,
            request.CargoType,
            request.Hazardous,
            request.From,
            request.To), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetLookupsRequest : TenantScopedRequest
{
}

public sealed class GetLookupsEndpoint(ISender sender) : Endpoint<GetLookupsRequest, InventoryLookupsDto>
{
    public override void Configure()
    {
        Get("inventory/lookups");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Inventory filter lookup options";
            s.Description = "Returns values for Shipping Line, Yard Block, Size, Type, Hold Types, and Document Types filters from site data.";
        });
    }

    public override async Task HandleAsync(GetLookupsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetInventoryLookupsQuery(), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetInventoryTypeCargoCountsRequest : TenantScopedRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public bool? InYardOnly { get; set; }
}

public sealed class GetInventoryTypeCargoCountsEndpoint(ISender sender)
    : Endpoint<GetInventoryTypeCargoCountsRequest, InventoryTypeCargoCountsResponse>
{
    public override void Configure()
    {
        Get("inventory/counts");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Inventory container counts and percentages by Type and Cargo";
            s.Description = "Returns inventory container counts and percentage distribution broken down by Cargo (Import, Export, Empty, Hazardous, Total) and Type (Reefer, Dry, Open Top, Flatbed, Side Dump, Curtainside, Livestock, Tanker, Hopper, Total).";
        });
    }

    public override async Task HandleAsync(GetInventoryTypeCargoCountsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetInventoryTypeCargoCountsQuery(request.From, request.To, request.InYardOnly), ct);
        await Send.OkAsync(result, ct);
    }
}
