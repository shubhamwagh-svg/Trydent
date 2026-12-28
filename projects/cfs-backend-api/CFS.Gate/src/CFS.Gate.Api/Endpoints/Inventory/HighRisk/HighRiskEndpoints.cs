using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Inventory.HighRisk;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Inventory.HighRisk;

public sealed class ListHighRiskRequest : TenantScopedRequest
{
    public string? Q { get; set; }
    public string? Category { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public bool? IncludeInactive { get; set; }
    public int? Page { get; set; }
    public int? PageSize { get; set; }
}

public sealed class GetHighRiskContainerRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = string.Empty;
    public bool? IncludeInactive { get; set; }
}

public sealed class HighRiskUpsertEndpointRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Subject { get; set; }
    public List<string> Emails { get; set; } = [];
    public string? Notes { get; set; }
}

public sealed class HighRiskLogsEndpointRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = string.Empty;
    public int? Page { get; set; }
    public int? PageSize { get; set; }
}

public sealed class HighRiskAlertDeliveriesEndpointRequest : TenantScopedRequest
{
    public string? ContainerNo { get; set; }
    public string? Status { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public int? Page { get; set; }
    public int? PageSize { get; set; }
}

public sealed class HighRiskInternalEventEndpointRequest : TenantScopedRequest
{
    public string ContainerNo { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string? Actor { get; set; }
    public DateTimeOffset? OccurredAt { get; set; }
    public string? Location { get; set; }
}

public sealed class ListHighRiskContainersEndpoint(ISender sender)
    : Endpoint<ListHighRiskRequest, HighRiskListResponseDto>
{
    public override void Configure()
    {
        Get("inventory/high-risk");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("HighRisk");
        Summary(s => s.Summary = "List High Risk containers with filters and summary counts");
    }

    public override async Task HandleAsync(ListHighRiskRequest r, CancellationToken ct)
    {
        var result = await sender.Send(
            new ListHighRiskContainersQuery(
                r.Q,
                r.Category,
                r.From,
                r.To,
                r.IncludeInactive ?? false,
                r.Page ?? 1,
                r.PageSize ?? 25),
            ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class HighRiskLookupRequest : TenantScopedRequest
{
}

public sealed class GetHighRiskLookupEndpoint(ISender sender)
    : Endpoint<HighRiskLookupRequest, HighRiskLookupResponseDto>
{
    public override void Configure()
    {
        Get("inventory/high-risk/lookup");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("HighRisk");
        Summary(s => s.Summary = "Fast lookup of active High Risk container numbers");
    }

    public override async Task HandleAsync(HighRiskLookupRequest r, CancellationToken ct)
    {
        var result = await sender.Send(new GetHighRiskLookupQuery(), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetHighRiskAlertDeliveriesEndpoint(ISender sender)
    : Endpoint<HighRiskAlertDeliveriesEndpointRequest, HighRiskAlertDeliveriesResponseDto>
{
    public override void Configure()
    {
        Get("inventory/high-risk/alerts/logs");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("HighRisk");
        Summary(s => s.Summary = "Get High Risk email alert delivery logs");
    }

    public override async Task HandleAsync(HighRiskAlertDeliveriesEndpointRequest r, CancellationToken ct)
    {
        var result = await sender.Send(
            new GetHighRiskAlertDeliveriesQuery(r.ContainerNo, r.Status, r.From, r.To, r.Page ?? 1, r.PageSize ?? 25),
            ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetHighRiskContainerEndpoint(ISender sender)
    : Endpoint<GetHighRiskContainerRequest, HighRiskContainerDto>
{
    public override void Configure()
    {
        Get("inventory/high-risk/{containerNo}");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("HighRisk");
        Summary(s => s.Summary = "Get one High Risk container with its audit and alert logs");
    }

    public override async Task HandleAsync(GetHighRiskContainerRequest r, CancellationToken ct)
    {
        var result = await sender.Send(new GetHighRiskContainerQuery(r.ContainerNo, r.IncludeInactive ?? false), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class AddHighRiskContainerEndpoint(ISender sender)
    : Endpoint<HighRiskUpsertEndpointRequest, HighRiskContainerDto>
{
    public override void Configure()
    {
        Post("inventory/high-risk");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("HighRisk");
        Summary(s => s.Summary = "Flag a container as High Risk (or reactivate previously removed)");
    }

    public override async Task HandleAsync(HighRiskUpsertEndpointRequest r, CancellationToken ct)
    {
        var result = await sender.Send(
            new AddHighRiskContainerCommand(r.ContainerNo, r.Category, r.Subject, r.Emails ?? [], r.Notes),
            ct);
        await Send.CreatedAtAsync<GetHighRiskContainerEndpoint>(new { containerNo = result.ContainerNo }, result, cancellation: ct);
    }
}

public sealed class UpdateHighRiskContainerEndpoint(ISender sender)
    : Endpoint<HighRiskUpsertEndpointRequest, HighRiskContainerDto>
{
    public override void Configure()
    {
        Put("inventory/high-risk/{containerNo}");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("HighRisk");
        Summary(s => s.Summary = "Update High Risk container category, subject, emails, or notes");
    }

    public override async Task HandleAsync(HighRiskUpsertEndpointRequest r, CancellationToken ct)
    {
        var result = await sender.Send(
            new UpdateHighRiskContainerCommand(r.ContainerNo, r.Category, r.Subject, r.Emails ?? [], r.Notes),
            ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class RemoveHighRiskContainerEndpoint(ISender sender)
    : Endpoint<GetHighRiskContainerRequest>
{
    public override void Configure()
    {
        Delete("inventory/high-risk/{containerNo}");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write");
        Tags("HighRisk");
        Summary(s => s.Summary = "Soft-delete a container from active High Risk list");
    }

    public override async Task HandleAsync(GetHighRiskContainerRequest r, CancellationToken ct)
    {
        await sender.Send(new RemoveHighRiskContainerCommand(r.ContainerNo), ct);
        await Send.NoContentAsync(ct);
    }
}

public sealed class GetHighRiskContainerLogsEndpoint(ISender sender)
    : Endpoint<HighRiskLogsEndpointRequest, HighRiskLogsResponseDto>
{
    public override void Configure()
    {
        Get("inventory/high-risk/{containerNo}/logs");
        AuthSchemes("Bearer");
        Policies("yard-inventory.view|inventory.read");
        Tags("HighRisk");
        Summary(s => s.Summary = "Get paginated audit and alert logs for a High Risk container");
    }

    public override async Task HandleAsync(HighRiskLogsEndpointRequest r, CancellationToken ct)
    {
        var result = await sender.Send(new GetHighRiskContainerLogsQuery(r.ContainerNo, r.Page ?? 1, r.PageSize ?? 25), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class TriggerHighRiskInternalEventEndpoint(
    IHighRiskActivityTriggerService triggerService,
    IRequestContextAccessor ctx)
    : Endpoint<HighRiskInternalEventEndpointRequest>
{
    public override void Configure()
    {
        Post("inventory/high-risk/internal/events");
        AuthSchemes("Bearer");
        Policies("yard-inventory.manage|inventory.write|tasks.manage|yard-events.manage");
        Tags("HighRisk");
        Summary(s => s.Summary = "Internal cross-service trigger for High Risk container events (YardOps)");
    }

    public override async Task HandleAsync(HighRiskInternalEventEndpointRequest r, CancellationToken ct)
    {
        RequestContext c;
        try
        {
            c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        }
        catch (CFS.Gate.Application.Common.Exceptions.ForbiddenException)
        {
            c = ctx.GetRequiredContext(GatePermissions.GateEventsCreate);
        }

        var actor = string.IsNullOrWhiteSpace(r.Actor) ? ctx.GetUserName() : r.Actor.Trim();
        var authHeader = ctx.GetAuthorizationHeader();

        await triggerService.NotifyIfHighRiskAsync(
            new HighRiskActivityEventNotification(
                c.ClientId,
                c.SiteId,
                r.ContainerNo,
                r.EventType,
                r.Details,
                actor,
                r.OccurredAt ?? DateTimeOffset.UtcNow,
                r.Location,
                authHeader),
            ct);

        await Send.OkAsync(new { triggered = true }, ct);
    }
}
