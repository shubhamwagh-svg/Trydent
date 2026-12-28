using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Application.Tasks.Services;

public interface ITaskService
{
    // Tasks
    Task<TasksPagedResponse> GetTasksAsync(
        Guid clientId,
        Guid siteId,
        int page,
        int pageSize,
        TaskType? type,
        TaskPriority? priority,
        YardTaskStatus? status,
        string? operatorId,
        bool? unassigned,
        string? sourceBlock,
        string? locationBlock,
        string? equipmentId,
        string? containerNo,
        string? q,
        DateTimeOffset? dueFrom,
        DateTimeOffset? dueTo,
        SlaState? sla,
        string? sort,
        string? view,
        CancellationToken ct);

    Task<TasksPagedResponse> GetTasksAsync(
        Guid clientId,
        Guid siteId,
        int page,
        int pageSize,
        TaskType? type,
        TaskPriority? priority,
        YardTaskStatus? status,
        IReadOnlyList<YardTaskStatus>? statuses,
        string? operatorId,
        bool? unassigned,
        string? sourceBlock,
        string? locationBlock,
        string? equipmentId,
        string? containerNo,
        string? q,
        DateTimeOffset? dueFrom,
        DateTimeOffset? dueTo,
        DateTimeOffset? createdFrom,
        DateTimeOffset? createdTo,
        SlaState? sla,
        string? sort,
        string? view,
        CancellationToken ct,
        bool? mine = null,
        string? currentUserId = null,
        string? currentUserName = null,
        string? tab = null,
        IReadOnlyList<string>? userAliases = null);

    Task<IReadOnlyList<DropTaskLocationDto>> GetDropTasksWithLocationAsync(
        Guid clientId,
        Guid siteId,
        string? status,
        string? containerNo,
        CancellationToken ct);

    Task<TaskDetailDto> GetTaskDetailAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct);

    Task<TaskStatusDto> GetTaskStatusAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct);

    Task<(TaskDto MainTask, IReadOnlyList<TaskDto> LinkedTasks)> CreateTaskAsync(
        Guid clientId,
        Guid siteId,
        string createdBy,
        TaskType type,
        TaskPriority priority,
        YardTaskStatus status,
        string containerNo,
        string? destination,
        double? aiScore,
        string? overrideSlot,
        string? overrideReason,
        string? equipmentId,
        string? operatorId,
        DateTimeOffset? due,
        string? notes,
        string? source,
        CancellationToken ct,
        string? containerSize = null,
        string? cycle = null,
        string? containerType = null,
        string? isoCode = null,
        DateTimeOffset? plannedStartTime = null,
        string? customerReference = null,
        string? movementCategory = null,
        string? specialHandling = null,
        string? operatorNameOverride = null,
        string? fallbackOperatorId = null,
        bool autoSuggestDestination = false,
        string? cargoStatus = null,
        double? weightKg = null,
        string? authorizationHeader = null);

    Task<ManualMoveResponse> CreateManualMoveAsync(
        Guid clientId,
        Guid siteId,
        string userId,
        string? userName,
        CreateManualMoveRequest request,
        CancellationToken ct);

    Task<BulkCreateTasksResponse> CreateBulkTasksAsync(
        Guid clientId,
        Guid siteId,
        string createdBy,
        BulkCreateTasksRequest request,
        CancellationToken ct,
        string? authorizationHeader = null);

    Task<CreateLinkedTasksResponse> CreateLinkedTasksAsync(
        Guid clientId,
        Guid siteId,
        string createdBy,
        CreateLinkedTasksRequest request,
        CancellationToken ct);

    Task<TaskDto> PatchTaskAsync(
        Guid clientId,
        Guid siteId,
        string taskId,
        string performedBy,
        TaskPriority? priority,
        string? operatorId,
        string? equipmentId,
        DateTimeOffset? due,
        string? notes,
        string? source,
        string? destination,
        CancellationToken ct,
        string? containerSize = null,
        string? cycle = null,
        string? containerType = null,
        string? isoCode = null,
        string? status = null);

    Task<TaskDto> UpdateStatusAsync(
        Guid clientId,
        Guid siteId,
        string taskId,
        string performedBy,
        YardTaskStatus status,
        string? operatorId,
        CancellationToken ct,
        string? fallbackOperatorName = null,
        string? idempotencyKey = null,
        IReadOnlyList<string>? userAliases = null);

    Task<TaskDto> CompleteTaskAsync(
        Guid clientId,
        Guid siteId,
        string taskId,
        string performedBy,
        int? stepNo,
        CancellationToken ct,
        string? idempotencyKey = null);

    Task CancelTaskAsync(Guid clientId, Guid siteId, string taskId, string performedBy, CancellationToken ct);

    Task<BulkOperationResultDto> BulkAssignAsync(Guid clientId, Guid siteId, string performedBy, IReadOnlyList<string> ids, string? operatorId, CancellationToken ct);
    Task<BulkOperationResultDto> BulkPriorityAsync(Guid clientId, Guid siteId, string performedBy, IReadOnlyList<string> ids, TaskPriority priority, CancellationToken ct);
    Task<BulkOperationResultDto> BulkCancelAsync(Guid clientId, Guid siteId, string performedBy, IReadOnlyList<string> ids, CancellationToken ct);

    Task<TaskSummaryDto> GetSummaryAsync(
        Guid clientId,
        Guid siteId,
        TaskType? type,
        TaskPriority? priority,
        YardTaskStatus? status,
        string? operatorId,
        bool? unassigned,
        string? sourceBlock,
        string? locationBlock,
        string? equipmentId,
        string? containerNo,
        string? q,
        DateTimeOffset? dueFrom,
        DateTimeOffset? dueTo,
        SlaState? sla,
        string? compareTo,
        string? view,
        CancellationToken ct);

    Task<TaskSummaryDto> GetSummaryAsync(
        Guid clientId,
        Guid siteId,
        TaskType? type,
        TaskPriority? priority,
        YardTaskStatus? status,
        IReadOnlyList<YardTaskStatus>? statuses,
        string? operatorId,
        bool? unassigned,
        string? sourceBlock,
        string? locationBlock,
        string? equipmentId,
        string? containerNo,
        string? q,
        DateTimeOffset? dueFrom,
        DateTimeOffset? dueTo,
        DateTimeOffset? createdFrom,
        DateTimeOffset? createdTo,
        SlaState? sla,
        string? compareTo,
        string? view,
        CancellationToken ct,
        bool? mine = null,
        string? currentUserId = null,
        string? currentUserName = null,
        string? tab = null,
        IReadOnlyList<string>? userAliases = null);

    Task<byte[]> ExportTasksAsync(
        Guid clientId,
        Guid siteId,
        string format,
        TaskType? type,
        TaskPriority? priority,
        YardTaskStatus? status,
        string? operatorId,
        bool? unassigned,
        string? sourceBlock,
        string? locationBlock,
        string? equipmentId,
        string? containerNo,
        string? q,
        DateTimeOffset? dueFrom,
        DateTimeOffset? dueTo,
        SlaState? sla,
        CancellationToken ct);

    Task<byte[]> ExportTasksAsync(
        Guid clientId,
        Guid siteId,
        string format,
        TaskType? type,
        TaskPriority? priority,
        YardTaskStatus? status,
        IReadOnlyList<YardTaskStatus>? statuses,
        string? operatorId,
        bool? unassigned,
        string? sourceBlock,
        string? locationBlock,
        string? equipmentId,
        string? containerNo,
        string? q,
        DateTimeOffset? dueFrom,
        DateTimeOffset? dueTo,
        DateTimeOffset? createdFrom,
        DateTimeOffset? createdTo,
        SlaState? sla,
        string? sort,
        string? view,
        CancellationToken ct);

    // Containers & Yard
    Task<IReadOnlyList<ContainerSearchResultDto>> SearchContainersAsync(Guid clientId, Guid siteId, string query, int limit, CancellationToken ct);
    Task<ContainerDetailDto> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct);
    Task<IReadOnlyList<ContainerHoldDto>> GetContainerHoldsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct);
    Task<ContainerTaskHistoryResponse> GetContainerTaskHistoryAsync(Guid clientId, Guid siteId, string containerNo, int page, int pageSize, YardTaskStatus? status, CancellationToken ct);
    Task<ContainerTaskHistoryItemDto> GetTaskStatusHistoryAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct);

    // Optimization & Recommendation
    Task<RecommendationResponseDto> GetRecommendationsAsync(Guid clientId, Guid siteId, string containerNo, TaskType type, TaskPriority priority, CancellationToken ct, string? cycle = null);
    Task<SuggestedSlotRecommendationDto> ScoreSlotAsync(Guid clientId, Guid siteId, string containerNo, string type, string slot, CancellationToken ct);
    Task<TaskOptimizationBreakdownDto> GetTaskOptimizationAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct);
    Task<RecommendationResponseDto> RerunTaskOptimizationAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct);
    Task<TaskDto> ApplyTaskOptimizationAsync(Guid clientId, Guid siteId, string taskId, string? slot, string performedBy, CancellationToken ct);

    // Cascading
    Task<CascadingPlanDto> GetCascadingPlanAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct);
    Task<TaskGroupDetailsDto> CreateCascadingChainAsync(Guid clientId, Guid siteId, string targetContainerNo, string performedBy, CancellationToken ct);
    Task<TaskGroupDetailsDto> GetTaskGroupAsync(Guid clientId, Guid siteId, string groupId, CancellationToken ct);

    // Approvals
    Task<CreateApprovalResponseDto> CreateApprovalAsync(
        Guid clientId,
        Guid siteId,
        string requestedBy,
        string containerNo,
        string toSlot,
        string reason,
        TaskType type,
        TaskPriority priority,
        string? equipmentId,
        DateTimeOffset due,
        CancellationToken ct);

    Task<IReadOnlyList<ApprovalDto>> GetApprovalsAsync(Guid clientId, Guid siteId, ApprovalStatus? status, CancellationToken ct);
    Task<ApprovalDto> ApproveApprovalAsync(Guid clientId, Guid siteId, Guid approvalId, string approver, CancellationToken ct);
    Task<ApprovalDto> RejectApprovalAsync(Guid clientId, Guid siteId, Guid approvalId, string approver, string? reason, CancellationToken ct);

    // Settings
    Task<RehandleSettingsDto> GetSettingsAsync(Guid clientId, Guid siteId, CancellationToken ct);
    Task<RehandleSettingsDto> UpdateSettingsAsync(Guid clientId, Guid siteId, RehandleSettingsDto settings, string performedBy, CancellationToken ct);

    // Reference
    Task<EquipmentPagedResponse> GetEquipmentAsync(Guid clientId, Guid siteId, int page, int pageSize, string? type, string? status, CancellationToken ct);
    Task<EquipmentDto> CreateEquipmentAsync(Guid clientId, Guid siteId, EquipmentDto dto, string performedBy, CancellationToken ct);
    Task<EquipmentDto> UpdateEquipmentAsync(Guid clientId, Guid siteId, string equipmentId, EquipmentDto dto, string performedBy, CancellationToken ct);
    Task DeleteEquipmentAsync(Guid clientId, Guid siteId, string equipmentId, string performedBy, CancellationToken ct);

    Task<IReadOnlyList<OperatorDto>> GetOperatorsAsync(Guid clientId, Guid siteId, CancellationToken ct);
    Task<IReadOnlyList<YardSlotDto>> GetYardSlotsAsync(Guid clientId, Guid siteId, string? block, bool? available, CancellationToken ct);
    Task<IReadOnlyList<TempAreaDto>> GetTempAreasAsync(Guid clientId, Guid siteId, CancellationToken ct);
    Task<IReadOnlyList<SiteDto>> GetSitesAsync(Guid clientId, Guid siteId, CancellationToken ct);

    // Audit
    Task<IReadOnlyList<AuditLogDto>> GetTaskAuditAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct);
    Task<AdminAuditPagedResponse> GetAdminAuditAsync(Guid clientId, Guid siteId, string? entity, int page, int pageSize, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct);
}
