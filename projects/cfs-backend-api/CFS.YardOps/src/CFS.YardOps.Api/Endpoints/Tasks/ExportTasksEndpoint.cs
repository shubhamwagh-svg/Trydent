using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Enums;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class ExportTasksRequest
{
    public string Format { get; set; } = "csv";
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
}

public sealed class ExportTasksEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<ExportTasksRequest>
{
    public override void Configure()
    {
        Get("api/tasks/export");
        Policies("tasks.view");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Export filtered tasks to CSV or XLSX";
            s.Description = "Generates and streams a CSV or Excel (.xlsx) export of all matching tasks.";
        });
    }

    public override async Task HandleAsync(ExportTasksRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();

        var normalizedFormat = TaskService.NormalizeExportFormat(r.Format);
        TaskType? parsedType = Enum.TryParse<TaskType>(r.Type, true, out var t) ? t : null;
        TaskPriority? parsedPriority = Enum.TryParse<TaskPriority>(r.Priority, true, out var p) ? p : null;
        YardTaskStatus? parsedStatus = Enum.TryParse<YardTaskStatus>(r.Status, true, out var st) ? st : null;
        var parsedStatuses = TaskService.ParseStatuses(r.Statuses);
        SlaState? parsedSla = Enum.TryParse<SlaState>(r.Sla, true, out var sl) ? sl : null;

        var bytes = await service.ExportTasksAsync(
            c.ClientId,
            c.SiteId,
            normalizedFormat,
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
            ct);

        var isXlsx = normalizedFormat == "xlsx";
        var fileName = $"tasks-export-{DateTime.UtcNow:yyyyMMdd-HHmmss}.{(isXlsx ? "xlsx" : "csv")}";
        var contentType = isXlsx ? TaskExportFormatter.XlsxContentType : TaskExportFormatter.CsvContentType;

        await Send.BytesAsync(
            bytes,
            fileName,
            contentType,
            cancellation: ct);
    }
}
