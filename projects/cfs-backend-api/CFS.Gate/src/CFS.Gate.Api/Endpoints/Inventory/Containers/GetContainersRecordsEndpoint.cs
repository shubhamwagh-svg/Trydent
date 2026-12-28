using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.Containers;

public sealed class GetContainersRecordsRequest : TenantScopedRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public string? Search { get; set; }
    public string? Status { get; set; }
    public string? ByCargo { get; set; }
    public string? Size { get; set; }
    public string? Type { get; set; }
    public string? Line { get; set; }
    public string? ShippingLine { get; set; }
    public string? Block { get; set; }
    public string? YardBlock { get; set; }
    public string? Hold { get; set; }
    public string? HoldStatus { get; set; }
    public string? Location { get; set; }
    public string? ContainerNo { get; set; }
    public string? Dwell { get; set; }
    public int? DwellMin { get; set; }
    public int? DwellMax { get; set; }
    public string? Date { get; set; }
    public DateTimeOffset? GateInFrom { get; set; }
    public DateTimeOffset? GateInTo { get; set; }
    public DateTimeOffset? GateOutFrom { get; set; }
    public DateTimeOffset? GateOutTo { get; set; }
    public string? Customer { get; set; }
    public string? Boe { get; set; }
    public string? Booking { get; set; }
    public string? Truck { get; set; }
    public string? Hazardous { get; set; }
    public string? Reefer { get; set; }
    public string? Sort { get; set; }
    public bool? IncludeNullYardLocation { get; set; }
    public string[]? YardStatus { get; set; }
    public bool? HighRisk { get; set; }
}

public sealed record GetContainersRecordsResponse(
    IReadOnlyList<InventoryContainerDto> Items,
    int Total);

public sealed class GetContainersRecordsEndpoint(ISender sender) : Endpoint<GetContainersRecordsRequest, GetContainersRecordsResponse>
{
    public override void Configure()
    {
        Get("inventory/containers/records");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "List inventory container records";
            s.Description = "Returns paginated inventory container records with UI filter mappings and optional exclusion of unassigned yard locations.";
        });
    }

    public override async Task HandleAsync(GetContainersRecordsRequest request, CancellationToken ct)
    {
        DateOnly? parsedDate = null;
        if (!string.IsNullOrWhiteSpace(request.Date))
        {
            if (DateOnly.TryParse(request.Date, out var d))
            {
                parsedDate = d;
            }
            else if (DateTime.TryParse(request.Date, out var dt))
            {
                parsedDate = DateOnly.FromDateTime(dt);
            }
        }

        var criteria = new InventorySearchCriteria(
            Page: request.Page > 0 ? request.Page : 1,
            PageSize: request.PageSize > 0 ? request.PageSize : 10,
            Search: request.Search,
            Status: request.Status,
            Size: request.Size,
            Type: request.Type,
            Line: request.Line ?? request.ShippingLine,
            Block: request.Block ?? request.YardBlock,
            Hold: request.Hold ?? request.HoldStatus,
            Location: request.Location,
            GateInFrom: request.GateInFrom,
            GateInTo: request.GateInTo,
            GateOutFrom: request.GateOutFrom,
            GateOutTo: request.GateOutTo,
            DwellMin: request.DwellMin,
            DwellMax: request.DwellMax,
            Customer: request.Customer,
            Boe: request.Boe,
            Booking: request.Booking,
            Truck: request.Truck,
            Hazardous: request.Hazardous,
            Reefer: request.Reefer,
            Sort: request.Sort,
            ContainerNo: request.ContainerNo,
            ByCargo: request.ByCargo,
            Dwell: request.Dwell,
            Date: parsedDate,
            IncludeNullYardLocation: request.IncludeNullYardLocation,
            YardStatuses: GetContainersEndpoint.NormalizeYardStatuses(request.YardStatus),
            HighRisk: request.HighRisk);

        var result = await sender.Send(new GetInventoryContainersQuery(criteria), ct);
        await Send.OkAsync(new GetContainersRecordsResponse(result.Items, result.TotalCount), ct);
    }
}

public sealed class GetContainerEventsRequest : TenantScopedRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Sort { get; set; }
    public string? Search { get; set; }
    public string? Status { get; set; }
    public string? ByCargo { get; set; }
    public string? Size { get; set; }
    public string? Type { get; set; }
    public string? Line { get; set; }
    public string? ShippingLine { get; set; }
    public string? Block { get; set; }
    public string? YardBlock { get; set; }
    public string? Hold { get; set; }
    public string? HoldStatus { get; set; }
    public string? Location { get; set; }
    public string? ContainerNo { get; set; }
    public string? Dwell { get; set; }
    public int? DwellMin { get; set; }
    public int? DwellMax { get; set; }
    public string? Date { get; set; }
    public DateTimeOffset? GateInFrom { get; set; }
    public DateTimeOffset? GateInTo { get; set; }
    public DateTimeOffset? GateOutFrom { get; set; }
    public DateTimeOffset? GateOutTo { get; set; }
    public string? Customer { get; set; }
    public string? Boe { get; set; }
    public string? Booking { get; set; }
    public string? Truck { get; set; }
    public string? Hazardous { get; set; }
    public string? Reefer { get; set; }
    public bool? IncludeNullYardLocation { get; set; }
    public string[]? YardStatus { get; set; }
}

public sealed record GetContainerEventsResponse(
    IReadOnlyList<InventoryContainerEventDto> Items,
    int Total,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed class GetContainerEventsEndpoint(ISender sender) : Endpoint<GetContainerEventsRequest, GetContainerEventsResponse>
{
    public override void Configure()
    {
        Get("inventory/containers/events");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Paged container gate-in and gate-out events";
            s.Description = "Returns one row per Gate In or Gate Out event in the date range with all container fields, filtering, sorting, and total count.";
        });
    }

    public override async Task HandleAsync(GetContainerEventsRequest request, CancellationToken ct)
    {
        DateOnly? parsedDate = null;
        if (!string.IsNullOrWhiteSpace(request.Date))
        {
            if (DateOnly.TryParse(request.Date, out var d)) parsedDate = d;
            else if (DateTime.TryParse(request.Date, out var dt)) parsedDate = DateOnly.FromDateTime(dt);
        }

        var from = request.From ?? request.GateInFrom ?? request.GateOutFrom;
        var to = request.To ?? request.GateInTo ?? request.GateOutTo;

        var criteria = new InventorySearchCriteria(
            Page: request.Page > 0 ? request.Page : 1,
            PageSize: request.PageSize > 0 ? request.PageSize : 25,
            Search: request.Search,
            Status: request.Status,
            Size: request.Size,
            Type: request.Type,
            Line: request.Line ?? request.ShippingLine,
            Block: request.Block ?? request.YardBlock,
            Hold: request.Hold ?? request.HoldStatus,
            Location: request.Location,
            DwellMin: request.DwellMin,
            DwellMax: request.DwellMax,
            Customer: request.Customer,
            Boe: request.Boe,
            Booking: request.Booking,
            Truck: request.Truck,
            Hazardous: request.Hazardous,
            Reefer: request.Reefer,
            Sort: request.Sort,
            ContainerNo: request.ContainerNo,
            ByCargo: request.ByCargo,
            Dwell: request.Dwell,
            Date: parsedDate,
            IncludeNullYardLocation: request.IncludeNullYardLocation,
            YardStatuses: GetContainersEndpoint.NormalizeYardStatuses(request.YardStatus));

        var result = await sender.Send(new GetInventoryContainerEventsQuery(from, to, criteria), ct);
        await Send.OkAsync(
            new GetContainerEventsResponse(result.Items, result.TotalCount, result.TotalCount, result.Page, result.PageSize, result.TotalPages),
            ct);
    }
}
