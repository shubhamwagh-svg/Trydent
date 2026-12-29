using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class CancelTaskRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class CancelTaskEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<CancelTaskRequest>
{
    public override void Configure()
    {
        Post("api/tasks/{id}/cancel");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Soft cancel a task";
            s.Description = "Sets status to CANCELLED, appends statusHistory entry, keeps record. Returns 409 TASK_FINAL if already completed or cancelled.";
        });
    }

    public override async Task HandleAsync(CancelTaskRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        await service.CancelTaskAsync(c.ClientId, c.SiteId, r.Id, c.UserId.ToString(), ct);
        await Send.OkAsync(new { message = $"Task '{r.Id}' cancelled successfully" }, ct);
    }
}

