using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed class CreateLinkedTaskItem
{
    public string Type { get; set; } = "REHANDLE";
    public string Priority { get; set; } = "MEDIUM";
    public string Status { get; set; } = "UNASSIGNED";
    public string ContainerNo { get; set; } = string.Empty;
    public string? ContainerSize { get; set; }
    public string? ContainerType { get; set; }
    public string? IsoCode { get; set; }
    public string? Cycle { get; set; }
    public string? Size { get; set; }
    public string? SizeType { get; set; }

    [JsonPropertyName("container_size")]
    public string? ContainerSizeSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) ContainerSize = value; }
    }

    [JsonPropertyName("size_type")]
    public string? SizeTypeSnake
    {
        get => null;
        set { if (!string.IsNullOrWhiteSpace(value)) SizeType = value; }
    }

    public string? Source { get; set; }
    public string? SourceSlot { get; set; }
    public string? FromSlot { get; set; }
    public string? Destination { get; set; }
    public string? DestinationSlot { get; set; }
    public string? ToSlot { get; set; }
    public double? AiScore { get; set; }
    public string? OverrideSlot { get; set; }
    public string? OverrideReason { get; set; }
    public string? EquipmentId { get; set; }
    public string? OperatorId { get; set; }
    [JsonConverter(typeof(CFS.YardOps.Application.Common.NullableDateTimeOffsetConverter))]
    public DateTimeOffset? Due { get; set; }
    [JsonConverter(typeof(CFS.YardOps.Application.Common.NullableDateTimeOffsetConverter))]
    public DateTimeOffset? PlannedStartTime { get; set; }
    public string? CustomerReference { get; set; }
    public string? MovementCategory { get; set; }
    public string? SpecialHandling { get; set; }
    public string? Notes { get; set; }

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
        !string.IsNullOrWhiteSpace(SourceSlot) ? SourceSlot :
        !string.IsNullOrWhiteSpace(FromSlot) ? FromSlot : null;

    public string GetEffectiveDestination() =>
        !string.IsNullOrWhiteSpace(Destination) ? Destination :
        !string.IsNullOrWhiteSpace(DestinationSlot) ? DestinationSlot :
        !string.IsNullOrWhiteSpace(ToSlot) ? ToSlot : string.Empty;
}

public sealed class CreateLinkedTasksRequest
{
    public string? GroupId { get; set; }
    public string? TargetContainerNo { get; set; }
    public string? Notes { get; set; }
    public CreateLinkedTaskItem? MainTask { get; set; }
    public List<CreateLinkedTaskItem> Tasks { get; set; } = [];

    [JsonPropertyName("subTasks")]
    public List<CreateLinkedTaskItem>? SubTasksAlias
    {
        get => null;
        set { if (value != null && value.Count > 0 && Tasks.Count == 0) Tasks = value; }
    }

    [JsonPropertyName("sub_tasks")]
    public List<CreateLinkedTaskItem>? SubTasksSnakeAlias
    {
        get => null;
        set { if (value != null && value.Count > 0 && Tasks.Count == 0) Tasks = value; }
    }

    public List<CreateLinkedTaskItem> GetEffectiveTaskList()
    {
        var list = new List<CreateLinkedTaskItem>();
        if (Tasks.Count > 0)
        {
            list.AddRange(Tasks);
        }
        if (MainTask != null)
        {
            list.Add(MainTask);
        }
        return list;
    }
}

public sealed class CreateLinkedTasksResponse
{
    public string GroupId { get; set; } = string.Empty;
    public int TotalTasks { get; set; }
    public TaskDto? MainTask { get; set; }
    public IReadOnlyList<TaskDto> Tasks { get; set; } = [];
}
