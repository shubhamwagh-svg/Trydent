using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record TaskStepDto(
    int No,
    string Label,
    string State,
    DateTimeOffset? CompletedAt);

public sealed record TaskValidationDto(
    string Code,
    string Label,
    bool Passed);

public sealed record TaskChainItemDto(
    string Id,
    string Status,
    string ContainerNo,
    string Destination,
    bool Unlocked,
    string? BlockedByStep);

public sealed record TaskDto(
    string Id,
    string Type,
    string Priority,
    string Status,
    string ContainerNo,
    string Source,
    string Destination,
    string? EquipmentId,
    string? OperatorId,
    string? OperatorName,
    DateTimeOffset? Due,
    string Sla,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset UpdatedAt,
    string SiteId,
    string ClientId,
    string? Notes,
    string? GroupId,
    IReadOnlyList<string> DependsOn,
    string? OverrideReason,
    double? AiScore,
    DateTimeOffset? CompletedAt = null,
    int? TaskCount = null,
    string? ContainerSize = null,
    string? Cycle = null,
    string? ContainerType = null,
    string? IsoCode = null,
    IReadOnlyList<TaskDto>? SubTasks = null,
    DateTimeOffset? PlannedStartTime = null,
    string? CustomerReference = null,
    string? MovementCategory = null,
    string? SpecialHandling = null);

public sealed record DropTaskLocationDto(
    string TaskId,
    string ContainerNo,
    string ContainerSize,
    string Cycle,
    string Location,
    string TaskType,
    int TierNo,
    string Status,
    string Priority,
    string Source,
    string? EquipmentId,
    string? OperatorName,
    DateTimeOffset? Due,
    DateTimeOffset CreatedAt);

public sealed record StatusHistoryEntryDto(
    DateTimeOffset At,
    string? From,
    string To,
    string ChangedBy);

public sealed record TaskDetailDto(
    string Id,
    string Type,
    string Priority,
    string Status,
    string ContainerNo,
    string Source,
    string Destination,
    string? EquipmentId,
    string? OperatorId,
    string? OperatorName,
    DateTimeOffset? Due,
    string Sla,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset UpdatedAt,
    string SiteId,
    string ClientId,
    string? Notes,
    string? GroupId,
    IReadOnlyList<string> DependsOn,
    string? OverrideReason,
    double? AiScore,
    IReadOnlyList<TaskStepDto> Steps,
    IReadOnlyList<TaskValidationDto> Validations,
    IReadOnlyList<TaskChainItemDto> Chain,
    DateTimeOffset? CompletedAt = null,
    IReadOnlyList<StatusHistoryEntryDto>? StatusHistory = null,
    string? ContainerSize = null,
    string? Cycle = null,
    string? ContainerType = null,
    string? IsoCode = null,
    IReadOnlyList<TaskDto>? SubTasks = null,
    DateTimeOffset? PlannedStartTime = null,
    string? CustomerReference = null,
    string? MovementCategory = null,
    string? SpecialHandling = null);

public sealed record ContainerTaskHistoryItemDto(
    string Id,
    string Type,
    string Status,
    string Source,
    string Destination,
    string? OperatorId,
    string? OperatorName,
    string? EquipmentId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<StatusHistoryEntryDto> StatusHistory);

public sealed record ContainerTaskHistoryResponse(
    string ContainerNo,
    int TotalCount,
    IReadOnlyList<ContainerTaskHistoryItemDto> Items);

public sealed record TasksPagedResponse(
    IReadOnlyList<TaskDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record TaskSummaryTrendsDto(
    double Total,
    double InProgress,
    double Completed,
    double Failed);

public sealed record TaskSummaryDto(
    int Total,
    IReadOnlyDictionary<string, int> ByStatus,
    IReadOnlyDictionary<string, int> ByType,
    IReadOnlyDictionary<string, int> ByPriority,
    IReadOnlyDictionary<string, int> BySla,
    TaskSummaryTrendsDto? Trend);

public sealed record BulkItemResultDto(
    string Id,
    bool Success,
    string Message,
    string? Code = null);

public sealed record BulkOperationResultDto(
    IReadOnlyList<BulkItemResultDto> Results);

public sealed record TaskStatusDto(
    string Id,
    string Status,
    string Type,
    string Priority,
    string ContainerNo,
    string Source,
    string Destination,
    string? OperatorId,
    string? OperatorName,
    string? EquipmentId,
    string Sla,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt);

