using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Cascading;

public sealed class CascadingPlanRequest
{
    public string ContainerNo { get; set; } = string.Empty;
}

public sealed class CascadingPlanEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<CascadingPlanRequest, CascadingPlanDto>
{
    public override void Configure()
    {
        Post("api/tasks/cascading/plan");
        Policies("tasks.view|tasks.manage");
        Tags("Cascading");
        Summary(s =>
        {
            s.Summary = "Preview cascading dig-out chain without creating tasks";
            s.Description = "Calculates blocking containers in dig-out order and returns the sequential move steps.";
        });
    }

    public override async Task HandleAsync(CascadingPlanRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetCascadingPlanAsync(c.ClientId, c.SiteId, r.ContainerNo, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class CreateCascadingChainRequest
{
    public string TargetContainerNo { get; set; } = string.Empty;
}

public sealed class CreateCascadingChainEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<CreateCascadingChainRequest, TaskGroupDetailsDto>
{
    public override void Configure()
    {
        Post("api/tasks/cascading");
        Policies("tasks.manage");
        Tags("Cascading");
        Summary(s =>
        {
            s.Summary = "Create entire cascading task chain";
            s.Description = "Creates all dig-out tasks and target container task grouped under a single groupId in execution order.";
        });
    }

    public override async Task HandleAsync(CreateCascadingChainRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.CreateCascadingChainAsync(c.ClientId, c.SiteId, r.TargetContainerNo, c.UserId.ToString(), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetTaskGroupRequest
{
    public string GroupId { get; set; } = string.Empty;
}

public sealed class GetTaskGroupEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetTaskGroupRequest, TaskGroupDetailsDto>
{
    public override void Configure()
    {
        Get("api/tasks/groups/{groupId}");
        Policies("tasks.view");
        Tags("Cascading");
        Summary(s =>
        {
            s.Summary = "Get cascading chain with lock states";
            s.Description = "Returns all tasks belonging to a groupId, indicating which tasks are unlocked or blocked.";
        });
    }

    public override async Task HandleAsync(GetTaskGroupRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetTaskGroupAsync(c.ClientId, c.SiteId, r.GroupId, ct);
        await Send.OkAsync(result, ct);
    }
}

