using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class GetTaskHistoryRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class GetTaskHistoryEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetTaskHistoryRequest, ContainerTaskHistoryItemDto>
{
    public override void Configure()
    {
        Get("api/tasks/{id}/history");
        Policies("tasks.view");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Get status changes of a single task";
            s.Description = "Returns the task record with its full timeline of statusHistory entries.";
        });
    }

    public override async Task HandleAsync(GetTaskHistoryRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetTaskStatusHistoryAsync(c.ClientId, c.SiteId, r.Id, ct);
        await Send.OkAsync(result, ct);
    }
}

