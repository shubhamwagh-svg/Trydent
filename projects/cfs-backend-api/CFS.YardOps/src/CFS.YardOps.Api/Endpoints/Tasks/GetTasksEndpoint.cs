using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Enums;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class GetTasksRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Type { get; set; }
    public string? Priority { get; set; }
    public string? Status { get; set; }
    public string? Statuses { get; set; }
    public string? OperatorId { get; set; }
    public bool? Unassigned { get; set; }
    public string? SourceBlock { get; set; }
    public string? LocationBlock { get; set; }
    public string? EquipmentId { get; set; }
    public string? ContainerNo { get; set; }
    public string? Q { get; set; }
    public DateTimeOffset? DueFrom { get; set; }
    public DateTimeOffset? DueTo { get; set; }
    public DateTimeOffset? CreatedFrom { get; set; }
    public DateTimeOffset? CreatedTo { get; set; }
    public string? Sla { get; set; }
    public string? Sort { get; set; }
    public string? View { get; set; }
    public bool? Mine { get; set; }
    public string? Tab { get; set; }
}

public sealed class GetTasksEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<GetTasksRequest, TasksPagedResponse>
{
    public override void Configure()
    {
        Get("api/tasks");
        Policies("tasks.view");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "List tasks with filters, search, sort and pagination";
            s.Description = "Returns paged task items matching filter criteria and scope headers.";
        });
    }

    public override async Task HandleAsync(GetTasksRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();

        TaskType? parsedType = Enum.TryParse<TaskType>(r.Type, true, out var t) ? t : null;
        TaskPriority? parsedPriority = Enum.TryParse<TaskPriority>(r.Priority, true, out var p) ? p : null;
        YardTaskStatus? parsedStatus = Enum.TryParse<YardTaskStatus>(r.Status, true, out var st) ? st : null;
        var parsedStatuses = TaskService.ParseStatuses(r.Statuses);
        SlaState? parsedSla = Enum.TryParse<SlaState>(r.Sla, true, out var sl) ? sl : null;

        var result = await service.GetTasksAsync(
            c.ClientId,
            c.SiteId,
            r.Page,
            r.PageSize,
            parsedType,
            parsedPriority,
            parsedStatus,
            parsedStatuses,
            r.OperatorId,
            r.Unassigned,
            r.SourceBlock,
            r.LocationBlock,
            r.EquipmentId,
            r.ContainerNo,
            r.Q,
            r.DueFrom,
            r.DueTo,
            r.CreatedFrom,
            r.CreatedTo,
            parsedSla,
            r.Sort,
            r.View,
            ct,
            r.Mine,
            c.UserId.ToString("D"),
            c.UserName,
            r.Tab,
            c.UserAliases);

        await Send.OkAsync(result, ct);
    }
}
