using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.Holds;

public sealed class GetSiteHoldsRequest : TenantScopedRequest
{
    public string? Status { get; set; }
    public string? Search { get; set; }
    public string? Type { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Sort { get; set; }
}

public sealed record GetSiteHoldsResponse(
    IReadOnlyList<ContainerHoldDto> Items,
    int Total,
    int Page,
    int PageSize);

public sealed class GetSiteHoldsEndpoint(ISender sender) : Endpoint<GetSiteHoldsRequest, GetSiteHoldsResponse>
{
    public override void Configure()
    {
        Get("inventory/holds");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read|customs.module.view");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "List holds across site inventory";
            s.Description = "Returns paged holds (active, released, or all) filtered by status, container/ref search, hold type, date range, and sort order.";
        });
    }

    public override async Task HandleAsync(GetSiteHoldsRequest request, CancellationToken ct)
    {
        var page = request.Page > 0 ? request.Page : 1;
        var pageSize = Math.Clamp(request.PageSize > 0 ? request.PageSize : 25, 1, 100);

        var rawTo = HttpContext?.Request.Query["to"].FirstOrDefault();
        var effectiveTo = request.To;
        if (effectiveTo.HasValue && !string.IsNullOrWhiteSpace(rawTo) && !rawTo.Contains('T') && !rawTo.Contains(':'))
        {
            effectiveTo = new DateTimeOffset(
                effectiveTo.Value.Year,
                effectiveTo.Value.Month,
                effectiveTo.Value.Day,
                23,
                59,
                59,
                999,
                effectiveTo.Value.Offset);
        }

        var criteria = new HoldsSearchCriteria(
            Status: request.Status,
            Search: request.Search,
            Type: request.Type,
            From: request.From,
            To: effectiveTo,
            Page: page,
            PageSize: pageSize,
            Sort: request.Sort);

        var result = await sender.Send(new GetInventoryHoldsQuery(criteria), ct);
        await Send.OkAsync(new GetSiteHoldsResponse(result.Items, result.TotalCount, result.Page, result.PageSize), ct);
    }
}

public sealed class GetHoldsSummaryRequest : TenantScopedRequest
{
    public string? Tz { get; set; }
}

public sealed class GetHoldsSummaryEndpoint(ISender sender) : Endpoint<GetHoldsSummaryRequest, HoldsSummaryDto>
{
    public override void Configure()
    {
        Get("inventory/holds/summary");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read|customs.module.view");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Site hold summary KPIs";
            s.Description = "Returns active hold counts, held over 48h, held today, released today, and active holds grouped by type.";
        });
    }

    public override async Task HandleAsync(GetHoldsSummaryRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetInventoryHoldsSummaryQuery(request.Tz), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetHoldsRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
}

public sealed record GetContainerHoldsResponse(
    IReadOnlyList<ContainerHoldDto> Items);

public sealed class GetHoldsEndpoint(ISender sender) : Endpoint<GetHoldsRequest, GetContainerHoldsResponse>
{
    public override void Configure()
    {
        Get("inventory/containers/{containerNo}/holds");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read|customs.module.view");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "List container holds";
            s.Description = "Returns all holds (active and released) recorded against the container, newest first.";
        });
    }

    public override async Task HandleAsync(GetHoldsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetContainerHoldsQuery(request.ContainerNo), ct);
        await Send.OkAsync(new GetContainerHoldsResponse(result), ct);
    }
}

public sealed class CreateHoldRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
    public string? Ref { get; set; }
    public string Type { get; set; } = null!;
    public string Reason { get; set; } = null!;
    public string? Material { get; set; }
    public string? Notes { get; set; }
    public string? Remarks { get; set; }
}

public sealed class CreateHoldEndpoint(ISender sender) : Endpoint<CreateHoldRequest, ContainerHoldDto>
{
    public override void Configure()
    {
        Post("inventory/containers/{containerNo}/holds");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read|yard-inventory.manage|inventory.write|customs.hold.create");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Create a container hold";
            s.Description = "Places a hold on a yard container (Customs Officer only), blocking yard moves and gate-out.";
        });
    }

    public override async Task HandleAsync(CreateHoldRequest request, CancellationToken ct)
    {
        var reqDto = new CreateHoldRequestDto(
            request.Type,
            request.Reason,
            request.Remarks,
            request.Ref,
            request.Material,
            request.Notes);
        var result = await sender.Send(new CreateContainerHoldCommand(request.ContainerNo, reqDto), ct);
        await Send.CreatedAtAsync<GetHoldsEndpoint>(new { containerNo = request.ContainerNo }, result, cancellation: ct);
    }
}

public sealed class ReleaseHoldRequest : TenantScopedRequest
{
    public string HoldId { get; set; } = null!;
    public string? Note { get; set; }
    public string? Remarks { get; set; }
}

public sealed class ReleaseHoldEndpoint(ISender sender) : Endpoint<ReleaseHoldRequest, ContainerHoldDto>
{
    public override void Configure()
    {
        Post("inventory/holds/{holdId}/release");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read|yard-inventory.manage|inventory.write|customs.hold.release");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Release a container hold";
            s.Description = "Releases an active hold by id or ref (Customs Officer only), recording release note, user, and audit log.";
        });
    }

    public override async Task HandleAsync(ReleaseHoldRequest request, CancellationToken ct)
    {
        var body = string.IsNullOrWhiteSpace(request.Note) && string.IsNullOrWhiteSpace(request.Remarks)
            ? null
            : new ReleaseHoldRequestDto(request.Note, request.Remarks);
        var result = await sender.Send(new ReleaseContainerHoldCommand(request.HoldId, body), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class ReleaseHoldByRefRequest : TenantScopedRequest
{
    public string Ref { get; set; } = null!;
    public string? Note { get; set; }
    public string? Remarks { get; set; }
}

public sealed class ReleaseHoldByRefEndpoint(ISender sender) : Endpoint<ReleaseHoldByRefRequest, ContainerHoldDto>
{
    public override void Configure()
    {
        Post("inventory/holds/by-ref/{ref}/release");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read|yard-inventory.manage|inventory.write|customs.hold.release");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Release a container hold by reference";
            s.Description = "Releases an active hold using its reference code (Customs Officer only).";
        });
    }

    public override async Task HandleAsync(ReleaseHoldByRefRequest request, CancellationToken ct)
    {
        var body = string.IsNullOrWhiteSpace(request.Note) && string.IsNullOrWhiteSpace(request.Remarks)
            ? null
            : new ReleaseHoldRequestDto(request.Note, request.Remarks);
        var result = await sender.Send(new ReleaseContainerHoldCommand(request.Ref, body), ct);
        await Send.OkAsync(result, ct);
    }
}
