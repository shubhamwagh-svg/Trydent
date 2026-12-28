using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class GetTaskStatusRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class GetTaskStatusEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetTaskStatusRequest, TaskStatusDto>
{
    public override void Configure()
    {
        Get("api/tasks/{id}/status");
        Policies("tasks.view");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Get current task status";
            s.Description = "Returns lightweight current status, destination, operator, and timestamps for a single task by task ID.";
        });
    }

    public override async Task HandleAsync(GetTaskStatusRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetTaskStatusAsync(c.ClientId, c.SiteId, r.Id, ct);
        await Send.OkAsync(result, ct);
    }
}
