using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Enums;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class BulkAssignRequest
{
    public List<string> Ids { get; set; } = [];
    public string? OperatorId { get; set; }
}

public sealed class BulkAssignEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<BulkAssignRequest, BulkOperationResultDto>
{
    public override void Configure()
    {
        Post("api/tasks/bulk/assign");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Assign multiple tasks to one operator";
            s.Description = "Assigns an operator across multiple tasks and returns per-id results.";
        });
    }

    public override async Task HandleAsync(BulkAssignRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.BulkAssignAsync(c.ClientId, c.SiteId, c.UserId.ToString(), r.Ids, r.OperatorId, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class BulkPriorityRequest
{
    public List<string> Ids { get; set; } = [];
    public string Priority { get; set; } = "MEDIUM";
}

public sealed class BulkPriorityEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<BulkPriorityRequest, BulkOperationResultDto>
{
    public override void Configure()
    {
        Post("api/tasks/bulk/priority");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Update priority across multiple tasks";
            s.Description = "Sets priority across multiple tasks and returns per-id results.";
        });
    }

    public override async Task HandleAsync(BulkPriorityRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var prio = Enum.TryParse<TaskPriority>(r.Priority, true, out var p) ? p : TaskPriority.MEDIUM;
        var result = await service.BulkPriorityAsync(c.ClientId, c.SiteId, c.UserId.ToString(), r.Ids, prio, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class BulkCancelRequest
{
    public List<string> Ids { get; set; } = [];
}

public sealed class BulkCancelEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<BulkCancelRequest, BulkOperationResultDto>
{
    public override void Configure()
    {
        Post("api/tasks/bulk/cancel");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Cancel multiple tasks";
            s.Description = "Cancels multiple tasks and returns per-id results.";
        });
    }

    public override async Task HandleAsync(BulkCancelRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.BulkCancelAsync(c.ClientId, c.SiteId, c.UserId.ToString(), r.Ids, ct);
        await Send.OkAsync(result, ct);
    }
}

