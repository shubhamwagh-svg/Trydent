using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.PhotosAlertsAudit;

public sealed class GetPhotosRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
}

public sealed class GetPhotosEndpoint(ISender sender) : Endpoint<GetPhotosRequest, IReadOnlyList<ContainerPhotoDto>>
{
    public override void Configure()
    {
        Get("inventory/containers/{containerNo}/photos");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Container photos across gate and yard";
            s.Description = "Returns all camera capture photos across stays for the container grouped by Gate In, Gate Out, Yard, Damage, or Inspection.";
        });
    }

    public override async Task HandleAsync(GetPhotosRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetContainerPhotosQuery(request.ContainerNo), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetAlertsRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
}

public sealed class GetAlertsEndpoint(ISender sender) : Endpoint<GetAlertsRequest, IReadOnlyList<ContainerAlertDto>>
{
    public override void Configure()
    {
        Get("inventory/containers/{containerNo}/alerts");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Alerts raised for container";
            s.Description = "Returns dwell alerts, customs hold alerts, and operational flags for the container.";
        });
    }

    public override async Task HandleAsync(GetAlertsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetContainerAlertsQuery(request.ContainerNo), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetAuditRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = null!;
}

public sealed class GetAuditEndpoint(ISender sender) : Endpoint<GetAuditRequest, IReadOnlyList<ContainerAuditDto>>
{
    public override void Configure()
    {
        Get("inventory/containers/{containerNo}/audit");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Container audit trail";
            s.Description = "Returns complete audit history of all writes (gate events, moves, holds, document actions) ordered newest first.";
        });
    }

    public override async Task HandleAsync(GetAuditRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new GetContainerAuditQuery(request.ContainerNo), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetContainerHistoryReportRequest : TenantScopedRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Q { get; set; }
    public string? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}

public sealed class GetContainerHistoryReportEndpoint(ISender sender)
    : Endpoint<GetContainerHistoryReportRequest, PagedResult<ContainerHistoryReportItemDto>>
{
    public override void Configure()
    {
        Get("inventory/containers/history");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("Inventory");
        Summary(s =>
        {
            s.Summary = "Unified container history report across Gate In/Out, Yard drops, and inventory audits";
            s.Description = "Returns paged containers with chronological movement steps (excluding PICK) and holds/edits/document changes.";
        });
    }

    public override async Task HandleAsync(GetContainerHistoryReportRequest req, CancellationToken ct)
    {
        var result = await sender.Send(
            new GetContainerHistoryReportQuery(req.From, req.To, req.Q, req.Status, req.Page, req.PageSize),
            ct);
        await Send.OkAsync(result, ct);
    }
}
