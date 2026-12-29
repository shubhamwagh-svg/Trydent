using System.Text.Json.Serialization;
using CFS.YardOps.Application.Common;

namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed class BulkRejectedRowRequest
{
    public int RowNo { get; set; }
    public string? ContainerNo { get; set; }
    public List<string> Errors { get; set; } = [];
}

public sealed class BulkCreateTaskRowRequest
{
    public int RowNo { get; set; }
    public int Sequence { get; set; }
    public string? Type { get; set; }
    public string? Priority { get; set; }
    public string? Status { get; set; }
    public string? ContainerNo { get; set; }
    public string? ContainerSize { get; set; }
    public string? Size { get; set; }
    public string? SizeType { get; set; }
    public string? ContainerType { get; set; }
    public string? IsoCode { get; set; }
    public string? MovementCategory { get; set; }
    public string? SpecialHandling { get; set; }
    public string? Source { get; set; }
    public string? SourceSlot { get; set; }
    public string? FromSlot { get; set; }
    public string? Destination { get; set; }
    public string? DestinationSlot { get; set; }
    public string? ToSlot { get; set; }
    public string? EquipmentId { get; set; }
    public string? Equipment { get; set; }
    public string? OperatorId { get; set; }
    public string? Operator { get; set; }
    public string? Cycle { get; set; }
    public double? AiScore { get; set; }
    public string? OverrideSlot { get; set; }
    public string? OverrideReason { get; set; }

    [JsonConverter(typeof(NullableDateTimeOffsetConverter))]
    public DateTimeOffset? PlannedStartTime { get; set; }

    [JsonConverter(typeof(NullableDateTimeOffsetConverter))]
    public DateTimeOffset? Due { get; set; }

    public string? CustomerReference { get; set; }
    public string? Notes { get; set; }
    public bool? AutoSuggestDestination { get; set; }
    public string? CargoStatus { get; set; }
    public double? WeightKg { get; set; }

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

    public string? GetRawContainerSize() =>
        !string.IsNullOrWhiteSpace(ContainerSize) ? ContainerSize :
        !string.IsNullOrWhiteSpace(SizeType) ? SizeType :
        !string.IsNullOrWhiteSpace(Size) ? Size : null;

    public string? GetEffectiveSource() =>
        !string.IsNullOrWhiteSpace(Source) ? Source :
        !string.IsNullOrWhiteSpace(SourceSlot) ? SourceSlot :
        !string.IsNullOrWhiteSpace(FromSlot) ? FromSlot : null;

    public string? GetEffectiveDestination() =>
        !string.IsNullOrWhiteSpace(Destination) ? Destination :
        !string.IsNullOrWhiteSpace(DestinationSlot) ? DestinationSlot :
        !string.IsNullOrWhiteSpace(ToSlot) ? ToSlot : null;
}

public sealed class BulkCreateTasksRequest
{
    public string? FileName { get; set; }
    public string? FileContent { get; set; }

    [JsonConverter(typeof(NullableDateTimeOffsetConverter))]
    public DateTimeOffset? UploadedAt { get; set; }

    public int TotalRecords { get; set; }
    public List<BulkRejectedRowRequest> Rejected { get; set; } = [];
    public List<BulkCreateTaskRowRequest> Tasks { get; set; } = [];
}

public sealed record BulkCreateTaskResultDto(
    int RowNo,
    string ContainerNo,
    bool Success,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TaskId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Error = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Destination = null);

public sealed record BulkCreateTasksResponse(
    IReadOnlyList<BulkCreateTaskResultDto> Results);
