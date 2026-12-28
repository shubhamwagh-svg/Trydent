using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class GetDropTasksWithLocationRequest
{
    public string? Status { get; set; }
    public string? ContainerNo { get; set; }
}

public sealed class GetDropTasksWithLocationEndpoint(ITaskService service, IRequestContextAccessor ctx)
    : Endpoint<GetDropTasksWithLocationRequest, IReadOnlyList<DropTaskLocationDto>>
{
    public override void Configure()
    {
        Get("api/tasks/drop-locations");
        Policies("tasks.view");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Get drop tasks with assigned yard location, cycle, tier number and container size";
            s.Description = "Returns a list of DROP tasks that have a yard location, including containerNo, containerSize, cycle, location, taskType, and tierNo.";
        });
    }

    public override async Task HandleAsync(GetDropTasksWithLocationRequest req, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.GetDropTasksWithLocationAsync(c.ClientId, c.SiteId, req.Status, req.ContainerNo, ct);
        await Send.OkAsync(result, ct);
    }
}
