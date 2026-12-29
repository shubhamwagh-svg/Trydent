using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Enums;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class UpdateTaskStatusRequest
{
    public string Id { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? OperatorId { get; set; }
}

public sealed class UpdateTaskStatusEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<UpdateTaskStatusRequest, TaskDto>
{
    public override void Configure()
    {
        Post("api/tasks/{id}/status");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Change task status (Kanban drag and drop)";
            s.Description = "Updates status. Moving to ASSIGNED or IN_PROGRESS requires an operator; moving to UNASSIGNED clears it.";
        });
    }

    public override async Task HandleAsync(UpdateTaskStatusRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        if (!Enum.TryParse<YardTaskStatus>(r.Status, true, out var status))
        {
            ThrowError("Invalid status value.");
        }

        var idempotencyKey = HttpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();

        var result = await service.UpdateStatusAsync(
            c.ClientId,
            c.SiteId,
            r.Id,
            c.UserId.ToString(),
            status,
            r.OperatorId,
            ct,
            fallbackOperatorName: c.UserName,
            idempotencyKey: idempotencyKey,
            userAliases: c.UserAliases);

        await Send.OkAsync(result, ct);
    }
}
