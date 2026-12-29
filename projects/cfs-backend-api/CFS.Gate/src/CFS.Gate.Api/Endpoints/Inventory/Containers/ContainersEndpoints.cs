using System.Text.Json.Serialization;
using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.Containers;

public sealed class GetContainersRequest : TenantScopedRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Search { get; set; }
    public string? Status { get; set; }
    public string? Size { get; set; }
    public string? Type { get; set; }
    public string? Line { get; set; }
    public string? ShippingLine { get; set; }
    public string? Block { get; set; }
    public string? YardBlock { get; set; }
    public string? Hold { get; set; }
    public string? HoldStatus { get; set; }
    public string? Location { get; set; }
    public DateTimeOffset? GateInFrom { get; set; }
    public DateTimeOffset? GateInTo { get; set; }
    public DateTimeOffset? GateOutFrom { get; set; }
    public DateTimeOffset? GateOutTo { get; set; }
    public int? DwellMin { get; set; }
    public int? DwellMax { get; set; }
    public string? Customer { get; set; }
    public string? Boe { get; set; }
    public string? Booking { get; set; }
    public string? Truck { get; set; }
    public string? Hazardous { get; set; }
    public string? Reefer { get; set; }
    public string? Sort { get; set; }
    public string[]? YardStatus { get; set; }
    public bool? HighRisk { get; set; }
}

public sealed record GetContainersResponse(
    IReadOnlyList<InventoryContainerDto> Items,
    int Total);

public sealed class GetContainersEndpoint(ISender sender) : Endpoint<GetContainersRequest, GetContainersResponse>
{
    public override void Configure()
    {
        Get("inventory/containers");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "List inventory containers with filtering, sorting and paging";
            s.Description = "Returns one row per container in the site inventory or gated out, filtered and sorted server-side.";
        });
    }

    public override async Task HandleAsync(GetContainersRequest request, CancellationToken ct)
    {
        var criteria = new InventorySearchCriteria(
            request.Page,
            request.PageSize,
            request.Search,
            request.Status,
            request.Size,
            request.Type,
            request.Line ?? request.ShippingLine,
            request.Block ?? request.YardBlock,
            request.Hold ?? request.HoldStatus,
            request.Location,
            request.GateInFrom,
            request.GateInTo,
            request.GateOutFrom,
            request.GateOutTo,
            request.DwellMin,
            request.DwellMax,
            request.Customer,
            request.Boe,
            request.Booking,
            request.Truck,
            request.Hazardous,
            request.Reefer,
            request.Sort,
            YardStatuses: NormalizeYardStatuses(request.YardStatus),
            HighRisk: request.HighRisk);

        var result = await sender.Send(new GetInventoryContainersQuery(criteria), ct);
        await Send.OkAsync(new GetContainersResponse(result.Items, result.TotalCount), ct);
    }

    public static IReadOnlyList<string>? NormalizeYardStatuses(string[]? values)
    {
        if (values is null || values.Length == 0)
            return null;

        var list = values
            .SelectMany(v => (v ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return list.Length > 0 ? list : null;
    }
}

public sealed class GetContainerDetailRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
}

public sealed class GetContainerDetailEndpoint(ISender sender) : Endpoint<GetContainerDetailRequest, InventoryContainerDetailDto>
{
    public override void Configure()
    {
        Get("inventory/containers/{containerNo}");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Container 360 detail";
            s.Description = "Returns full container specifications, weights, operational attributes, reefer state, gate visits, and yard location.";
        });
    }

    public override async Task HandleAsync(GetContainerDetailRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetInventoryContainerDetailQuery(request.ContainerNo), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class AddContainerRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
    public string? IsoCode { get; set; }
    public string SizeType { get; set; } = null!;
    public string Line { get; set; } = null!;
    public string FullEmpty { get; set; } = "Full";
    public YardSlotDto? YardSlot { get; set; }
    public string? YardStatus { get; set; }
    public string? CustomerName { get; set; }
    public string? BookingNo { get; set; }
    public int? GrossWeightKg { get; set; }
    public string? SealNo { get; set; }
    public bool? IsHazardous { get; set; }
    public List<CreateHoldRequestDto>? Holds { get; set; }
}

public sealed class AddContainerEndpoint(ISender sender) : Endpoint<AddContainerRequest, InventoryContainerDto>
{
    public override void Configure()
    {
        Post("inventory/containers");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Register a container manually";
            s.Description = "Manually registers a container in the yard. Rejects with 409 Conflict if container is already in yard or yard slot is occupied.";
        });
    }

    public override async Task HandleAsync(AddContainerRequest request, CancellationToken ct)
    {
        var cmd = new AddContainerCommand(new AddContainerRequestDto(
            request.ContainerNo,
            request.SizeType,
            request.Line,
            request.FullEmpty,
            request.YardSlot,
            request.YardStatus,
            request.CustomerName,
            request.BookingNo,
            request.GrossWeightKg,
            request.SealNo,
            request.IsHazardous,
            request.Holds,
            request.IsoCode));

        var result = await sender.Send(cmd, ct);
        await Send.CreatedAtAsync<GetContainerDetailEndpoint>(new { containerNo = result.ContainerNo }, result, cancellation: ct);
    }
}

public sealed class BulkAddContainersRequest : TenantScopedRequest
{
    public string? FileName { get; set; }
    public List<BulkAddContainerItemDto>? Items { get; set; }
}

public sealed class BulkAddContainersEndpoint(ISender sender) : Endpoint<BulkAddContainersRequest, BulkAddContainersResponseDto>
{
    public override void Configure()
    {
        Post("inventory/containers/bulk");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Bulk register containers from Excel upload";
            s.Description = "Validates and persists up to 500 containers independently per row, returning 200 OK with per-row results and writing a single upload audit summary.";
        });
    }

    public override async Task HandleAsync(BulkAddContainersRequest request, CancellationToken ct)
    {
        var cmd = new BulkAddContainersCommand(new BulkAddContainersRequestDto(
            request.FileName,
            request.Items ?? []));

        var result = await sender.Send(cmd, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class EditContainerRequest : TenantScopedRequest
{
    [JsonPropertyName("containerNo")]
    public string NewContainerNo { get; set; } = null!;

    public string? PreviousContainerNo { get; set; }
    public string? Reason { get; set; }
    public string? IsoCode { get; set; }
    public string SizeType { get; set; } = null!;
    public string Line { get; set; } = null!;
    public string FullEmpty { get; set; } = null!;
    public string? CustomerName { get; set; }
    public string? BookingNo { get; set; }
    public string? SealNo { get; set; }
    public int? GrossWeightKg { get; set; }
    public bool? IsHazardous { get; set; }
}

public sealed class EditContainerEndpoint(ISender sender) : Endpoint<EditContainerRequest, InventoryContainerDto>
{
    public override void Configure()
    {
        Put("inventory/containers/{currentContainerNo}");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Edit container details or rename container number";
            s.Description = "Updates container attributes in place, or atomically renames the container number across inventory, gate visits/events, yard tasks, placements, holds, documents, and audit logs.";
        });
    }

    public override async Task HandleAsync(EditContainerRequest request, CancellationToken ct)
    {
        var routeContainerNo = Route<string>("currentContainerNo") ?? string.Empty;

        var cmd = new EditContainerCommand(
            routeContainerNo,
            new EditContainerRequestDto(
                request.NewContainerNo,
                request.PreviousContainerNo,
                request.Reason,
                request.IsoCode,
                request.SizeType,
                request.Line,
                request.FullEmpty,
                request.CustomerName,
                request.BookingNo,
                request.SealNo,
                request.GrossWeightKg,
                request.IsHazardous));

        var result = await sender.Send(cmd, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class StarContainerRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
    public bool Starred { get; set; }
}

public sealed record StarContainerResponse(
    string ContainerNo,
    bool Starred);

public sealed class StarContainerEndpoint(ISender sender) : Endpoint<StarContainerRequest, StarContainerResponse>
{
    public override void Configure()
    {
        Put("inventory/containers/{containerNo}/star");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Star or unstar a container";
            s.Description = "Marks or unmarks a container as starred for the authenticated user.";
        });
    }

    public override async Task HandleAsync(StarContainerRequest request, CancellationToken ct)
    {
        await sender.Send(new StarContainerCommand(request.ContainerNo, request.Starred), ct);
        await Send.OkAsync(new StarContainerResponse(request.ContainerNo, request.Starred), ct);
    }
}

public sealed class ExportContainersRequest : TenantScopedRequest
{
    public string? Search { get; set; }
    public string? Status { get; set; }
    public string? Size { get; set; }
    public string? Type { get; set; }
    public string? Line { get; set; }
    public string? ShippingLine { get; set; }
    public string? Block { get; set; }
    public string? YardBlock { get; set; }
    public string? Hold { get; set; }
    public string? HoldStatus { get; set; }
    public string? Location { get; set; }
    public DateTimeOffset? GateInFrom { get; set; }
    public DateTimeOffset? GateInTo { get; set; }
    public DateTimeOffset? GateOutFrom { get; set; }
    public DateTimeOffset? GateOutTo { get; set; }
    public int? DwellMin { get; set; }
    public int? DwellMax { get; set; }
    public string? Customer { get; set; }
    public string? Boe { get; set; }
    public string? Booking { get; set; }
    public string? Truck { get; set; }
    public string? Hazardous { get; set; }
    public string? Reefer { get; set; }
    public string? Sort { get; set; }
    public string[]? YardStatus { get; set; }
    public bool? HighRisk { get; set; }
}

public sealed class ExportContainersEndpoint(ISender sender) : Endpoint<ExportContainersRequest>
{
    public override void Configure()
    {
        Get("inventory/containers/export");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Export inventory containers to CSV";
            s.Description = "Generates and downloads a CSV of the filtered container collection across all pages.";
        });
    }

    public override async Task HandleAsync(ExportContainersRequest request, CancellationToken ct)
    {
        var criteria = new InventorySearchCriteria(
            1,
            20000,
            request.Search,
            request.Status,
            request.Size,
            request.Type,
            request.Line ?? request.ShippingLine,
            request.Block ?? request.YardBlock,
            request.Hold ?? request.HoldStatus,
            request.Location,
            request.GateInFrom,
            request.GateInTo,
            request.GateOutFrom,
            request.GateOutTo,
            request.DwellMin,
            request.DwellMax,
            request.Customer,
            request.Boe,
            request.Booking,
            request.Truck,
            request.Hazardous,
            request.Reefer,
            request.Sort,
            YardStatuses: GetContainersEndpoint.NormalizeYardStatuses(request.YardStatus));

        var bytes = await sender.Send(new ExportInventoryContainersQuery(criteria), ct);
        var istNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromMinutes(330));
        var fileName = $"dwell-monitoring-{istNow:yyyy-MM-dd}.csv";
        await Send.BytesAsync(bytes, fileName, "text/csv", cancellation: ct);
    }
}
