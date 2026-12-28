using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Containers;

public sealed class SearchContainersRequest
{
    public string Q { get; set; } = string.Empty;
    public int Limit { get; set; } = 10;
}

public sealed class SearchContainersEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<SearchContainersRequest, IReadOnlyList<ContainerSearchResultDto>>
{
    public override void Configure()
    {
        Get("api/containers/search");
        Policies("tasks.view|yard-inventory.view");
        Tags("Containers");
        Summary(s =>
        {
            s.Summary = "Type-ahead search containers";
            s.Description = "Fast case-insensitive search returning containers matching partial number from yard inventory and gate events.";
        });
    }

    public override async Task HandleAsync(SearchContainersRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.SearchContainersAsync(c.ClientId, c.SiteId, r.Q, r.Limit, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetContainerDetailRequest
{
    public string ContainerNo { get; set; } = string.Empty;
}

public sealed class GetContainerDetailEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetContainerDetailRequest, ContainerDetailDto>
{
    public override void Configure()
    {
        Get("api/containers/{containerNo}");
        Policies("tasks.view|yard-inventory.view");
        Tags("Containers");
        Summary(s =>
        {
            s.Summary = "Get full record for one container";
            s.Description = "Returns container details including yard location, active hold, stacked containers above, and gate events.";
        });
    }

    public override async Task HandleAsync(GetContainerDetailRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetContainerDetailAsync(c.ClientId, c.SiteId, r.ContainerNo, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetContainerHoldsRequest
{
    public string ContainerNo { get; set; } = string.Empty;
}

public sealed class GetContainerHoldsEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetContainerHoldsRequest, ContainerHoldsResponse>
{
    public override void Configure()
    {
        Get("api/containers/{containerNo}/holds");
        Policies("tasks.view|yard-inventory.view");
        Tags("Containers");
        Summary(s =>
        {
            s.Summary = "Get active holds on container";
            s.Description = "Returns active holds (e.g. Customs, Shipping Line) with type, reason, and since timestamp.";
        });
    }

    public override async Task HandleAsync(GetContainerHoldsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetContainerHoldsAsync(c.ClientId, c.SiteId, r.ContainerNo, ct);
        await Send.OkAsync(new ContainerHoldsResponse(result), ct);
    }
}

public sealed class GetContainerTasksRequest
{
    public string ContainerNo { get; set; } = string.Empty;
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string? Status { get; set; }
}

public sealed class GetContainerTasksEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetContainerTasksRequest, ContainerTaskHistoryResponse>
{
    public override void Configure()
    {
        Get("api/containers/{containerNo}/tasks");
        Policies("tasks.view|yard-inventory.view");
        Tags("Containers");
        Summary(s =>
        {
            s.Summary = "Get container task history";
            s.Description = "Returns every task ever created for one container (newest first, including cancelled), with full status changes. Returns HTTP 200 with empty array for unknown containers.";
        });
    }

    public override async Task HandleAsync(GetContainerTasksRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        Domain.Enums.YardTaskStatus? parsedStatus = Enum.TryParse<Domain.Enums.YardTaskStatus>(r.Status, true, out var st) ? st : null;
        var result = await service.GetContainerTaskHistoryAsync(c.ClientId, c.SiteId, r.ContainerNo, r.Page, r.PageSize, parsedStatus, ct);
        await Send.OkAsync(result, ct);
    }
}

