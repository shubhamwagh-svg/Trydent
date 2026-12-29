using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class CreateLinkedTasksEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<CreateLinkedTasksRequest, CreateLinkedTasksResponse>
{
    public override void Configure()
    {
        Post("api/tasks/linked");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Create a linked chain of tasks (with subtasks) in a single transaction";
            s.Description = "Creates multiple linked tasks (e.g. dig-out/rehandle subtasks and target container task) in the same task group with sequential dependencies.";
            s.Responses[201] = "Linked tasks successfully created";
            s.Responses[400] = "Validation error";
            s.Responses[409] = "Dependency or final state conflict";
            s.Responses[422] = "Container on active hold";
        });
    }

    public override async Task HandleAsync(CreateLinkedTasksRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();

        var response = await service.CreateLinkedTasksAsync(
            c.ClientId,
            c.SiteId,
            c.UserId.ToString(),
            r,
            ct);

        var locationId = response.MainTask?.Id ?? response.Tasks.FirstOrDefault()?.Id ?? response.GroupId;
        await Send.CreatedAtAsync<GetTaskDetailEndpoint>(new { id = locationId }, response, cancellation: ct);
    }
}
