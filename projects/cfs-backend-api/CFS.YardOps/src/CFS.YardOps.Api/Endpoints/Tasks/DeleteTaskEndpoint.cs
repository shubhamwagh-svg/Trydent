using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class DeleteTaskRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class DeleteTaskEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<DeleteTaskRequest>
{
    public override void Configure()
    {
        Delete("api/tasks/{id}");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Cancel and remove task";
            s.Description = "Cancels task and archives it for audit retention. Refuses completed tasks.";
        });
    }

    public override async Task HandleAsync(DeleteTaskRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        await service.CancelTaskAsync(c.ClientId, c.SiteId, r.Id, c.UserId.ToString(), ct);
        await Send.NoContentAsync(ct);
    }
}

