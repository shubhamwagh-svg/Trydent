using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class CreateBulkTasksEndpoint(ITaskService service, IRequestContextAccessor ctx)
    : Endpoint<BulkCreateTasksRequest, BulkCreateTasksResponse>
{
    public override void Configure()
    {
        Post("api/tasks/bulk");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Create multiple tasks in bulk from uploaded spreadsheet rows";
            s.Description = "Processes valid uploaded task rows in sequence order with per-row isolation and stores an upload audit record.";
            s.Responses[200] = "Per-row task creation results";
            s.Responses[400] = "Invalid request payload";
        });
    }

    public override async Task HandleAsync(BulkCreateTasksRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var authorizationHeader = HttpContext?.Request.Headers.Authorization.FirstOrDefault();
        var result = await service.CreateBulkTasksAsync(c.ClientId, c.SiteId, c.UserId.ToString(), r, ct, authorizationHeader);
        await Send.OkAsync(result, ct);
    }
}
