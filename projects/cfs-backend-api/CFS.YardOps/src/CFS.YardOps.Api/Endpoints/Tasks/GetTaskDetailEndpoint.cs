using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class GetTaskDetailRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class GetTaskDetailEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetTaskDetailRequest, TaskDetailDto>
{
    public override void Configure()
    {
        Get("api/tasks/{id}");
        Policies("tasks.view");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Get task detail";
            s.Description = "Returns full task detail with 3 execution steps, 5 validations, and linked-task chain.";
        });
    }

    public override async Task HandleAsync(GetTaskDetailRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetTaskDetailAsync(c.ClientId, c.SiteId, r.Id, ct);
        await Send.OkAsync(result, ct);
    }
}

