using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Enums;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Tasks;

public sealed class OverrideSlotInput
{
    public string? Slot { get; set; }
    public string? Reason { get; set; }
}

public sealed class CreateTaskRequest
{
    public string Type { get; set; } = "DROP";
    public string Priority { get; set; } = "MEDIUM";
    public string Status { get; set; } = "UNASSIGNED";
    public string ContainerNo { get; set; } = string.Empty;
    public string? ContainerSize { get; set; }
    public string? ContainerType { get; set; }
    public string? IsoCode { get; set; }
    public string? Cycle { get; set; }
    public string? Size { get; set; }
    public string? SizeType { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("container_size")]
    public string? ContainerSizeSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) ContainerSize = value; }
    }

    [System.Text.Json.Serialization.JsonPropertyName("size_type")]
    public string? SizeTypeSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) SizeType = value; }
    }

    public string? Source { get; set; }
    public string? SourceSlot { get; set; }
    public string? FromSlot { get; set; }
    public string? From { get; set; }
    public string? Destination { get; set; }
    public string? DestinationSlot { get; set; }
    public string? ToSlot { get; set; }
    public string? To { get; set; }
    public double? AiScore { get; set; }
    public OverrideSlotInput? Override { get; set; }
    public string? EquipmentId { get; set; }
    public string? Equipment { get; set; }
    public string? OperatorId { get; set; }
    public string? Operator { get; set; }
    [System.Text.Json.Serialization.JsonConverter(typeof(CFS.YardOps.Application.Common.NullableDateTimeOffsetConverter))]
    public DateTimeOffset? Due { get; set; }
    [System.Text.Json.Serialization.JsonConverter(typeof(CFS.YardOps.Application.Common.NullableDateTimeOffsetConverter))]
    public DateTimeOffset? PlannedStartTime { get; set; }
    public string? CustomerReference { get; set; }
    public string? MovementCategory { get; set; }
    public string? SpecialHandling { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }
    public bool AutoSuggestDestination { get; set; }
    public string? CargoStatus { get; set; }
    public double? WeightKg { get; set; }

    public string? GetEffectiveContainerSize()
    {
        var raw = !string.IsNullOrWhiteSpace(ContainerSize) ? ContainerSize :
                  !string.IsNullOrWhiteSpace(SizeType) ? SizeType :
                  !string.IsNullOrWhiteSpace(Size) ? Size : null;
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim().ToUpperInvariant();
        if (s.Contains("45")) return "45FT";
        if (s.Contains("40")) return "40FT";
        if (s.Contains("20")) return "20FT";
        return s;
    }

    public string? GetEffectiveSource() =>
        !string.IsNullOrWhiteSpace(Source) ? Source :
        !string.IsNullOrWhiteSpace(From) ? From :
        !string.IsNullOrWhiteSpace(SourceSlot) ? SourceSlot :
        !string.IsNullOrWhiteSpace(FromSlot) ? FromSlot : null;

    public string GetEffectiveDestination() =>
        !string.IsNullOrWhiteSpace(Destination) ? Destination :
        !string.IsNullOrWhiteSpace(To) ? To :
        !string.IsNullOrWhiteSpace(DestinationSlot) ? DestinationSlot :
        !string.IsNullOrWhiteSpace(ToSlot) ? ToSlot : string.Empty;

    public string? GetEffectiveEquipmentId() =>
        !string.IsNullOrWhiteSpace(EquipmentId) ? EquipmentId : Equipment;

    public string? GetEffectiveNotes() =>
        string.IsNullOrWhiteSpace(Reason)
            ? Notes
            : (string.IsNullOrWhiteSpace(Notes) ? Reason.Trim() : $"{Reason.Trim()} - {Notes.Trim()}");
}

public sealed class CreateTaskResponse
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Priority { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string ContainerNo { get; set; } = string.Empty;
    public string? ContainerSize { get; set; }
    public string? ContainerType { get; set; }
    public string? IsoCode { get; set; }
    public string? Cycle { get; set; }
    public string Source { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string? EquipmentId { get; set; }
    public string? OperatorId { get; set; }
    public string? OperatorName { get; set; }
    public DateTimeOffset? Due { get; set; }
    public string Sla { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; }
    public string SiteId { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string? GroupId { get; set; }
    public IReadOnlyList<string> DependsOn { get; set; } = [];
    public string? OverrideReason { get; set; }
    public double? AiScore { get; set; }
    public DateTimeOffset? PlannedStartTime { get; set; }
    public string? CustomerReference { get; set; }
    public string? MovementCategory { get; set; }
    public string? SpecialHandling { get; set; }
    public IReadOnlyList<TaskDto>? LinkedTasks { get; set; }
}

public sealed class CreateTaskEndpoint(ITaskService service, IRequestContextAccessor ctx) : Endpoint<CreateTaskRequest, CreateTaskResponse>
{
    public override void Configure()
    {
        Post("api/tasks");
        Policies("tasks.manage");
        Tags("Tasks");
        Summary(s =>
        {
            s.Summary = "Create a new task and its cascading dig-out tasks";
            s.Description = "Creates a new movement task. If blocking containers exist above the target container, dig-out tasks are created automatically in the same transaction.";
            s.Responses[201] = "Task successfully created";
            s.Responses[400] = "Validation error";
            s.Responses[409] = "Dependency or final state conflict";
            s.Responses[422] = "Container on active hold";
        });
    }

    public override async Task HandleAsync(CreateTaskRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();

        var type = Enum.TryParse<TaskType>(r.Type, true, out var t) ? t : TaskType.DROP;
        var priority = Enum.TryParse<TaskPriority>(r.Priority, true, out var p) ? p : TaskPriority.MEDIUM;
        var status = Enum.TryParse<YardTaskStatus>(r.Status, true, out var st) ? st : YardTaskStatus.UNASSIGNED;

        var (mainTask, linkedTasks) = await service.CreateTaskAsync(
            c.ClientId,
            c.SiteId,
            c.UserId.ToString(),
            type,
            priority,
            status,
            r.ContainerNo,
            r.GetEffectiveDestination(),
            r.AiScore,
            r.Override?.Slot,
            r.Override?.Reason,
            r.GetEffectiveEquipmentId(),
            r.OperatorId,
            r.Due,
            r.GetEffectiveNotes(),
            r.GetEffectiveSource(),
            ct,
            r.GetEffectiveContainerSize(),
            r.Cycle,
            r.ContainerType,
            r.IsoCode,
            r.PlannedStartTime,
            r.CustomerReference,
            r.MovementCategory,
            r.SpecialHandling,
            operatorNameOverride: !string.IsNullOrWhiteSpace(r.Operator) ? r.Operator : (status == YardTaskStatus.COMPLETED ? c.UserName : null),
            fallbackOperatorId: status == YardTaskStatus.COMPLETED ? c.UserId.ToString("D") : null,
            autoSuggestDestination: r.AutoSuggestDestination,
            cargoStatus: r.CargoStatus,
            weightKg: r.WeightKg,
            authorizationHeader: HttpContext?.Request.Headers.Authorization.FirstOrDefault());

        var response = new CreateTaskResponse
        {
            Id = mainTask.Id,
            Type = mainTask.Type,
            Priority = mainTask.Priority,
            Status = mainTask.Status,
            ContainerNo = mainTask.ContainerNo,
            ContainerSize = mainTask.ContainerSize,
            ContainerType = mainTask.ContainerType,
            IsoCode = mainTask.IsoCode,
            Cycle = mainTask.Cycle,
            Source = mainTask.Source,
            Destination = mainTask.Destination,
            EquipmentId = mainTask.EquipmentId,
            OperatorId = mainTask.OperatorId,
            OperatorName = mainTask.OperatorName,
            Due = mainTask.Due,
            Sla = mainTask.Sla,
            CreatedAt = mainTask.CreatedAt,
            CreatedBy = mainTask.CreatedBy,
            UpdatedAt = mainTask.UpdatedAt,
            SiteId = mainTask.SiteId,
            ClientId = mainTask.ClientId,
            Notes = mainTask.Notes,
            GroupId = mainTask.GroupId,
            DependsOn = mainTask.DependsOn,
            OverrideReason = mainTask.OverrideReason,
            AiScore = mainTask.AiScore,
            PlannedStartTime = mainTask.PlannedStartTime,
            CustomerReference = mainTask.CustomerReference,
            MovementCategory = mainTask.MovementCategory,
            SpecialHandling = mainTask.SpecialHandling,
            LinkedTasks = linkedTasks.Count > 0 ? linkedTasks : null
        };

        await Send.CreatedAtAsync<GetTaskDetailEndpoint>(new { id = mainTask.Id }, response, cancellation: ct);
    }
}

