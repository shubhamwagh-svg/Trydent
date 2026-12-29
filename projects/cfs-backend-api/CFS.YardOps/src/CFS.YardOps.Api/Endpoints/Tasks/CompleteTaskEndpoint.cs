using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class CompleteTaskRequest
{
    public string Id { get; set; } = string.Empty;
    public int? StepNo { get; set; }
}

public sealed class CompleteTaskEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<CompleteTaskRequest, TaskDto>
{
    public override void Configure()
    {
        Post("api/tasks/{id}/complete");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Complete current step or whole task";
            s.Description = "Advances step state or completes task, automatically unlocking downstream waiting tasks in the cascading chain.";
        });
    }

    public override async Task HandleAsync(CompleteTaskRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var idempotencyKey = HttpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();
        var result = await service.CompleteTaskAsync(
            c.ClientId,
            c.SiteId,
            r.Id,
            c.UserId.ToString(),
            r.StepNo,
            ct,
            idempotencyKey: idempotencyKey);
        await Send.OkAsync(result, ct);
    }
}

