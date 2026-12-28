using System.Text;
using System.Text.Json;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CFS.YardOps.Application.Tasks.Services;

public sealed class TaskService(
    IYardOpsDbContext db,
    ITaskEventNotifier? taskNotifier = null,
    ILogger<TaskService>? logger = null,
    ITaskYardEventSyncService? syncService = null,
    IGateInventoryHoldReader? gateHoldReader = null,
    IGateOutStatusReader? gateOutReader = null,
    IParkingAiClient? parkingAiClient = null,
    IAdminUserAliasReader? adminUserAliasReader = null,
    IGateHighRiskClient? gateHighRiskClient = null,
    IRequestContextAccessor? requestContext = null) : ITaskService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static IReadOnlyList<YardTaskStatus>? ParseStatuses(string? statuses)
    {
        if (string.IsNullOrWhiteSpace(statuses))
        {
            return null;
        }

        var tokens = statuses.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return null;
        }

        var parsedList = new List<YardTaskStatus>(tokens.Length);
        foreach (var token in tokens)
        {
            if (int.TryParse(token, out _) ||
                !Enum.TryParse<YardTaskStatus>(token, ignoreCase: true, out var statusValue) ||
                !Enum.IsDefined(statusValue))
            {
                throw new BadRequestException($"Invalid status value '{token}' in statuses.");
            }

            if (!parsedList.Contains(statusValue))
            {
                parsedList.Add(statusValue);
            }
        }

        return parsedList;
    }

    public static string NormalizeExportFormat(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return "csv";
        }

        var normalized = format.Trim().ToLowerInvariant();
        return normalized switch
        {
            "csv" or "xlsx" => normalized,
            _ => throw new BadRequestException($"Unsupported export format '{format}'. Supported values: csv, xlsx.")
        };
    }

    internal static TaskType ParseTaskTypeOrThrow(string? rawType)
    {
        if (string.IsNullOrWhiteSpace(rawType) ||
            int.TryParse(rawType.Trim(), out _) ||
            !Enum.TryParse<TaskType>(rawType.Trim(), ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(parsed))
        {
            throw new TaskApiException(
                400,
                "INVALID_TASK_TYPE",
                $"Invalid task type '{rawType}'. Valid types are PICKUP, DROP, REHANDLE, CASCADING, EMPTY.",
                fieldErrors:
                [
                    new("type", "INVALID_TASK_TYPE", $"Unknown task type '{rawType}'. Valid types are PICKUP, DROP, REHANDLE, CASCADING, EMPTY.")
                ]);
        }

        return parsed;
    }

    private static TaskPriority ParsePriorityOrThrow(string? rawPriority)
    {
        if (string.IsNullOrWhiteSpace(rawPriority))
        {
            return TaskPriority.MEDIUM;
        }

        if (int.TryParse(rawPriority.Trim(), out _) ||
            !Enum.TryParse<TaskPriority>(rawPriority.Trim(), ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(parsed))
        {
            throw new TaskApiException(
                400,
                "INVALID_TASK_PRIORITY",
                $"Invalid task priority '{rawPriority}'. Valid priorities are HIGH, MEDIUM, LOW.",
                fieldErrors: [new("priority", "INVALID_TASK_PRIORITY", $"Unknown task priority '{rawPriority}'.")]);
        }

        return parsed;
    }

    private static YardTaskStatus ParseStatusForBulkOrThrow(string? rawStatus)
    {
        if (string.IsNullOrWhiteSpace(rawStatus))
        {
            return YardTaskStatus.UNASSIGNED;
        }

        if (int.TryParse(rawStatus.Trim(), out _) ||
            !Enum.TryParse<YardTaskStatus>(rawStatus.Trim(), ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(parsed))
        {
            throw new TaskApiException(
                400,
                "INVALID_TASK_STATUS",
                $"Invalid task status '{rawStatus}'.",
                fieldErrors: [new("status", "INVALID_TASK_STATUS", $"Unknown task status '{rawStatus}'.")]);
        }

        return parsed;
    }

    private static string? ParseBulkContainerSizeOrNull(string? rawSize)
    {
        if (string.IsNullOrWhiteSpace(rawSize))
        {
            return null;
        }

        var upper = rawSize.Trim().ToUpperInvariant();
        if (upper.Contains("45", StringComparison.Ordinal)) return "45FT";
        if (upper.Contains("40", StringComparison.Ordinal)) return "40FT";
        if (upper.Contains("20", StringComparison.Ordinal)) return "20FT";

        throw new TaskApiException(
            400,
            "CONTAINER_SIZE_INVALID",
            $"Invalid container size '{rawSize}'. Valid sizes are 20, 40, 45.",
            fieldErrors: [new("containerSize", "CONTAINER_SIZE_INVALID", "Container size must be 20, 40 or 45.")]);
    }

    private static string? NormalizeOptionalTrimmed(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private void DetachPendingChanges()
    {
        if (db is not DbContext efDb)
        {
            return;
        }

        foreach (var entry in efDb.ChangeTracker.Entries()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                     .ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    private static IQueryable<YardTask> ApplyTaskFilters(
        IQueryable<YardTask> query,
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
        bool? mine = null,
        IReadOnlyList<string>? mineIdAliases = null,
        IReadOnlyList<string>? mineNameAliases = null)
    {
        if (type.HasValue)
            query = query.Where(x => x.Type == type.Value);

        if (priority.HasValue)
            query = query.Where(x => x.Priority == priority.Value);

        if (status.HasValue)
            query = query.Where(x => x.Status == status.Value);

        if (statuses is { Count: > 0 })
            query = query.Where(x => statuses.Contains(x.Status));

        if (mine == true)
        {
            var idAliases = mineIdAliases ?? [];
            var nameAliases = mineNameAliases ?? [];
            if (idAliases.Count == 0 && nameAliases.Count == 0)
            {
                query = query.Where(_ => false);
            }
            else
            {
                query = query.Where(x =>
                    (x.OperatorId != null && idAliases.Contains(x.OperatorId.Trim().ToUpper())) ||
                    (x.OperatorName != null && nameAliases.Contains(x.OperatorName.Trim().ToUpper())));
            }
        }
        else if (unassigned == true)
            query = query.Where(x => x.OperatorId == null || x.Status == YardTaskStatus.UNASSIGNED);
        else if (!string.IsNullOrWhiteSpace(operatorId))
            query = query.Where(x => x.OperatorId == operatorId);

        if (!string.IsNullOrWhiteSpace(sourceBlock))
            query = query.Where(x => x.Source.StartsWith(sourceBlock));

        if (!string.IsNullOrWhiteSpace(locationBlock))
            query = query.Where(x => x.Source.StartsWith(locationBlock) || x.Destination.StartsWith(locationBlock));

        if (!string.IsNullOrWhiteSpace(equipmentId))
            query = query.Where(x => x.EquipmentId == equipmentId);

        if (!string.IsNullOrWhiteSpace(containerNo))
        {
            var upperContainer = containerNo.Trim().ToUpperInvariant();
            query = query.Where(x => x.ContainerNo.ToUpper().Contains(upperContainer));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var upperQ = q.Trim().ToUpperInvariant();
            query = query.Where(x =>
                x.Id.ToUpper().Contains(upperQ) ||
                x.ContainerNo.ToUpper().Contains(upperQ) ||
                (x.OperatorName != null && x.OperatorName.ToUpper().Contains(upperQ)));
        }

        if (dueFrom.HasValue)
        {
            var dueFromUtc = dueFrom.Value.ToUniversalTime();
            query = query.Where(x => x.Due != null && x.Due >= dueFromUtc);
        }

        if (dueTo.HasValue)
        {
            var dueToUtc = dueTo.Value.ToUniversalTime();
            query = query.Where(x => x.Due != null && x.Due <= dueToUtc);
        }

        if (createdFrom.HasValue)
        {
            var createdFromUtc = createdFrom.Value.ToUniversalTime();
            query = query.Where(x => x.CreatedAt >= createdFromUtc);
        }

        if (createdTo.HasValue)
        {
            var createdToUtc = createdTo.Value.ToUniversalTime();
            query = query.Where(x => x.CreatedAt <= createdToUtc);
        }

        if (sla.HasValue)
            query = query.Where(x => x.Sla == sla.Value);

        return query;
    }

    private static IOrderedQueryable<YardTask> ApplySort(IQueryable<YardTask> query, string? sort) =>
        sort switch
        {
            "updatedAt" => query.OrderBy(x => x.UpdatedAt).ThenBy(x => x.Id),
            "-updatedAt" => query.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id),
            "createdAt" => query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id),
            "-createdAt" or "" or null => query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id),
            "due" => query.OrderBy(x => x.Due).ThenBy(x => x.Id),
            "-due" => query.OrderByDescending(x => x.Due).ThenByDescending(x => x.Id),
            "priority" => query.OrderBy(x => x.Priority).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id),
            "-priority" => query.OrderByDescending(x => x.Priority).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id),
            "id" => query.OrderBy(x => x.Id),
            "-id" => query.OrderByDescending(x => x.Id),
            _ => query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
        };

    private async Task<(IQueryable<YardTask> FilteredQuery, IQueryable<YardTask>? LatestBaseQuery)> BuildReportQueryAsync(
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
        string? view,
        CancellationToken ct,
        bool? mine = null,
        string? currentUserId = null,
        string? currentUserName = null,
        IReadOnlyList<string>? userAliases = null)
    {
        IReadOnlyList<string>? mineIdAliases = null;
        IReadOnlyList<string>? mineNameAliases = null;
        if (mine == true)
        {
            (mineIdAliases, mineNameAliases) = await ResolveOperatorAliasesAsync(
                clientId, siteId, currentUserId, currentUserName, ct, userAliases);
        }

        var excludeCancelled = status != YardTaskStatus.CANCELLED &&
                               !(statuses?.Contains(YardTaskStatus.CANCELLED) ?? false);

        if (string.Equals(view, "latest", StringComparison.OrdinalIgnoreCase))
        {
            var baseQuery = db.Tasks.AsNoTracking().Where(x => !x.IsDeleted);
            if (clientId != Guid.Empty) baseQuery = baseQuery.Where(x => x.ClientId == clientId);
            if (siteId != Guid.Empty) baseQuery = baseQuery.Where(x => x.SiteId == siteId);
            if (!string.IsNullOrWhiteSpace(containerNo))
            {
                var upperContainer = containerNo.Trim().ToUpperInvariant();
                baseQuery = baseQuery.Where(x => x.ContainerNo.ToUpper().Contains(upperContainer));
            }

            var latestTaskIds = await baseQuery
                .GroupBy(x => x.ContainerNo)
                .Select(g => g.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id).Select(t => t.Id).FirstOrDefault()!)
                .ToListAsync(ct);

            if (latestTaskIds.Count > 0)
            {
                var groupedLatestIds = await db.Tasks.AsNoTracking()
                    .Where(x => latestTaskIds.Contains(x.Id) && x.GroupId != null && x.GroupId != string.Empty)
                    .Select(x => x.GroupId!)
                    .Distinct()
                    .ToListAsync(ct);

                if (groupedLatestIds.Count > 0)
                {
                    var groupSiblings = await db.Tasks.AsNoTracking()
                        .Where(x => (clientId == Guid.Empty || x.ClientId == clientId)
                                 && (siteId == Guid.Empty || x.SiteId == siteId)
                                 && x.GroupId != null && groupedLatestIds.Contains(x.GroupId) && !x.IsDeleted)
                        .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
                        .ToListAsync(ct);

                    var nonMainLatestIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var group in groupSiblings.GroupBy(x => x.GroupId!, StringComparer.OrdinalIgnoreCase))
                    {
                        var sibs = group.ToList();
                        if (sibs.Count <= 1) continue;

                        foreach (var sibling in sibs)
                        {
                            if (!IsMainTaskInGroup(sibling, sibs))
                            {
                                nonMainLatestIds.Add(sibling.Id);
                            }
                        }
                    }

                    if (nonMainLatestIds.Count > 0)
                    {
                        latestTaskIds = latestTaskIds.Where(id => !nonMainLatestIds.Contains(id)).ToList();
                    }
                }
            }

            var query = db.Tasks.AsNoTracking().Where(x => latestTaskIds.Contains(x.Id));
            if (excludeCancelled)
            {
                query = query.Where(x => x.Status != YardTaskStatus.CANCELLED);
            }

            query = ApplyTaskFilters(
                query, type, priority, status, statuses, operatorId, unassigned,
                sourceBlock, locationBlock, equipmentId, containerNo, q,
                dueFrom, dueTo, createdFrom, createdTo, sla,
                mine, mineIdAliases, mineNameAliases);

            return (query, baseQuery);
        }
        else
        {
            var query = db.Tasks.AsNoTracking().Where(x => !x.IsDeleted);
            if (excludeCancelled)
            {
                query = query.Where(x => x.Status != YardTaskStatus.CANCELLED);
            }

            if (clientId != Guid.Empty)
                query = query.Where(x => x.ClientId == clientId);

            if (siteId != Guid.Empty)
                query = query.Where(x => x.SiteId == siteId);

            query = ApplyTaskFilters(
                query, type, priority, status, statuses, operatorId, unassigned,
                sourceBlock, locationBlock, equipmentId, containerNo, q,
                dueFrom, dueTo, createdFrom, createdTo, sla,
                mine, mineIdAliases, mineNameAliases);

            return (query, null);
        }
    }

    private async Task<Dictionary<string, List<YardTask>>> LoadGroupSiblingsAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<YardTask> tasks,
        CancellationToken ct)
    {
        var groupIds = tasks
            .Where(x => !string.IsNullOrWhiteSpace(x.GroupId))
            .Select(x => x.GroupId!)
            .Distinct()
            .ToList();

        var map = new Dictionary<string, List<YardTask>>(StringComparer.OrdinalIgnoreCase);
        if (groupIds.Count == 0)
        {
            return map;
        }

        var siblings = await db.Tasks.AsNoTracking()
            .Where(x => (clientId == Guid.Empty || x.ClientId == clientId)
                     && (siteId == Guid.Empty || x.SiteId == siteId)
                     && x.GroupId != null && groupIds.Contains(x.GroupId) && !x.IsDeleted)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .ToListAsync(ct);

        foreach (var g in siblings.GroupBy(x => x.GroupId!))
        {
            map[g.Key] = g.ToList();
        }

        return map;
    }

    public Task<TasksPagedResponse> GetTasksAsync(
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
        CancellationToken ct) =>
        GetTasksCoreAsync(
            clientId, siteId, page, pageSize, maxPageSize: 100,
            type, priority, status, null, operatorId, unassigned, sourceBlock, locationBlock,
            equipmentId, containerNo, q, dueFrom, dueTo, null, null, sla, sort, view, ct);

    public Task<TasksPagedResponse> GetTasksAsync(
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
        IReadOnlyList<string>? userAliases = null) =>
        GetTasksCoreAsync(
            clientId, siteId, page, pageSize, maxPageSize: 100,
            type, priority, status, statuses, operatorId, unassigned, sourceBlock, locationBlock,
            equipmentId, containerNo, q, dueFrom, dueTo, createdFrom, createdTo, sla, sort, view, ct,
            mine, currentUserId, currentUserName, tab, userAliases);

    private async Task<TasksPagedResponse> GetTasksCoreAsync(
        Guid clientId,
        Guid siteId,
        int page,
        int pageSize,
        int maxPageSize,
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
        IReadOnlyList<string>? userAliases = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, maxPageSize);

        if (!string.IsNullOrWhiteSpace(tab))
        {
            return await GetTasksByTabAsync(
                clientId, siteId, page, pageSize, tab.Trim().ToLowerInvariant(),
                type, priority, status, statuses, operatorId,
                sourceBlock, locationBlock, equipmentId, containerNo, q,
                dueFrom, dueTo, createdFrom, createdTo, sla, sort, view,
                mine, currentUserId, currentUserName, userAliases, ct);
        }

        var (filteredQuery, latestBaseQuery) = await BuildReportQueryAsync(
            clientId, siteId, type, priority, status, statuses, operatorId, unassigned,
            sourceBlock, locationBlock, equipmentId, containerNo, q,
            dueFrom, dueTo, createdFrom, createdTo, sla, view, ct,
            mine, currentUserId, currentUserName, userAliases);

        var orderedQuery = ApplySort(filteredQuery, sort);
        var totalCount = await orderedQuery.CountAsync(ct);
        var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);

        var tasks = await orderedQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        Dictionary<string, int>? countMap = null;
        if (latestBaseQuery is not null)
        {
            var pagedContainerNos = tasks.Select(x => x.ContainerNo).Distinct().ToList();
            countMap = pagedContainerNos.Count > 0
                ? await latestBaseQuery
                    .Where(x => pagedContainerNos.Contains(x.ContainerNo))
                    .GroupBy(x => x.ContainerNo)
                    .Select(g => new { ContainerNo = g.Key, TotalCount = g.Count() })
                    .ToDictionaryAsync(x => x.ContainerNo, x => x.TotalCount, ct)
                : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        var groupSiblingMap = await LoadGroupSiblingsAsync(clientId, siteId, tasks, ct);
        var isSearchActive = !string.IsNullOrWhiteSpace(q) || !string.IsNullOrWhiteSpace(containerNo);

        var dtos = tasks.Select(t =>
        {
            var targetTask = t;
            List<TaskDto>? subTaskDtos = null;
            if (!string.IsNullOrWhiteSpace(t.GroupId) && groupSiblingMap.TryGetValue(t.GroupId, out var siblings))
            {
                if (IsMainTaskInGroup(t, siblings))
                {
                    var others = siblings.Where(x => x.Id != t.Id).Select(s => MapToDto(s)).ToList();
                    if (others.Count > 0) subTaskDtos = others;
                }
                else if (isSearchActive)
                {
                    var mainSibling = siblings.FirstOrDefault(s => IsMainTaskInGroup(s, siblings));
                    if (mainSibling is not null && tasks.All(x => x.Id != mainSibling.Id))
                    {
                        targetTask = mainSibling;
                        var others = siblings.Where(x => x.Id != mainSibling.Id).Select(s => MapToDto(s)).ToList();
                        if (others.Count > 0) subTaskDtos = others;
                    }
                }
            }

            int? taskCount = countMap is not null ? countMap.GetValueOrDefault(targetTask.ContainerNo, 1) : null;
            return MapToDto(targetTask, taskCount, subTasks: subTaskDtos);
        }).ToList();

        return new TasksPagedResponse(dtos, page, pageSize, totalCount, totalPages);
    }

    private async Task<TasksPagedResponse> GetTasksByTabAsync(
        Guid clientId,
        Guid siteId,
        int page,
        int pageSize,
        string normalizedTab,
        TaskType? type,
        TaskPriority? priority,
        YardTaskStatus? status,
        IReadOnlyList<YardTaskStatus>? statuses,
        string? operatorId,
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
        bool? mine,
        string? currentUserId,
        string? currentUserName,
        IReadOnlyList<string>? userAliases,
        CancellationToken ct)
    {
        if (normalizedTab is not ("all" or "assigned" or "unassigned" or "completed" or "review"))
        {
            throw new BadRequestException($"Invalid tab '{normalizedTab}'. Valid values: all, assigned, unassigned, completed, review.");
        }

        var isUserScopedTab = normalizedTab is "assigned" or "completed" or "review";
        var effectiveMine = mine == true || (isUserScopedTab && mine != false && string.IsNullOrWhiteSpace(operatorId));

        var idSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nameSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (effectiveMine)
        {
            var (idAliases, nameAliases) = await ResolveOperatorAliasesAsync(clientId, siteId, currentUserId, currentUserName, ct, userAliases);
            idSet.UnionWith(idAliases);
            nameSet.UnionWith(nameAliases);
        }

        var baseQuery = db.Tasks.AsNoTracking().Where(x => !x.IsDeleted && x.Status != YardTaskStatus.CANCELLED);
        if (clientId != Guid.Empty) baseQuery = baseQuery.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty) baseQuery = baseQuery.Where(x => x.SiteId == siteId);

        var projections = await baseQuery
            .Select(x => new TaskProjection(
                x.Id,
                x.ContainerNo,
                x.GroupId,
                x.DependsOnJson,
                x.Type,
                x.Priority,
                x.Status,
                x.Sla,
                x.Source,
                x.Destination,
                x.EquipmentId,
                x.OperatorId,
                x.OperatorName,
                x.Due,
                x.CreatedAt,
                x.UpdatedAt,
                x.CompletedAt))
            .ToListAsync(ct);

        Dictionary<string, int>? containerTaskCounts = null;
        if (string.Equals(view, "latest", StringComparison.OrdinalIgnoreCase))
        {
            containerTaskCounts = projections
                .GroupBy(x => x.ContainerNo, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        }

        if (normalizedTab == "review")
        {
            var allGroups = TaskGroupClassifier.BuildGroups(projections, view: null);
            var groupByGroupId = allGroups
                .Where(g => !string.IsNullOrWhiteSpace(g.Main.GroupId))
                .ToDictionary(g => g.Main.GroupId!, StringComparer.OrdinalIgnoreCase);

            var reviewSteps = projections.Where(t =>
            {
                if (t.Status != YardTaskStatus.IN_REVIEW) return false;
                if (effectiveMine)
                {
                    var directMatch = TaskGroupClassifier.MatchesOperatorAliases(t, idSet, nameSet);
                    var groupMatch = !string.IsNullOrWhiteSpace(t.GroupId)
                        && groupByGroupId.TryGetValue(t.GroupId, out var grp)
                        && TaskGroupClassifier.GroupBelongsToOperator(grp, idSet, nameSet);
                    if (!directMatch && !groupMatch) return false;
                }
                else if (!string.IsNullOrWhiteSpace(operatorId))
                {
                    var norm = operatorId.Trim();
                    var directMatch = (!string.IsNullOrWhiteSpace(t.OperatorId) && string.Equals(t.OperatorId.Trim(), norm, StringComparison.OrdinalIgnoreCase))
                        || (!string.IsNullOrWhiteSpace(t.OperatorName) && string.Equals(t.OperatorName.Trim(), norm, StringComparison.OrdinalIgnoreCase));
                    var groupMatch = !string.IsNullOrWhiteSpace(t.GroupId)
                        && groupByGroupId.TryGetValue(t.GroupId, out var grp)
                        && TaskGroupClassifier.GroupMatchesSingleOperator(grp, norm);
                    if (!directMatch && !groupMatch) return false;
                }

                return TaskGroupClassifier.TaskMatchesNonTabFilters(
                    t, type, priority, status, statuses, sourceBlock, locationBlock,
                    equipmentId, containerNo, q, dueFrom, dueTo, createdFrom, createdTo, sla);
            });

            var sortedSteps = TaskGroupClassifier.ApplySort(reviewSteps, sort).ToList();
            var reviewTotal = sortedSteps.Count;
            var reviewTotalPages = (int)Math.Ceiling((double)reviewTotal / pageSize);
            var pagedIds = sortedSteps.Skip((page - 1) * pageSize).Take(pageSize).Select(x => x.Id).ToList();

            var entityMap = pagedIds.Count > 0
                ? (await db.Tasks.AsNoTracking().Where(x => pagedIds.Contains(x.Id)).ToListAsync(ct))
                    .ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, YardTask>(StringComparer.OrdinalIgnoreCase);

            var reviewDtos = pagedIds
                .Where(entityMap.ContainsKey)
                .Select(id =>
                {
                    var entity = entityMap[id];
                    int? taskCount = containerTaskCounts is not null ? containerTaskCounts.GetValueOrDefault(entity.ContainerNo, 1) : null;
                    return MapToDto(entity, taskCount, subTasks: null);
                })
                .ToList();

            return new TasksPagedResponse(reviewDtos, page, pageSize, reviewTotal, reviewTotalPages);
        }

        var groups = TaskGroupClassifier.BuildGroups(projections, view);
        var matchingGroups = groups
            .Where(g =>
                TaskGroupClassifier.IsGroupInTab(g, normalizedTab, effectiveMine, idSet, nameSet, operatorId) &&
                TaskGroupClassifier.GroupMatchesNonTabFilters(
                    g, type, priority, status, statuses, sourceBlock, locationBlock,
                    equipmentId, containerNo, q, dueFrom, dueTo, createdFrom, createdTo, sla))
            .ToList();

        var groupByMainId = matchingGroups.ToDictionary(g => g.Main.Id, StringComparer.OrdinalIgnoreCase);
        var sortedMains = TaskGroupClassifier.ApplySort(matchingGroups.Select(g => g.Main), sort).ToList();

        var totalCount = sortedMains.Count;
        var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);
        var pageMainIds = sortedMains.Skip((page - 1) * pageSize).Take(pageSize).Select(x => x.Id).ToList();

        var idsToLoad = new HashSet<string>(pageMainIds, StringComparer.OrdinalIgnoreCase);
        foreach (var mainId in pageMainIds)
        {
            if (groupByMainId.TryGetValue(mainId, out var grp))
            {
                foreach (var member in grp.Members)
                {
                    idsToLoad.Add(member.Id);
                }
            }
        }

        var loadedEntities = idsToLoad.Count > 0
            ? (await db.Tasks.AsNoTracking().Where(x => idsToLoad.Contains(x.Id)).ToListAsync(ct))
                .ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, YardTask>(StringComparer.OrdinalIgnoreCase);

        var items = new List<TaskDto>(pageMainIds.Count);
        foreach (var mainId in pageMainIds)
        {
            if (!loadedEntities.TryGetValue(mainId, out var mainEntity)) continue;
            List<TaskDto>? subDtos = null;
            if (groupByMainId.TryGetValue(mainId, out var grp) && grp.Members.Count > 1)
            {
                var others = grp.Members
                    .Where(m => !string.Equals(m.Id, mainId, StringComparison.OrdinalIgnoreCase) && loadedEntities.ContainsKey(m.Id))
                    .Select(m => MapToDto(loadedEntities[m.Id]))
                    .ToList();
                if (others.Count > 0) subDtos = others;
            }

            int? taskCount = containerTaskCounts is not null ? containerTaskCounts.GetValueOrDefault(mainEntity.ContainerNo, 1) : null;
            items.Add(MapToDto(mainEntity, taskCount, subTasks: subDtos));
        }

        return new TasksPagedResponse(items, page, pageSize, totalCount, totalPages);
    }

    public async Task<TaskStatusDto> GetTaskStatusAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(taskId))
        {
            throw new BadRequestException("Task ID is required.");
        }

        var trimmedId = taskId.Trim();
        var query = db.Tasks
            .AsNoTracking()
            .Where(x => x.Id == trimmedId && !x.IsDeleted);

        if (clientId != Guid.Empty)
            query = query.Where(x => x.ClientId == clientId);

        if (siteId != Guid.Empty)
            query = query.Where(x => x.SiteId == siteId);

        var dto = await query
            .Select(x => new TaskStatusDto(
                x.Id,
                x.Status.ToString(),
                x.Type.ToString(),
                x.Priority.ToString(),
                x.ContainerNo,
                x.Source,
                x.Destination,
                x.OperatorId,
                x.OperatorName,
                x.EquipmentId,
                x.Sla.ToString(),
                x.CreatedAt,
                x.UpdatedAt,
                x.CompletedAt))
            .FirstOrDefaultAsync(ct);

        return dto ?? throw new NotFoundException($"Task '{trimmedId}' was not found.");
    }

    public async Task<TaskDetailDto> GetTaskDetailAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct)
    {
        var query = db.Tasks
            .Include(x => x.Steps)
            .Include(x => x.Validations)
            .AsNoTracking()
            .Where(x => x.Id == taskId && !x.IsDeleted);

        if (clientId != Guid.Empty)
            query = query.Where(x => x.ClientId == clientId);

        if (siteId != Guid.Empty)
            query = query.Where(x => x.SiteId == siteId);

        var task = await query.FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Task '{taskId}' was not found.");

        var steps = task.Steps.OrderBy(x => x.No).Select(s => new TaskStepDto(
            s.No,
            s.Label,
            s.State.ToString(),
            s.CompletedAt)).ToList();

        var validations = task.Validations.Select(v => new TaskValidationDto(
            v.Code,
            v.Label,
            v.Passed)).ToList();

        // Chain tasks in the same groupId
        var chain = new List<TaskChainItemDto>();
        List<TaskDto>? subTaskDtos = null;
        if (!string.IsNullOrWhiteSpace(task.GroupId))
        {
            var groupTasks = await db.Tasks
                .AsNoTracking()
                .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.GroupId == task.GroupId && !x.IsDeleted && x.Status != YardTaskStatus.CANCELLED)
                .OrderBy(x => x.CreatedAt)
                .ToListAsync(ct);

            var others = groupTasks.Where(x => x.Id != task.Id).Select(s => MapToDto(s)).ToList();
            if (others.Count > 0) subTaskDtos = others;

            foreach (var gt in groupTasks)
            {
                var deps = DeserializeStringList(gt.DependsOnJson);
                var isUnlocked = deps.Count == 0 || groupTasks.Where(x => deps.Contains(x.Id)).All(x => x.Status == YardTaskStatus.COMPLETED);
                var blocker = isUnlocked ? null : deps.FirstOrDefault(d => groupTasks.Any(x => x.Id == d && x.Status != YardTaskStatus.COMPLETED));

                chain.Add(new TaskChainItemDto(
                    gt.Id,
                    gt.Status.ToString(),
                    gt.ContainerNo,
                    gt.Destination,
                    isUnlocked,
                    blocker));
            }
        }
        else
        {
            chain.Add(new TaskChainItemDto(
                task.Id,
                task.Status.ToString(),
                task.ContainerNo,
                task.Destination,
                true,
                null));
        }

        return new TaskDetailDto(
            task.Id,
            task.Type.ToString(),
            task.Priority.ToString(),
            task.Status.ToString(),
            task.ContainerNo,
            task.Source,
            task.Destination,
            task.EquipmentId,
            task.OperatorId,
            task.OperatorName,
            task.Due.GetValueOrDefault(task.CreatedAt.AddHours(4)),
            task.Sla.ToString(),
            task.CreatedAt,
            task.CreatedBy,
            task.UpdatedAt,
            task.SiteId.ToString(),
            task.ClientId.ToString(),
            task.Notes,
            task.GroupId,
            DeserializeStringList(task.DependsOnJson),
            task.OverrideReason,
            task.AiScore,
            steps,
            validations,
            chain,
            task.CompletedAt,
            DeserializeStatusHistory(task.StatusHistoryJson),
            task.ContainerSize ?? ResolveContainerSize(task),
            task.Cycle ?? ResolveCycle(task),
            task.ContainerType,
            task.IsoCode,
            subTaskDtos,
            task.PlannedStartTime,
            task.CustomerReference,
            task.MovementCategory,
            task.SpecialHandling);
    }

    public async Task<IReadOnlyList<DropTaskLocationDto>> GetDropTasksWithLocationAsync(
        Guid clientId,
        Guid siteId,
        string? status,
        string? containerNo,
        CancellationToken ct)
    {
        var canCache = clientId != Guid.Empty && siteId != Guid.Empty && string.IsNullOrWhiteSpace(containerNo);
        var cacheKey = status?.Trim().ToUpperInvariant() ?? "_";
        if (canCache && YardOpsSiteReadCache.TryGet<IReadOnlyList<DropTaskLocationDto>>(clientId, siteId, "dropLocations", cacheKey, out var cachedDrops) && cachedDrops is not null)
        {
            return cachedDrops;
        }

        var query = db.Tasks.AsNoTracking()
            .Where(x => !x.IsDeleted && x.Type == TaskType.DROP)
            .Where(x => !string.IsNullOrEmpty(x.Destination) && x.Destination.ToUpper() != "GATE")
            .Where(x => !string.IsNullOrEmpty(x.ContainerNo));

        if (clientId != Guid.Empty)
            query = query.Where(x => x.ClientId == clientId);

        if (siteId != Guid.Empty)
            query = query.Where(x => x.SiteId == siteId);

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (Enum.TryParse<YardTaskStatus>(status, true, out var parsedStatus))
            {
                query = query.Where(x => x.Status == parsedStatus);
            }
        }
        else
        {
            query = query.Where(x => x.Status != YardTaskStatus.CANCELLED);
        }

        if (!string.IsNullOrWhiteSpace(containerNo))
        {
            var norm = containerNo.Trim().ToUpperInvariant();
            query = query.Where(x => x.ContainerNo.ToUpper() == norm || x.ContainerNo.Contains(norm));
        }

        var tasks = await query.OrderByDescending(x => x.CreatedAt).ToListAsync(ct);

        if (tasks.Count == 0)
        {
            return [];
        }

        var containerNos = tasks.Select(t => t.ContainerNo.Trim()).Distinct().ToList();
        var needsPlacementOrEventLookup = tasks.Any(t =>
            string.IsNullOrWhiteSpace(t.ContainerSize) ||
            t.Destination.Split(['-', '/', ' '], StringSplitOptions.RemoveEmptyEntries).Length < 4);

        var placementMap = new Dictionary<string, (string ContainerNumber, int Tier, ContainerSize Size, DateTimeOffset? RemovedAt)>(StringComparer.OrdinalIgnoreCase);
        var eventMap = new Dictionary<string, ContainerSize>(StringComparer.OrdinalIgnoreCase);

        if (needsPlacementOrEventLookup)
        {
            var searchVariants = containerNos
                .Concat(containerNos.Select(c => c.ToUpperInvariant()))
                .Concat(containerNos.Select(c => c.ToLowerInvariant()))
                .Distinct()
                .ToList();

            var pQuery = db.ContainerPlacements.AsNoTracking()
                .Where(p => searchVariants.Contains(p.ContainerNumber));
            if (clientId != Guid.Empty) pQuery = pQuery.Where(p => p.ClientId == clientId);
            if (siteId != Guid.Empty) pQuery = pQuery.Where(p => p.SiteId == siteId);

            var placementList = await pQuery
                .OrderByDescending(p => p.RemovedAt == null)
                .ThenByDescending(p => p.PlacedAt)
                .Select(p => new { p.ContainerNumber, p.Tier, p.Size, p.RemovedAt })
                .ToListAsync(ct);

            foreach (var p in placementList)
            {
                var key = p.ContainerNumber.Trim();
                placementMap.TryAdd(key, (p.ContainerNumber, p.Tier, p.Size, p.RemovedAt));
            }

            var evQuery = db.YardEvents.AsNoTracking()
                .Where(e => searchVariants.Contains(e.ContainerNumber));
            if (clientId != Guid.Empty) evQuery = evQuery.Where(e => e.ClientId == clientId);
            if (siteId != Guid.Empty) evQuery = evQuery.Where(e => e.SiteId == siteId);

            var eventList = await evQuery
                .OrderByDescending(e => e.EventTimestamp)
                .Select(e => new { e.ContainerNumber, e.ContainerSize })
                .ToListAsync(ct);

            foreach (var e in eventList)
            {
                var key = e.ContainerNumber.Trim();
                eventMap.TryAdd(key, e.ContainerSize);
            }
        }

        var result = new List<DropTaskLocationDto>(tasks.Count);

        foreach (var task in tasks)
        {
            string? containerSize = null;
            var normContainer = task.ContainerNo.Trim();

            // 1. Task's explicit container size if present (40FT / 20FT / 45FT)
            if (!string.IsNullOrWhiteSpace(task.ContainerSize))
            {
                var normSize = NormalizeContainerSize(task.ContainerSize);
                if (!string.IsNullOrEmpty(normSize))
                {
                    containerSize = normSize;
                }
            }

            // 2. Active or historical placement (ground truth for container size)
            if (string.IsNullOrEmpty(containerSize) && placementMap.TryGetValue(normContainer, out var plSize))
            {
                containerSize = plSize.Size == ContainerSize.Ft40 ? "40FT" : "20FT";
            }

            // 3. Yard events (ground truth from crane/gate operations)
            if (string.IsNullOrEmpty(containerSize) && eventMap.TryGetValue(normContainer, out var evSize))
            {
                containerSize = evSize == ContainerSize.Ft40 ? "40FT" : "20FT";
            }

            // 4. Fallback resolution (notes, destination stack, default 20FT)
            if (string.IsNullOrEmpty(containerSize))
            {
                containerSize = ResolveContainerSize(task);
            }

            // 5. Determine tierNo per PDF Page 3 & 5 (0 = Ground / G, 1 = Tier 1, 2 = Tier 2, 3 = Tier 3)
            int tierNo = 0;
            var destParts = task.Destination.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (destParts.Length >= 4)
            {
                var tierCode = destParts[^1].Trim().ToUpperInvariant();
                if (tierCode is "G" or "0")
                {
                    tierNo = 0;
                }
                else if (int.TryParse(tierCode, out var parsedDigit))
                {
                    tierNo = parsedDigit;
                }
            }
            else if (placementMap.TryGetValue(normContainer, out var pl) && pl.RemovedAt == null)
            {
                // In DB placements, 1 = Ground (G), 2 = Tier 1, 3 = Tier 2, 4 = Tier 3
                tierNo = pl.Tier <= 1 ? 0 : pl.Tier - 1;
            }
            else
            {
                // No tier given and not placed: lowest free level is G (0)
                tierNo = 0;
            }

            string cycle = task.Cycle ?? ResolveCycle(task);

            result.Add(new DropTaskLocationDto(
                TaskId: task.Id,
                ContainerNo: task.ContainerNo,
                ContainerSize: containerSize,
                Cycle: cycle,
                Location: task.Destination,
                TaskType: task.Type.ToString(),
                TierNo: tierNo,
                Status: task.Status.ToString(),
                Priority: task.Priority.ToString(),
                Source: task.Source,
                EquipmentId: task.EquipmentId,
                OperatorName: task.OperatorName,
                Due: task.Due,
                CreatedAt: task.CreatedAt
            ));
        }

        if (canCache)
        {
            YardOpsSiteReadCache.Set<IReadOnlyList<DropTaskLocationDto>>(clientId, siteId, "dropLocations", cacheKey, result, TimeSpan.FromSeconds(10));
        }

        return result;
    }

    private static string ResolveContainerSize(YardTask task)
    {
        if (!string.IsNullOrWhiteSpace(task.ContainerSize))
        {
            var normalized = NormalizeContainerSize(task.ContainerSize);
            if (!string.IsNullOrEmpty(normalized)) return normalized;
        }

        if (!string.IsNullOrWhiteSpace(task.Notes))
        {
            var notes = task.Notes.ToUpperInvariant();
            if (notes.Contains("45FT") || notes.Contains("45 FT") || notes.Contains("45'") || notes.Contains("45HC"))
                return "45FT";
            if (notes.Contains("40FT") || notes.Contains("40 FT") || notes.Contains("40'") || notes.Contains("40HC") || notes.Contains("40GP") || notes.Contains("40 RH") || notes.Contains("40RH"))
                return "40FT";
            if (notes.Contains("20FT") || notes.Contains("20 FT") || notes.Contains("20'") || notes.Contains("20GP") || notes.Contains("20HC"))
                return "20FT";
        }

        if (!string.IsNullOrWhiteSpace(task.Destination))
        {
            var parts = task.Destination.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && int.TryParse(parts[1], out var stackNo) && stackNo > 0)
            {
                if (stackNo % 2 == 0) return "40FT";
            }
        }

        if (!string.IsNullOrWhiteSpace(task.Source))
        {
            var parts = task.Source.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && int.TryParse(parts[1], out var stackNo) && stackNo > 0)
            {
                if (stackNo % 2 == 0) return "40FT";
            }
        }

        return "20FT";
    }

    private static string? NormalizeContainerSize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim().ToUpperInvariant();
        if (s.Contains("45") || s.Contains("45FT") || s.Contains("45'") || s.Contains("45HC")) return "45FT";
        if (s.Contains("40") || s.Contains("40FT") || s.Contains("40'") || s.Contains("40HC") || s.Contains("40GP")) return "40FT";
        if (s.Contains("20") || s.Contains("20FT") || s.Contains("20'") || s.Contains("20GP") || s.Contains("20HC")) return "20FT";
        return s;
    }

    private static string ResolveCycle(YardTask task)
    {
        var notes = task.Notes?.ToUpperInvariant() ?? string.Empty;
        if (notes.Contains("IMPORT")) return "IMPORT";
        if (notes.Contains("EXPORT")) return "EXPORT";
        if (notes.Contains("EMPTY")) return "EMPTY";
        if (notes.Contains("DOMESTIC")) return "DOMESTIC";
        if (notes.Contains("STORAGE")) return "STORAGE";

        var src = task.Source.ToUpperInvariant();
        var dst = task.Destination.ToUpperInvariant();

        if (src == "GATE" || src.StartsWith("GATE")) return "IMPORT";
        if (dst == "GATE" || dst.StartsWith("GATE")) return "EXPORT";

        return "IMPORT";
    }

    public async Task<(TaskDto MainTask, IReadOnlyList<TaskDto> LinkedTasks)> CreateTaskAsync(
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
        string? authorizationHeader = null) =>
        await CreateTaskCoreAsync(
            clientId, siteId, createdBy, type, priority, status, containerNo, destination,
            aiScore, overrideSlot, overrideReason, equipmentId, operatorId, due, notes, source,
            ct, containerSize, cycle, containerType, isoCode,
            plannedStartTime, customerReference, movementCategory, specialHandling,
            operatorNameOverride: operatorNameOverride,
            allowOperatorNameWithoutId: !string.IsNullOrWhiteSpace(operatorNameOverride),
            fallbackOperatorId: fallbackOperatorId,
            recordManualYardEventOnCompleted: status == YardTaskStatus.COMPLETED && type == TaskType.REHANDLE,
            autoSuggestDestination: autoSuggestDestination,
            cargoStatus: cargoStatus,
            weightKg: weightKg,
            authorizationHeader: authorizationHeader);

    public async Task<ManualMoveResponse> CreateManualMoveAsync(
        Guid clientId,
        Guid siteId,
        string userId,
        string? userName,
        CreateManualMoveRequest request,
        CancellationToken ct)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.ContainerNo) || string.IsNullOrWhiteSpace(request.To))
        {
            throw new BadRequestException("ContainerNo and destination 'To' slot are required for a manual move.");
        }

        var combinedNotes = string.IsNullOrWhiteSpace(request.Reason)
            ? request.Notes
            : (string.IsNullOrWhiteSpace(request.Notes)
                ? request.Reason.Trim()
                : $"{request.Reason.Trim()} - {request.Notes.Trim()}");

        var opId = !string.IsNullOrWhiteSpace(request.OperatorId) ? request.OperatorId.Trim() : userId;
        var opName = !string.IsNullOrWhiteSpace(request.Operator) ? request.Operator.Trim() : userName;

        var (mainTask, _) = await CreateTaskCoreAsync(
            clientId,
            siteId,
            userId,
            TaskType.REHANDLE,
            TaskPriority.HIGH,
            YardTaskStatus.COMPLETED,
            request.ContainerNo,
            request.To,
            aiScore: null,
            overrideSlot: null,
            overrideReason: null,
            equipmentId: request.EquipmentId,
            operatorId: opId,
            due: null,
            notes: combinedNotes,
            source: request.From,
            ct: ct,
            operatorNameOverride: opName,
            allowOperatorNameWithoutId: true,
            fallbackOperatorId: userId,
            recordManualYardEventOnCompleted: true);

        var normContainer = request.ContainerNo.Trim().ToUpperInvariant();
        var latestEvent = await db.YardEvents.AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.TaskId == mainTask.Id)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Id, x.PlacementId })
            .FirstOrDefaultAsync(ct);

        var placementId = latestEvent?.PlacementId ?? await db.ContainerPlacements.AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNumber == normContainer && x.RemovedAt == null)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(ct);

        return new ManualMoveResponse(
            TaskId: mainTask.Id,
            MovedAt: mainTask.CompletedAt ?? mainTask.UpdatedAt,
            ContainerNo: mainTask.ContainerNo,
            From: mainTask.Source,
            To: mainTask.Destination,
            YardEventId: latestEvent?.Id,
            PlacementId: placementId);
    }

    public async Task<BulkCreateTasksResponse> CreateBulkTasksAsync(
        Guid clientId,
        Guid siteId,
        string createdBy,
        BulkCreateTasksRequest request,
        CancellationToken ct,
        string? authorizationHeader = null)
    {
        if (request == null)
        {
            throw new TaskApiException(400, "REQUEST_REQUIRED", "Request body is required.");
        }

        var rows = request.Tasks ?? [];
        var sortedRows = rows
            .Select((row, index) => (Row: row, Index: index))
            .OrderBy(x => x.Row.Sequence > 0 ? x.Row.Sequence : int.MaxValue)
            .ThenBy(x => x.Row.PlannedStartTime ?? DateTimeOffset.MaxValue)
            .ThenBy(x => x.Row.RowNo)
            .ThenBy(x => x.Index)
            .ToList();

        var results = new List<BulkCreateTaskResultDto>(sortedRows.Count);
        var createdAuditEntries = new List<object>();
        var failedAuditEntries = new List<object>();

        foreach (var (row, _) in sortedRows)
        {
            var rawContainer = row.ContainerNo?.Trim().ToUpperInvariant() ?? string.Empty;
            try
            {
                if (string.IsNullOrWhiteSpace(rawContainer))
                {
                    throw new TaskApiException(400, "CONTAINER_REQUIRED", "Container number is required.");
                }

                var taskType = ParseTaskTypeOrThrow(row.Type);
                var taskPriority = ParsePriorityOrThrow(row.Priority);
                var taskStatus = ParseStatusForBulkOrThrow(row.Status);
                var normalizedSize = ParseBulkContainerSizeOrNull(row.GetRawContainerSize());

                var effectiveEquipmentId = !string.IsNullOrWhiteSpace(row.EquipmentId)
                    ? row.EquipmentId.Trim()
                    : NormalizeOptionalTrimmed(row.Equipment, 50);

                var effectiveOperatorId = !string.IsNullOrWhiteSpace(row.OperatorId)
                    ? row.OperatorId.Trim()
                    : null;
                var operatorNameOverride = NormalizeOptionalTrimmed(row.Operator, 150);

                if (effectiveOperatorId is null && operatorNameOverride is not null)
                {
                    var matchedOp = await db.Operators
                        .AsNoTracking()
                        .FirstOrDefaultAsync(x => x.ClientId == clientId && x.Name.ToUpper() == operatorNameOverride.ToUpperInvariant(), ct);
                    if (matchedOp is not null)
                    {
                        effectiveOperatorId = matchedOp.OperatorId;
                        operatorNameOverride = matchedOp.Name;
                    }
                }

                var (mainTask, _) = await CreateTaskCoreAsync(
                    clientId,
                    siteId,
                    createdBy,
                    taskType,
                    taskPriority,
                    taskStatus,
                    rawContainer,
                    row.GetEffectiveDestination(),
                    row.AiScore,
                    row.OverrideSlot,
                    row.OverrideReason,
                    effectiveEquipmentId,
                    effectiveOperatorId,
                    row.Due,
                    row.Notes,
                    row.GetEffectiveSource(),
                    ct,
                    normalizedSize,
                    row.Cycle,
                    row.ContainerType,
                    row.IsoCode,
                    row.PlannedStartTime,
                    row.CustomerReference,
                    row.MovementCategory,
                    row.SpecialHandling,
                    operatorNameOverride,
                    allowOperatorNameWithoutId: true,
                    autoSuggestDestination: row.AutoSuggestDestination ?? true,
                    cargoStatus: row.CargoStatus,
                    weightKg: row.WeightKg,
                    authorizationHeader: authorizationHeader);

                results.Add(new BulkCreateTaskResultDto(
                    row.RowNo,
                    mainTask.ContainerNo,
                    true,
                    TaskId: mainTask.Id,
                    Destination: string.IsNullOrWhiteSpace(mainTask.Destination) ? null : mainTask.Destination));
                createdAuditEntries.Add(new
                {
                    rowNo = row.RowNo,
                    sequence = row.Sequence,
                    containerNo = mainTask.ContainerNo,
                    taskId = mainTask.Id,
                    destination = mainTask.Destination
                });
            }
            catch (Exception ex)
            {
                DetachPendingChanges();
                results.Add(new BulkCreateTaskResultDto(row.RowNo, rawContainer, false, Error: ex.Message));
                failedAuditEntries.Add(new
                {
                    rowNo = row.RowNo,
                    containerNo = rawContainer,
                    errors = new[] { ex.Message },
                    source = "server"
                });
            }
        }

        var clientRejected = (request.Rejected ?? [])
            .Select(r => (object)new
            {
                rowNo = r.RowNo,
                containerNo = r.ContainerNo?.Trim().ToUpperInvariant() ?? string.Empty,
                errors = r.Errors ?? [],
                source = "client"
            });
        var allRejected = clientRejected.Concat(failedAuditEntries).ToList();

        var uploadedAtUtc = (request.UploadedAt ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var fileName = NormalizeOptionalTrimmed(request.FileName, 255) ?? "bulk-upload";
        var totalRecords = request.TotalRecords > 0
            ? request.TotalRecords
            : sortedRows.Count + (request.Rejected?.Count ?? 0);

        var uploadAudit = new YardTaskBulkUpload
        {
            ClientId = clientId,
            SiteId = siteId,
            FileName = fileName,
            FileContent = request.FileContent,
            UploadedBy = createdBy,
            UploadedAt = uploadedAtUtc,
            TotalRecords = totalRecords,
            CreatedCount = createdAuditEntries.Count,
            RejectedCount = request.Rejected?.Count ?? 0,
            FailedCount = failedAuditEntries.Count,
            CreatedTasksJson = JsonSerializer.Serialize(createdAuditEntries, JsonOptions),
            RejectedRowsJson = JsonSerializer.Serialize(allRejected, JsonOptions),
            CreatedAt = DateTimeOffset.UtcNow
        };

        await db.TaskBulkUploads.AddAsync(uploadAudit, ct);
        var auditSummary =
            $"Bulk upload '{fileName}' at {uploadedAtUtc:O}: total={totalRecords}, created={createdAuditEntries.Count}, clientRejected={request.Rejected?.Count ?? 0}, serverFailed={failedAuditEntries.Count}";
        await AddAuditLogAsync(
            clientId,
            siteId,
            null,
            "bulk_upload",
            "BULK_CREATE",
            auditSummary.Length <= 1000 ? auditSummary : auditSummary[..1000],
            createdBy,
            ct);
        await db.SaveChangesAsync(ct);

        return new BulkCreateTasksResponse(results);
    }

    private async Task<(TaskDto MainTask, IReadOnlyList<TaskDto> LinkedTasks)> CreateTaskCoreAsync(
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
        bool allowOperatorNameWithoutId = false,
        string? fallbackOperatorId = null,
        bool recordManualYardEventOnCompleted = false,
        bool autoSuggestDestination = false,
        string? cargoStatus = null,
        double? weightKg = null,
        string? authorizationHeader = null)
    {
        var normContainer = containerNo.Trim().ToUpperInvariant();

        // 1. Check Holds
        var activeHold = await db.ContainerHolds
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNo == normContainer && x.IsActive, ct);

        if (activeHold is not null)
        {
            throw TaskApiException.ContainerOnHold(normContainer, activeHold.Type, activeHold.Reason);
        }

        if (gateHoldReader is not null)
        {
            var gateHold = await gateHoldReader.GetFirstActiveHoldAsync(clientId, siteId, normContainer, ct);
            if (gateHold is not null)
            {
                throw TaskApiException.GateHoldConflict(normContainer, gateHold.Type, gateHold.Ref);
            }
        }

        // 2. Validate Due Date (Optional: null if omitted)
        DateTimeOffset? finalDue = null;
        if (due.HasValue && due.Value != default)
        {
            if (due.Value <= DateTimeOffset.UtcNow)
            {
                throw TaskApiException.DueInvalid();
            }
            finalDue = due.Value;
        }

        // Active placement for container
        var placement = await db.ContainerPlacements
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNumber == normContainer && x.RemovedAt == null, ct);

        // 3. Resolve Destination & Override
        var finalDestination = (destination ?? string.Empty).Trim().ToUpperInvariant();
        if (!string.IsNullOrWhiteSpace(overrideSlot))
        {
            if (string.IsNullOrWhiteSpace(overrideReason) || overrideReason.Length > 200)
            {
                throw TaskApiException.OverrideReasonRequired();
            }
            finalDestination = overrideSlot.Trim().ToUpperInvariant();
        }

        string resolvedSize = await ResolveContainerSizeAsync(containerSize, normContainer, placement, notes, finalDestination, source, ct);

        bool destinationAutoSuggested = false;
        string? aiMatchedRuleName = null;
        if (autoSuggestDestination &&
            type == TaskType.DROP &&
            status != YardTaskStatus.COMPLETED &&
            status != YardTaskStatus.CANCELLED &&
            string.IsNullOrWhiteSpace(finalDestination) &&
            string.IsNullOrWhiteSpace(overrideSlot) &&
            parkingAiClient is not null)
        {
            var aiSuggestion = await TryResolveAiDestinationAsync(
                clientId,
                siteId,
                normContainer,
                resolvedSize,
                containerType,
                cargoStatus,
                movementCategory,
                specialHandling,
                cycle,
                notes,
                weightKg,
                source,
                authorizationHeader,
                ct);

            if (aiSuggestion is not null)
            {
                finalDestination = aiSuggestion.ParkingLocation;
                aiScore ??= aiSuggestion.AiScore;
                aiMatchedRuleName = aiSuggestion.MatchedRuleName;
                destinationAutoSuggested = true;
            }
        }

        // Validate destination slot part against yard (accepting optional tier suffix G or 1-9, and even stacks for 40FT)
        if (!destinationAutoSuggested)
        {
            await ValidateSlotOrLocationAsync(clientId, siteId, finalDestination, resolvedSize, ct);
        }

        // 4. Validate equipment (Optional)
        string? assignedOpName = null;
        string? finalEquipmentId = null;
        if (!string.IsNullOrWhiteSpace(equipmentId) && !string.Equals(equipmentId, "string", StringComparison.OrdinalIgnoreCase))
        {
            finalEquipmentId = equipmentId.Trim();
            var eq = await db.Equipment
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ClientId == clientId
                                       && (siteId == Guid.Empty || x.SiteId == siteId || x.SiteId == Guid.Empty)
                                       && x.EquipmentId == finalEquipmentId, ct);

            if (eq is not null && eq.Type is "Tablet" or "EdgeBox" or "GPS Device" or "OCR Camera")
            {
                throw TaskApiException.EquipmentTypeInvalid($"Equipment '{finalEquipmentId}' ({eq.Type}) cannot execute container move tasks.");
            }
        }

        // 5. Validate operator rule
        if (!string.IsNullOrWhiteSpace(operatorId))
        {
            var trimmedOpId = operatorId.Trim();
            var op = await db.Operators
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ClientId == clientId && (x.OperatorId == trimmedOpId || x.Id.ToString() == trimmedOpId), ct);
            operatorId = op?.OperatorId ?? trimmedOpId;
            assignedOpName = op?.Name;
            if (string.IsNullOrWhiteSpace(assignedOpName))
            {
                assignedOpName = await ResolveOperatorNameFromAdminDbAsync(operatorId, ct) ?? operatorNameOverride ?? operatorId;
            }

            if (status == YardTaskStatus.UNASSIGNED)
            {
                status = YardTaskStatus.ASSIGNED; // Server auto-promotes
            }
        }
        else if (allowOperatorNameWithoutId && !string.IsNullOrWhiteSpace(operatorNameOverride))
        {
            var trimmedOpName = operatorNameOverride.Trim();
            var matchedOp = await db.Operators
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ClientId == clientId &&
                    (x.Name.ToUpper() == trimmedOpName.ToUpper() ||
                     x.OperatorId.ToUpper() == trimmedOpName.ToUpper() ||
                     x.Id.ToString().ToUpper() == trimmedOpName.ToUpper()), ct);

            operatorId = matchedOp?.OperatorId
                ?? (!string.IsNullOrWhiteSpace(fallbackOperatorId) ? fallbackOperatorId.Trim() : null);
            assignedOpName = matchedOp?.Name ?? trimmedOpName;
            if (status == YardTaskStatus.UNASSIGNED)
            {
                status = YardTaskStatus.ASSIGNED;
            }
        }
        else if (status == YardTaskStatus.COMPLETED && !string.IsNullOrWhiteSpace(fallbackOperatorId))
        {
            var resolvedFallback = await ResolveFallbackOperatorAsync(clientId, fallbackOperatorId, operatorNameOverride, ct);
            operatorId = resolvedFallback.OperatorId;
            assignedOpName = resolvedFallback.OperatorName;
        }
        else if (status is YardTaskStatus.ASSIGNED or YardTaskStatus.IN_PROGRESS or YardTaskStatus.ARRIVED_AT_PICKUP or YardTaskStatus.PICKUP_DONE or YardTaskStatus.IN_REVIEW)
        {
            throw TaskApiException.OperatorRequired();
        }

        // 6. Resolve source: use provided source if present; otherwise default to container's current location (or GATE)
        string effectiveSource;
        if (!string.IsNullOrWhiteSpace(source))
        {
            effectiveSource = source.Trim().ToUpperInvariant();
            await ValidateSlotOrLocationAsync(clientId, siteId, effectiveSource, resolvedSize, ct);
        }
        else
        {
            effectiveSource = placement?.ParkingLocation ?? "GATE";
        }

        if (!string.IsNullOrWhiteSpace(finalDestination) && string.Equals(effectiveSource, finalDestination, StringComparison.OrdinalIgnoreCase))
        {
            throw TaskApiException.SameLocation();
        }

        string resolvedCycle = !string.IsNullOrWhiteSpace(cycle)
            ? cycle.Trim().ToUpperInvariant()
            : ResolveCycleFromContainer(normContainer, effectiveSource, finalDestination, notes);

        // 7. Check for blocking containers stacked above this container
        var blockingPlacements = new List<Domain.Entities.ContainerPlacement>();
        if (placement is not null)
        {
            blockingPlacements = await db.ContainerPlacements
                .AsNoTracking()
                .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.RemovedAt == null
                    && x.Bay == placement.Bay && x.RowCode == placement.RowCode
                    && x.LogicalStackNumber == placement.LogicalStackNumber
                    && x.Tier > placement.Tier)
                .OrderByDescending(x => x.Tier) // Topmost first
                .ToListAsync(ct);
        }

        var linkedTasks = new List<YardTask>();
        string? groupId = null;
        var dependsOn = new List<string>();

        // Fetch settings for temp area
        var settings = await GetSettingsEntityAsync(clientId, siteId, ct);
        var tempArea = settings.TempArea;

        if (blockingPlacements.Count > 0 && status != YardTaskStatus.COMPLETED)
        {
            groupId = "GRP-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
            string? previousDigOutId = null;

            for (var i = 0; i < blockingPlacements.Count; i++)
            {
                var bp = blockingPlacements[i];
                var digOutId = await GenerateTaskIdAsync(clientId, ct);
                var digStatus = i == 0 ? YardTaskStatus.UNASSIGNED : YardTaskStatus.WAITING;
                var digDeps = previousDigOutId is null ? new List<string>() : [previousDigOutId];

                var nowDig = DateTimeOffset.UtcNow;
                var digTask = new YardTask
                {
                    Id = digOutId,
                    ClientId = clientId,
                    SiteId = siteId,
                    Type = TaskType.REHANDLE,
                    Priority = TaskPriority.HIGH,
                    Status = digStatus,
                    ContainerNo = bp.ContainerNumber,
                    Source = bp.ParkingLocation,
                    Destination = tempArea,
                    EquipmentId = finalEquipmentId,
                    Due = finalDue,
                    Sla = ComputeSla(finalDue, digStatus),
                    CreatedAt = nowDig,
                    CreatedBy = createdBy,
                    UpdatedAt = nowDig,
                    Notes = $"Dig-out step {i + 1} for target {normContainer}",
                    ContainerSize = bp.Size == ContainerSize.Ft40 ? "40FT" : "20FT",
                    Cycle = resolvedCycle,
                    GroupId = groupId,
                    DependsOnJson = SerializeStringList(digDeps),
                    Steps = CreateDefaultSteps(digOutId, bp.ParkingLocation, tempArea),
                    Validations = CreateDefaultValidations(digOutId)
                };

                AppendStatusHistory(digTask, null, digStatus.ToString(), createdBy, nowDig);
                linkedTasks.Add(digTask);
                await db.Tasks.AddAsync(digTask, ct);
                previousDigOutId = digOutId;
            }

            status = YardTaskStatus.WAITING;
            if (previousDigOutId is not null)
            {
                dependsOn.Add(previousDigOutId);
            }
        }

        // 8. Create main task
        var mainTaskId = await GenerateTaskIdAsync(clientId, ct);
        var nowMain = DateTimeOffset.UtcNow;
        var mainTask = new YardTask
        {
            Id = mainTaskId,
            ClientId = clientId,
            SiteId = siteId,
            Type = type,
            Priority = priority,
            Status = status,
            ContainerNo = normContainer,
            ContainerSize = resolvedSize,
            Cycle = resolvedCycle,
            ContainerType = containerType?.Trim(),
            IsoCode = isoCode?.Trim(),
            Source = effectiveSource,
            Destination = finalDestination,
            EquipmentId = finalEquipmentId,
            OperatorId = operatorId,
            OperatorName = assignedOpName,
            Due = finalDue,
            Sla = ComputeSla(finalDue, status),
            CreatedAt = nowMain,
            CreatedBy = createdBy,
            UpdatedAt = nowMain,
            Notes = notes,
            GroupId = groupId,
            DependsOnJson = SerializeStringList(dependsOn),
            OverrideReason = overrideReason,
            AiScore = aiScore,
            PlannedStartTime = plannedStartTime?.ToUniversalTime(),
            CustomerReference = NormalizeOptionalTrimmed(customerReference, 150),
            MovementCategory = NormalizeOptionalTrimmed(movementCategory, 100),
            SpecialHandling = NormalizeOptionalTrimmed(specialHandling, 100),
            Steps = CreateDefaultSteps(mainTaskId, effectiveSource, finalDestination),
            Validations = CreateDefaultValidations(mainTaskId),
            CompletedAt = status == YardTaskStatus.COMPLETED ? nowMain : null
        };
        if (mainTask.Status == YardTaskStatus.COMPLETED)
        {
            TaskLifecycleHelper.MarkAllStepsCompleted(mainTask, updatedDestination: null, nowMain);
        }
        AppendStatusHistory(mainTask, null, status.ToString(), createdBy, nowMain);

        await db.Tasks.AddAsync(mainTask, ct);

        if (mainTask.Status == YardTaskStatus.COMPLETED)
        {
            var movedPlacement = await SyncPlacementOnTaskCompletedAsync(mainTask, nowMain, ct);
            if (recordManualYardEventOnCompleted)
            {
                await RecordManualMoveYardEventAsync(mainTask, movedPlacement, nowMain, ct);
            }
        }

        // Audit log
        var destAudit = string.IsNullOrWhiteSpace(finalDestination)
            ? "unassigned destination"
            : destinationAutoSuggested
                ? $"{finalDestination} (AI auto-suggested, score {aiScore:0.##}{(string.IsNullOrWhiteSpace(aiMatchedRuleName) ? string.Empty : $", rule: {aiMatchedRuleName}")})"
                : finalDestination;
        await AddAuditLogAsync(clientId, siteId, mainTaskId, "task", "CREATE", $"Task created for container {normContainer} from {effectiveSource} to {destAudit}", createdBy, ct);

        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        await TaskLifecycleHelper.SafeNotifyAsync(
            taskNotifier,
            TaskLifecycleHelper.ToNotification(mainTask, mainTask.Status, createdBy, trigger: "API_CREATE"),
            logger,
            ct);
        foreach (var linked in linkedTasks)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(linked, linked.Status, createdBy, trigger: "API_CREATE_LINKED"),
                logger,
                ct);
        }

        if (gateHighRiskClient is not null)
        {
            var hrAuth = requestContext?.GetAuthorizationHeader();
            var mainEventType = mainTask.Status == YardTaskStatus.COMPLETED ? "TASK_COMPLETED" : "TASK_CREATED";
            await gateHighRiskClient.NotifyActivitySafeAsync(
                new HighRiskActivityPublishRequest(
                    mainTask.ClientId,
                    mainTask.SiteId,
                    mainTask.ContainerNo,
                    mainEventType,
                    mainTask.Status == YardTaskStatus.COMPLETED
                        ? $"Task {mainTask.Id} ({mainTask.Type}) created and marked completed at {mainTask.Destination}."
                        : $"Task {mainTask.Id} ({mainTask.Type}) created from {mainTask.Source} to {mainTask.Destination}.",
                    createdBy,
                    mainTask.CompletedAt ?? mainTask.CreatedAt,
                    mainTask.Destination,
                    hrAuth),
                CancellationToken.None);

            foreach (var linked in linkedTasks)
            {
                await gateHighRiskClient.NotifyActivitySafeAsync(
                    new HighRiskActivityPublishRequest(
                        linked.ClientId,
                        linked.SiteId,
                        linked.ContainerNo,
                        "TASK_CREATED",
                        $"Linked task {linked.Id} ({linked.Type}) created from {linked.Source} to {linked.Destination}.",
                        createdBy,
                        linked.CreatedAt,
                        linked.Destination,
                        hrAuth),
                    CancellationToken.None);
            }
        }

        var linkedDtos = linkedTasks.Select(t => MapToDto(t)).ToList();
        return (MapToDto(mainTask, subTasks: linkedDtos.Count > 0 ? linkedDtos : null), linkedDtos);
    }

    public async Task<CreateLinkedTasksResponse> CreateLinkedTasksAsync(
        Guid clientId,
        Guid siteId,
        string createdBy,
        CreateLinkedTasksRequest request,
        CancellationToken ct)
    {
        if (request == null)
        {
            throw new TaskApiException(400, "REQUEST_REQUIRED", "Request body is required.");
        }

        var taskItems = request.GetEffectiveTaskList();
        if (taskItems == null || taskItems.Count == 0)
        {
            throw new TaskApiException(400, "TASKS_REQUIRED", "At least one task item must be provided for linked tasks.");
        }

        var finalGroupId = !string.IsNullOrWhiteSpace(request.GroupId)
            ? request.GroupId.Trim()
            : "GRP-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        var createdEntities = new List<YardTask>();
        string? previousTaskId = null;
        var baseTaskId = await GenerateTaskIdAsync(clientId, ct);
        var baseTaskNumber = int.TryParse(baseTaskId.Length > 4 ? baseTaskId[4..] : string.Empty, out var parsedBase)
            ? parsedBase
            : 1001;

        for (var i = 0; i < taskItems.Count; i++)
        {
            var item = taskItems[i];
            if (string.IsNullOrWhiteSpace(item.ContainerNo))
            {
                throw new TaskApiException(400, "CONTAINER_REQUIRED", $"Container number is required for task at index {i}.");
            }

            var normContainer = item.ContainerNo.Trim().ToUpperInvariant();

            // 1. Check Holds
            var activeHold = await db.ContainerHolds
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNo == normContainer && x.IsActive, ct);

            if (activeHold is not null)
            {
                throw TaskApiException.ContainerOnHold(normContainer, activeHold.Type, activeHold.Reason);
            }

            if (gateHoldReader is not null)
            {
                var gateHold = await gateHoldReader.GetFirstActiveHoldAsync(clientId, siteId, normContainer, ct);
                if (gateHold is not null)
                {
                    throw TaskApiException.GateHoldConflict(normContainer, gateHold.Type, gateHold.Ref);
                }
            }

            // 2. Validate Due Date (Optional)
            DateTimeOffset? finalDue = null;
            if (item.Due.HasValue && item.Due.Value != default)
            {
                if (item.Due.Value <= DateTimeOffset.UtcNow)
                {
                    throw TaskApiException.DueInvalid();
                }
                finalDue = item.Due.Value;
            }

            // Active placement for container
            var placement = await db.ContainerPlacements
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNumber == normContainer && x.RemovedAt == null, ct);

            // 3. Resolve Destination & Override
            var finalDestination = (item.GetEffectiveDestination() ?? string.Empty).Trim().ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(item.OverrideSlot))
            {
                if (string.IsNullOrWhiteSpace(item.OverrideReason) || item.OverrideReason.Length > 200)
                {
                    throw TaskApiException.OverrideReasonRequired();
                }
                finalDestination = item.OverrideSlot.Trim().ToUpperInvariant();
            }

            string? effectiveSize = item.GetEffectiveContainerSize() ?? item.ContainerSize;
            string resolvedSize = await ResolveContainerSizeAsync(effectiveSize, normContainer, placement, item.Notes, finalDestination, item.GetEffectiveSource(), ct);

            // Validate destination slot part against yard (accepting optional tier suffix G or 1-9, and even stacks for 40FT)
            await ValidateSlotOrLocationAsync(clientId, siteId, finalDestination, resolvedSize, ct);

            // 4. Validate equipment (Optional)
            string? assignedOpName = null;
            string? finalEquipmentId = null;
            if (!string.IsNullOrWhiteSpace(item.EquipmentId) && !string.Equals(item.EquipmentId, "string", StringComparison.OrdinalIgnoreCase))
            {
                finalEquipmentId = item.EquipmentId.Trim();
                var eq = await db.Equipment
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ClientId == clientId && x.EquipmentId == finalEquipmentId, ct);

                if (eq is not null && eq.Type is "Tablet" or "EdgeBox" or "GPS Device" or "OCR Camera")
                {
                    throw TaskApiException.EquipmentTypeInvalid($"Equipment '{finalEquipmentId}' ({eq.Type}) cannot execute container move tasks.");
                }
            }

            // 5. Validate operator rule
            if (!string.IsNullOrWhiteSpace(item.OperatorId))
            {
                var op = await db.Operators
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ClientId == clientId && x.OperatorId == item.OperatorId, ct);
                assignedOpName = op?.Name;
                if (string.IsNullOrWhiteSpace(assignedOpName))
                {
                    assignedOpName = await ResolveOperatorNameFromAdminDbAsync(item.OperatorId, ct) ?? item.OperatorId;
                }
            }

            // 6. Resolve source
            string effectiveSource;
            var rawSource = item.GetEffectiveSource();
            if (!string.IsNullOrWhiteSpace(rawSource))
            {
                effectiveSource = rawSource.Trim().ToUpperInvariant();
                await ValidateSlotOrLocationAsync(clientId, siteId, effectiveSource, resolvedSize, ct);
            }
            else
            {
                effectiveSource = placement?.ParkingLocation ?? "GATE";
            }

            if (!string.IsNullOrWhiteSpace(finalDestination) && string.Equals(effectiveSource, finalDestination, StringComparison.OrdinalIgnoreCase))
            {
                throw TaskApiException.SameLocation();
            }

            var taskType = ParseTaskTypeOrThrow(item.Type);
            var taskPriority = Enum.TryParse<TaskPriority>(item.Priority, true, out var pp) ? pp : TaskPriority.MEDIUM;

            string resolvedCycle = !string.IsNullOrWhiteSpace(item.Cycle)
                ? item.Cycle.Trim().ToUpperInvariant()
                : ResolveCycleFromContainer(normContainer, effectiveSource, finalDestination, item.Notes);

            // 7. Status & Dependencies
            YardTaskStatus taskStatus;
            var dependsOn = new List<string>();

            if (i == 0)
            {
                if (!string.IsNullOrWhiteSpace(item.OperatorId))
                {
                    taskStatus = YardTaskStatus.ASSIGNED;
                }
                else if (Enum.TryParse<YardTaskStatus>(item.Status, true, out var ps) && ps != YardTaskStatus.WAITING)
                {
                    taskStatus = ps;
                }
                else
                {
                    taskStatus = YardTaskStatus.UNASSIGNED;
                }
            }
            else
            {
                taskStatus = YardTaskStatus.WAITING;
                if (!string.IsNullOrEmpty(previousTaskId))
                {
                    dependsOn.Add(previousTaskId);
                }
            }

            var taskId = $"TSK-{baseTaskNumber + i:D6}";
            var now = DateTimeOffset.UtcNow;

            var taskEntity = new YardTask
            {
                Id = taskId,
                ClientId = clientId,
                SiteId = siteId,
                Type = taskType,
                Priority = taskPriority,
                Status = taskStatus,
                ContainerNo = normContainer,
                ContainerSize = resolvedSize,
                Cycle = resolvedCycle,
                ContainerType = item.ContainerType?.Trim(),
                IsoCode = item.IsoCode?.Trim(),
                Source = effectiveSource,
                Destination = finalDestination,
                EquipmentId = finalEquipmentId,
                OperatorId = item.OperatorId,
                OperatorName = assignedOpName,
                Due = finalDue,
                Sla = ComputeSla(finalDue, taskStatus),
                CreatedAt = now,
                CreatedBy = createdBy,
                UpdatedAt = now,
                Notes = item.Notes ?? request.Notes,
                GroupId = finalGroupId,
                DependsOnJson = SerializeStringList(dependsOn),
                OverrideReason = item.OverrideReason,
                AiScore = item.AiScore,
                PlannedStartTime = item.PlannedStartTime?.ToUniversalTime(),
                CustomerReference = NormalizeOptionalTrimmed(item.CustomerReference, 150),
                MovementCategory = NormalizeOptionalTrimmed(item.MovementCategory, 100),
                SpecialHandling = NormalizeOptionalTrimmed(item.SpecialHandling, 100),
                Steps = CreateDefaultSteps(taskId, effectiveSource, finalDestination),
                Validations = CreateDefaultValidations(taskId)
            };

            AppendStatusHistory(taskEntity, null, taskStatus.ToString(), createdBy, now);
            createdEntities.Add(taskEntity);
            previousTaskId = taskId;
        }

        foreach (var createdEntity in createdEntities)
        {
            await db.Tasks.AddAsync(createdEntity, ct);
        }

        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        // Determine which task is the MainTask
        YardTask mainTaskEntity;
        if (request.MainTask != null)
        {
            mainTaskEntity = createdEntities.Last();
        }
        else if (!string.IsNullOrWhiteSpace(request.TargetContainerNo))
        {
            var targetNorm = request.TargetContainerNo.Trim().ToUpperInvariant();
            mainTaskEntity = createdEntities.FirstOrDefault(e => e.ContainerNo == targetNorm) ?? createdEntities.Last();
        }
        else
        {
            mainTaskEntity = createdEntities.Last();
        }

        await AddAuditLogAsync(clientId, siteId, mainTaskEntity.Id, "task", "CREATE_LINKED",
            $"Created {createdEntities.Count} linked tasks under group {finalGroupId}", createdBy, ct);

        var subTaskEntities = createdEntities.Where(e => e.Id != mainTaskEntity.Id).ToList();
        var subTaskDtos = subTaskEntities.Select(e => MapToDto(e)).ToList();
        var mainTaskDto = MapToDto(mainTaskEntity, subTasks: subTaskDtos);

        var allTaskDtos = createdEntities.Select(e => e.Id == mainTaskEntity.Id ? mainTaskDto : MapToDto(e)).ToList();

        foreach (var createdEntity in createdEntities)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(createdEntity, createdEntity.Status, createdBy, trigger: "API_CREATE_LINKED"),
                logger,
                ct);
        }

        return new CreateLinkedTasksResponse
        {
            GroupId = finalGroupId,
            TotalTasks = createdEntities.Count,
            MainTask = mainTaskDto,
            Tasks = allTaskDtos
        };
    }

    public async Task<TaskDto> PatchTaskAsync(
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
        string? status = null)
    {
        var task = await db.Tasks
            .Include(x => x.Steps)
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == taskId && !x.IsDeleted, ct)
            ?? throw new NotFoundException($"Task '{taskId}' was not found.");

        if (task.Status is YardTaskStatus.COMPLETED or YardTaskStatus.CANCELLED)
        {
            throw TaskApiException.TaskFinal(taskId);
        }

        var initialStatus = task.Status;
        var initialDestination = task.Destination;

        if (!string.IsNullOrWhiteSpace(containerSize))
            task.ContainerSize = NormalizeContainerSize(containerSize);

        if (!string.IsNullOrWhiteSpace(cycle))
            task.Cycle = cycle.Trim().ToUpperInvariant();

        if (!string.IsNullOrWhiteSpace(containerType))
            task.ContainerType = containerType.Trim();

        if (!string.IsNullOrWhiteSpace(isoCode))
            task.IsoCode = isoCode.Trim();

        if (priority.HasValue)
            task.Priority = priority.Value;

        if (notes is not null)
            task.Notes = notes;

        if (due.HasValue)
        {
            if (due.Value <= DateTimeOffset.UtcNow)
                throw TaskApiException.DueInvalid();
            task.Due = due.Value;
            task.Sla = ComputeSla(task.Due.Value, task.Status);
        }

        if (!string.IsNullOrWhiteSpace(equipmentId))
        {
            var eq = await db.Equipment.AsNoTracking().FirstOrDefaultAsync(x => x.ClientId == clientId && x.EquipmentId == equipmentId, ct);
            if (eq is null)
                throw TaskApiException.EquipmentUnknown(equipmentId);
            task.EquipmentId = equipmentId;
        }

        if (!string.IsNullOrWhiteSpace(operatorId))
        {
            var trimmedOp = operatorId.Trim();
            var op = await db.Operators.AsNoTracking().FirstOrDefaultAsync(x => x.ClientId == clientId && (x.OperatorId == trimmedOp || x.Id.ToString() == trimmedOp), ct);
            var resolvedOpId = op?.OperatorId ?? trimmedOp;
            var opName = op?.Name;
            if (string.IsNullOrWhiteSpace(opName))
            {
                opName = await ResolveOperatorNameFromAdminDbAsync(resolvedOpId, ct) ?? resolvedOpId;
            }
            task.OperatorId = resolvedOpId;
            task.OperatorName = opName;

            if (task.Status == YardTaskStatus.UNASSIGNED)
            {
                task.Status = YardTaskStatus.ASSIGNED;
            }
        }

        if (!string.IsNullOrWhiteSpace(source))
        {
            var newSource = source.Trim().ToUpperInvariant();
            if (string.Equals(newSource, task.Destination, StringComparison.OrdinalIgnoreCase))
            {
                throw TaskApiException.SameLocation();
            }
            await ValidateSlotOrLocationAsync(clientId, siteId, newSource, task.ContainerSize, ct);
            task.Source = newSource;
            if (task.Steps != null)
            {
                foreach (var step in task.Steps)
                {
                    if (step.No == 1 && step.State == StepState.PENDING)
                    {
                        step.Label = $"Pick up container at {newSource}";
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(destination))
        {
            var newDestination = destination.Trim().ToUpperInvariant();
            if (string.Equals(task.Source, newDestination, StringComparison.OrdinalIgnoreCase))
            {
                throw TaskApiException.SameLocation();
            }
            await ValidateSlotOrLocationAsync(clientId, siteId, newDestination, task.ContainerSize, ct);
            task.Destination = newDestination;
            if (task.Steps != null)
            {
                foreach (var step in task.Steps)
                {
                    if (step.No == 2 && step.State == StepState.PENDING)
                    {
                        step.Label = $"Move to destination {newDestination}";
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<YardTaskStatus>(status, true, out var newStatus))
        {
            if (newStatus != task.Status)
            {
                var oldStatus = task.Status;
                if (newStatus == YardTaskStatus.CANCELLED)
                {
                    task.Status = YardTaskStatus.CANCELLED;
                    task.CompletedAt = DateTimeOffset.UtcNow;
                }
                else if (newStatus == YardTaskStatus.COMPLETED)
                {
                    task.Status = YardTaskStatus.COMPLETED;
                    task.CompletedAt = DateTimeOffset.UtcNow;
                    if (task.Steps != null)
                    {
                        foreach (var s in task.Steps)
                        {
                            s.State = StepState.COMPLETED;
                            s.CompletedAt ??= DateTimeOffset.UtcNow;
                        }
                    }
                }
                else if (newStatus is YardTaskStatus.ASSIGNED or YardTaskStatus.IN_PROGRESS or YardTaskStatus.ARRIVED_AT_PICKUP or YardTaskStatus.PICKUP_DONE or YardTaskStatus.IN_REVIEW)
                {
                    if (string.IsNullOrWhiteSpace(task.OperatorId))
                    {
                        throw TaskApiException.OperatorRequired();
                    }
                    task.Status = newStatus;
                    ApplyStepProgressionForStatus(task, newStatus, DateTimeOffset.UtcNow);
                }
                else if (newStatus == YardTaskStatus.UNASSIGNED)
                {
                    task.Status = YardTaskStatus.UNASSIGNED;
                    task.OperatorId = null;
                    task.OperatorName = null;
                }
                else
                {
                    task.Status = newStatus;
                }

                AppendStatusHistory(task, oldStatus.ToString(), task.Status.ToString(), performedBy, DateTimeOffset.UtcNow);
            }
        }

        task.UpdatedAt = DateTimeOffset.UtcNow;
        await AddAuditLogAsync(clientId, siteId, taskId, "task", "EDIT", $"Task updated: priority={task.Priority}, operator={task.OperatorId}, equipment={task.EquipmentId}, source={task.Source}, destination={task.Destination}", performedBy, ct);

        IReadOnlyList<TaskStatusNotificationDto> syncNotifications = [];
        if (task.Status != initialStatus &&
            task.Status is YardTaskStatus.IN_PROGRESS or YardTaskStatus.ARRIVED_AT_PICKUP or YardTaskStatus.PICKUP_DONE or YardTaskStatus.IN_REVIEW)
        {
            var effectiveSyncService = syncService ?? new TaskYardEventSyncService(db);
            syncNotifications = await effectiveSyncService.SyncOnTaskStartedAsync(task, initialStatus, ct);
        }

        if (task.Status != initialStatus && task.Status == YardTaskStatus.COMPLETED)
        {
            await SyncPlacementOnTaskCompletedAsync(task, task.CompletedAt ?? DateTimeOffset.UtcNow, ct);
        }

        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        if (syncNotifications.Count > 0)
        {
            foreach (var notification in syncNotifications)
            {
                await TaskLifecycleHelper.SafeNotifyAsync(taskNotifier, notification, logger, ct);
            }
        }
        else
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(
                    task,
                    initialStatus,
                    performedBy,
                    trigger: "API_PATCH",
                    previousDestination: string.Equals(task.Destination, initialDestination, StringComparison.OrdinalIgnoreCase) ? null : initialDestination),
                logger,
                ct);
        }

        return MapToDto(task);
    }

    public async Task<TaskDto> UpdateStatusAsync(
        Guid clientId,
        Guid siteId,
        string taskId,
        string performedBy,
        YardTaskStatus status,
        string? operatorId,
        CancellationToken ct,
        string? fallbackOperatorName = null,
        string? idempotencyKey = null,
        IReadOnlyList<string>? userAliases = null)
    {
        var cachedDto = await TryGetIdempotentResponseAsync(clientId, siteId, taskId, "STATUS", idempotencyKey, ct);
        if (cachedDto is not null)
        {
            return cachedDto;
        }

        var task = await db.Tasks
            .Include(x => x.Steps)
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == taskId && !x.IsDeleted, ct)
            ?? throw new NotFoundException($"Task '{taskId}' was not found.");

        if (status == YardTaskStatus.CANCELLED)
        {
            throw new BadRequestException("TaskStatus CANCELLED is not accepted by status endpoint. Use the cancel endpoint instead.");
        }

        if (task.Status is YardTaskStatus.COMPLETED or YardTaskStatus.CANCELLED)
        {
            throw TaskApiException.TaskFinal(taskId);
        }

        // Rule: Moving to ASSIGNED, IN_PROGRESS, ARRIVED_AT_PICKUP, PICKUP_DONE, or IN_REVIEW needs an operator
        if (status is YardTaskStatus.ASSIGNED or YardTaskStatus.IN_PROGRESS or YardTaskStatus.ARRIVED_AT_PICKUP or YardTaskStatus.PICKUP_DONE or YardTaskStatus.IN_REVIEW)
        {
            var opId = !string.IsNullOrWhiteSpace(operatorId) ? operatorId.Trim() : task.OperatorId;
            if (string.IsNullOrWhiteSpace(opId))
            {
                var fallback = await ResolveFallbackOperatorAsync(clientId, siteId, performedBy, fallbackOperatorName, userAliases, ct);
                if (string.IsNullOrWhiteSpace(fallback.OperatorId))
                {
                    throw TaskApiException.OperatorRequired();
                }

                task.OperatorId = fallback.OperatorId;
                task.OperatorName = fallback.OperatorName;
            }
            else
            {
                var opUpper = opId.ToUpperInvariant();
                var op = await db.Operators.AsNoTracking().FirstOrDefaultAsync(
                    x => x.ClientId == clientId && (x.OperatorId.ToUpper() == opUpper || x.Id.ToString().ToUpper() == opUpper || x.Name.ToUpper() == opUpper), ct);
                var resolvedOpId = op?.OperatorId ?? opId;
                var opName = op?.Name;
                if (string.IsNullOrWhiteSpace(opName))
                {
                    opName = await ResolveOperatorNameFromAdminDbAsync(resolvedOpId, ct) ?? fallbackOperatorName ?? resolvedOpId;
                }
                task.OperatorId = resolvedOpId;
                task.OperatorName = opName;
            }
        }
        else if (status == YardTaskStatus.UNASSIGNED)
        {
            task.OperatorId = null;
            task.OperatorName = null;
        }

        // Rule: A task cannot start (IN_PROGRESS, ARRIVED_AT_PICKUP, PICKUP_DONE, IN_REVIEW) or complete while any task in dependsOn is not COMPLETED
        if (status is YardTaskStatus.IN_PROGRESS or YardTaskStatus.ARRIVED_AT_PICKUP or YardTaskStatus.PICKUP_DONE or YardTaskStatus.IN_REVIEW or YardTaskStatus.COMPLETED)
        {
            var deps = DeserializeStringList(task.DependsOnJson);
            if (deps.Count > 0)
            {
                var pendingDeps = await db.Tasks
                    .AsNoTracking()
                    .AnyAsync(x => x.ClientId == clientId && x.SiteId == siteId && deps.Contains(x.Id) && x.Status != YardTaskStatus.COMPLETED && !x.IsDeleted, ct);

                if (pendingDeps)
                {
                    throw TaskApiException.DependencyPending(taskId);
                }
            }
        }

        var statusNow = DateTimeOffset.UtcNow;
        ApplyStepProgressionForStatus(task, status, statusNow);

        var oldStatusVal = task.Status;
        task.Status = status;
        task.UpdatedAt = statusNow;
        task.Sla = ComputeSla(task.Due, task.Status);

        AppendStatusHistory(task, oldStatusVal.ToString(), status.ToString(), performedBy, statusNow);

        await AddAuditLogAsync(clientId, siteId, taskId, "task", "STATUS_CHANGE", $"Status changed to {status} by {performedBy}", performedBy, ct);

        IReadOnlyList<TaskStatusNotificationDto> syncNotifications = [];
        if (status is YardTaskStatus.IN_PROGRESS or YardTaskStatus.ARRIVED_AT_PICKUP or YardTaskStatus.PICKUP_DONE or YardTaskStatus.IN_REVIEW)
        {
            var effectiveSyncService = syncService ?? new TaskYardEventSyncService(db);
            syncNotifications = await effectiveSyncService.SyncOnTaskStartedAsync(task, oldStatusVal, ct);
        }

        if (status == YardTaskStatus.COMPLETED)
        {
            task.CompletedAt ??= DateTimeOffset.UtcNow;
            await SyncPlacementOnTaskCompletedAsync(task, task.CompletedAt.Value, ct);
        }

        var resultDto = MapToDto(task);
        await StageIdempotencyRecordAsync(clientId, siteId, taskId, "STATUS", idempotencyKey, resultDto, ct);
        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        if (syncNotifications.Count > 0)
        {
            foreach (var notification in syncNotifications)
            {
                await TaskLifecycleHelper.SafeNotifyAsync(taskNotifier, notification, logger, ct);
            }
        }
        else
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(task, oldStatusVal, performedBy, trigger: "API_STATUS"),
                logger,
                ct);
        }

        if (gateHighRiskClient is not null &&
            task.Status == YardTaskStatus.COMPLETED &&
            oldStatusVal != YardTaskStatus.COMPLETED)
        {
            await gateHighRiskClient.NotifyActivitySafeAsync(
                new HighRiskActivityPublishRequest(
                    task.ClientId,
                    task.SiteId,
                    task.ContainerNo,
                    "TASK_COMPLETED",
                    $"Task {task.Id} ({task.Type}) completed at {task.Destination}.",
                    performedBy,
                    task.CompletedAt ?? DateTimeOffset.UtcNow,
                    task.Destination,
                    requestContext?.GetAuthorizationHeader()),
                CancellationToken.None);
        }

        return resultDto;
    }

    public async Task<TaskDto> CompleteTaskAsync(
        Guid clientId,
        Guid siteId,
        string taskId,
        string performedBy,
        int? stepNo,
        CancellationToken ct,
        string? idempotencyKey = null)
    {
        var cachedDto = await TryGetIdempotentResponseAsync(clientId, siteId, taskId, "COMPLETE", idempotencyKey, ct);
        if (cachedDto is not null)
        {
            return cachedDto;
        }

        var task = await db.Tasks
            .Include(x => x.Steps)
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == taskId && !x.IsDeleted, ct)
            ?? throw new NotFoundException($"Task '{taskId}' was not found.");

        if (task.Status is YardTaskStatus.COMPLETED or YardTaskStatus.CANCELLED)
        {
            throw TaskApiException.TaskFinal(taskId);
        }

        // Check dependencies
        var deps = DeserializeStringList(task.DependsOnJson);
        if (deps.Count > 0)
        {
            var pendingDeps = await db.Tasks
                .AsNoTracking()
                .AnyAsync(x => x.ClientId == clientId && x.SiteId == siteId && deps.Contains(x.Id) && x.Status != YardTaskStatus.COMPLETED && !x.IsDeleted, ct);

            if (pendingDeps)
            {
                throw TaskApiException.DependencyPending(taskId);
            }
        }

        var now = DateTimeOffset.UtcNow;
        var oldStatus = task.Status;
        IReadOnlyList<(YardTask Task, YardTaskStatus PreviousStatus)> unlocked = [];

        if (stepNo.HasValue && stepNo.Value < 3)
        {
            // Complete specific step
            var targetStep = task.Steps.FirstOrDefault(s => s.No == stepNo.Value);
            if (targetStep is not null)
            {
                targetStep.State = StepState.COMPLETED;
                targetStep.CompletedAt = now;
            }

            // Start next step
            var nextStep = task.Steps.FirstOrDefault(s => s.No == stepNo.Value + 1);
            if (nextStep is not null)
            {
                nextStep.State = StepState.IN_PROGRESS;
            }

            task.Status = YardTaskStatus.IN_PROGRESS;
            task.UpdatedAt = now;
        }
        else
        {
            // Complete whole task (all steps)
            TaskLifecycleHelper.MarkAllStepsCompleted(task, updatedDestination: null, now);

            task.Status = YardTaskStatus.COMPLETED;
            task.CompletedAt = now;
            task.UpdatedAt = now;
            task.Sla = SlaState.ON_TRACK;
            AppendStatusHistory(task, oldStatus.ToString(), YardTaskStatus.COMPLETED.ToString(), performedBy, now);

            // UNLOCK NEXT LINKED TASK IN CASCADING CHAIN
            unlocked = await TaskLifecycleHelper.UnlockWaitingTasksAsync(db, clientId, siteId, task, performedBy, now, ct);

            await SyncPlacementOnTaskCompletedAsync(task, now, ct);
        }

        await AddAuditLogAsync(clientId, siteId, taskId, "task", "STATUS_CHANGE", $"Task completed: step={stepNo}", performedBy, ct);
        var completedDto = MapToDto(task);
        await StageIdempotencyRecordAsync(clientId, siteId, taskId, "COMPLETE", idempotencyKey, completedDto, ct);
        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        var unlockedIds = unlocked.Select(x => x.Task.Id).ToList();
        await TaskLifecycleHelper.SafeNotifyAsync(
            taskNotifier,
            TaskLifecycleHelper.ToNotification(task, oldStatus, performedBy, trigger: "API_COMPLETE", unlockedTaskIds: unlockedIds),
            logger,
            ct);

        foreach (var (unlockedTask, unlockedPrevStatus) in unlocked)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(unlockedTask, unlockedPrevStatus, performedBy, trigger: "CASCADE_UNLOCK"),
                logger,
                ct);
        }

        if (gateHighRiskClient is not null && task.Status == YardTaskStatus.COMPLETED)
        {
            await gateHighRiskClient.NotifyActivitySafeAsync(
                new HighRiskActivityPublishRequest(
                    task.ClientId,
                    task.SiteId,
                    task.ContainerNo,
                    "TASK_COMPLETED",
                    $"Task {task.Id} ({task.Type}) completed at {task.Destination}.",
                    performedBy,
                    task.CompletedAt ?? DateTimeOffset.UtcNow,
                    task.Destination,
                    requestContext?.GetAuthorizationHeader()),
                CancellationToken.None);
        }

        return completedDto;
    }

    public async Task CancelTaskAsync(Guid clientId, Guid siteId, string taskId, string performedBy, CancellationToken ct)
    {
        var task = await db.Tasks
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == taskId && !x.IsDeleted, ct)
            ?? throw new NotFoundException($"Task '{taskId}' was not found.");

        if (task.Status is YardTaskStatus.COMPLETED or YardTaskStatus.CANCELLED)
        {
            throw TaskApiException.TaskFinal(taskId);
        }

        var oldStatus = task.Status;
        var now = DateTimeOffset.UtcNow;
        task.Status = YardTaskStatus.CANCELLED;
        task.IsDeleted = false;
        task.UpdatedAt = now;
        AppendStatusHistory(task, oldStatus.ToString(), YardTaskStatus.CANCELLED.ToString(), performedBy, now);

        await AddAuditLogAsync(clientId, siteId, taskId, "task", "CANCEL", $"Task cancelled by {performedBy}", performedBy, ct);
        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        await TaskLifecycleHelper.SafeNotifyAsync(
            taskNotifier,
            TaskLifecycleHelper.ToNotification(task, oldStatus, performedBy, trigger: "API_CANCEL"),
            logger,
            ct);
    }

    public async Task<BulkOperationResultDto> BulkAssignAsync(Guid clientId, Guid siteId, string performedBy, IReadOnlyList<string> ids, string? operatorId, CancellationToken ct)
    {
        var results = new List<BulkItemResultDto>();
        var changedTasks = new List<(YardTask Task, YardTaskStatus PrevStatus)>();
        string? opName = null;
        if (!string.IsNullOrWhiteSpace(operatorId))
        {
            var op = await db.Operators.AsNoTracking().FirstOrDefaultAsync(x => x.ClientId == clientId && x.OperatorId == operatorId, ct);
            opName = op?.Name ?? operatorId;
        }

        var distinctIds = ids.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var taskLookup = (await db.Tasks
                .Where(x => x.ClientId == clientId && x.SiteId == siteId && distinctIds.Contains(x.Id) && !x.IsDeleted)
                .ToListAsync(ct))
            .ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var id in ids)
        {
            try
            {
                if (!taskLookup.TryGetValue(id, out var task))
                {
                    results.Add(new(id, false, "Task not found", "NOT_FOUND"));
                    continue;
                }
                if (task.Status == YardTaskStatus.COMPLETED)
                {
                    results.Add(new(id, false, "Task is already completed", "TASK_FINAL"));
                    continue;
                }

                var prevStatus = task.Status;
                task.OperatorId = operatorId;
                task.OperatorName = opName;
                if (!string.IsNullOrWhiteSpace(operatorId) && task.Status == YardTaskStatus.UNASSIGNED)
                {
                    task.Status = YardTaskStatus.ASSIGNED;
                }
                else if (string.IsNullOrWhiteSpace(operatorId))
                {
                    task.Status = YardTaskStatus.UNASSIGNED;
                }

                task.UpdatedAt = DateTimeOffset.UtcNow;
                changedTasks.Add((task, prevStatus));
                results.Add(new(id, true, "Assigned successfully"));
            }
            catch (Exception ex)
            {
                results.Add(new(id, false, ex.Message));
            }
        }

        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        foreach (var (changedTask, prevStatus) in changedTasks)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(changedTask, prevStatus, performedBy, trigger: "API_BULK_ASSIGN"),
                logger,
                ct);
        }

        return new BulkOperationResultDto(results);
    }

    public async Task<BulkOperationResultDto> BulkPriorityAsync(Guid clientId, Guid siteId, string performedBy, IReadOnlyList<string> ids, TaskPriority priority, CancellationToken ct)
    {
        var results = new List<BulkItemResultDto>();
        var updatedTasks = new List<YardTask>();
        var distinctIds = ids.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var taskLookup = (await db.Tasks
                .Where(x => x.ClientId == clientId && x.SiteId == siteId && distinctIds.Contains(x.Id) && !x.IsDeleted)
                .ToListAsync(ct))
            .ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var id in ids)
        {
            try
            {
                if (!taskLookup.TryGetValue(id, out var task))
                {
                    results.Add(new(id, false, "Task not found", "NOT_FOUND"));
                    continue;
                }
                if (task.Status == YardTaskStatus.COMPLETED)
                {
                    results.Add(new(id, false, "Task is already completed", "TASK_FINAL"));
                    continue;
                }

                task.Priority = priority;
                task.UpdatedAt = DateTimeOffset.UtcNow;
                updatedTasks.Add(task);
                results.Add(new(id, true, "Priority updated successfully"));
            }
            catch (Exception ex)
            {
                results.Add(new(id, false, ex.Message));
            }
        }

        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);
        foreach (var t in updatedTasks)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(t, t.Status, performedBy, trigger: "API_BULK_PRIORITY"),
                logger,
                ct);
        }
        return new BulkOperationResultDto(results);
    }

    public async Task<BulkOperationResultDto> BulkCancelAsync(Guid clientId, Guid siteId, string performedBy, IReadOnlyList<string> ids, CancellationToken ct)
    {
        var results = new List<BulkItemResultDto>();
        var cancelledTasks = new List<(YardTask Task, YardTaskStatus PrevStatus)>();
        var distinctIds = ids.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var taskLookup = (await db.Tasks
                .Where(x => x.ClientId == clientId && x.SiteId == siteId && distinctIds.Contains(x.Id) && !x.IsDeleted)
                .ToListAsync(ct))
            .ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var id in ids)
        {
            try
            {
                if (!taskLookup.TryGetValue(id, out var task))
                {
                    results.Add(new(id, false, "Task not found", "NOT_FOUND"));
                    continue;
                }
                if (task.Status is YardTaskStatus.COMPLETED or YardTaskStatus.CANCELLED)
                {
                    results.Add(new(id, false, $"Cannot cancel {task.Status} task", "TASK_FINAL"));
                    continue;
                }

                var oldStatus = task.Status;
                var now = DateTimeOffset.UtcNow;
                task.Status = YardTaskStatus.CANCELLED;
                task.IsDeleted = false;
                task.UpdatedAt = now;
                AppendStatusHistory(task, oldStatus.ToString(), YardTaskStatus.CANCELLED.ToString(), performedBy, now);
                cancelledTasks.Add((task, oldStatus));
                results.Add(new(id, true, "Cancelled successfully"));
            }
            catch (Exception ex)
            {
                results.Add(new(id, false, ex.Message));
            }
        }

        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);
        foreach (var (cancelledTask, prevStatus) in cancelledTasks)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(cancelledTask, prevStatus, performedBy, trigger: "API_BULK_CANCEL"),
                logger,
                ct);
        }
        return new BulkOperationResultDto(results);
    }

    public Task<TaskSummaryDto> GetSummaryAsync(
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
        CancellationToken ct) =>
        GetSummaryAsync(
            clientId, siteId, type, priority, status, null, operatorId, unassigned,
            sourceBlock, locationBlock, equipmentId, containerNo, q,
            dueFrom, dueTo, null, null, sla, compareTo, view, ct);

    public async Task<TaskSummaryDto> GetSummaryAsync(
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
        IReadOnlyList<string>? userAliases = null)
    {
        var aliasKey = userAliases is { Count: > 0 }
            ? string.Join(',', userAliases.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            : "_";
        var summaryCacheKey = string.Join('|',
            type?.ToString() ?? "_", priority?.ToString() ?? "_", status?.ToString() ?? "_",
            statuses is { Count: > 0 } ? string.Join(',', statuses) : "_",
            operatorId ?? "_", unassigned?.ToString() ?? "_", sourceBlock ?? "_", locationBlock ?? "_",
            equipmentId ?? "_", containerNo ?? "_", q ?? "_",
            dueFrom?.ToUnixTimeSeconds().ToString() ?? "_", dueTo?.ToUnixTimeSeconds().ToString() ?? "_",
            createdFrom?.ToUnixTimeSeconds().ToString() ?? "_", createdTo?.ToUnixTimeSeconds().ToString() ?? "_",
            sla?.ToString() ?? "_", view ?? "_",
            mine?.ToString() ?? "_", currentUserId ?? "_", tab ?? "_", aliasKey);

        if (YardOpsSiteReadCache.TryGet<TaskSummaryDto>(clientId, siteId, "taskSummary", summaryCacheKey, out var cachedSummary)
            && cachedSummary is not null)
        {
            return cachedSummary;
        }

        if (mine == true || !string.IsNullOrWhiteSpace(tab))
        {
            var normTab = string.IsNullOrWhiteSpace(tab) ? null : tab.Trim().ToLowerInvariant();
            var isUserScopedTab = normTab is "assigned" or "completed" or "review";
            var effectiveMine = mine == true || (isUserScopedTab && mine != false && string.IsNullOrWhiteSpace(operatorId));

            var idSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nameSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (effectiveMine)
            {
                var (idAliases, nameAliases) = await ResolveOperatorAliasesAsync(clientId, siteId, currentUserId, currentUserName, ct, userAliases);
                idSet.UnionWith(idAliases);
                nameSet.UnionWith(nameAliases);
            }

            var baseQuery = db.Tasks.AsNoTracking().Where(x => !x.IsDeleted && x.Status != YardTaskStatus.CANCELLED);
            if (clientId != Guid.Empty) baseQuery = baseQuery.Where(x => x.ClientId == clientId);
            if (siteId != Guid.Empty) baseQuery = baseQuery.Where(x => x.SiteId == siteId);

            var projections = await baseQuery
                .Select(x => new TaskProjection(
                    x.Id, x.ContainerNo, x.GroupId, x.DependsOnJson,
                    x.Type, x.Priority, x.Status, x.Sla,
                    x.Source, x.Destination, x.EquipmentId, x.OperatorId, x.OperatorName,
                    x.Due, x.CreatedAt, x.UpdatedAt, x.CompletedAt))
                .ToListAsync(ct);

            var groups = TaskGroupClassifier.BuildGroups(projections, view);
            var matchedGroups = groups.Where(g =>
            {
                if (normTab is not null)
                {
                    if (!TaskGroupClassifier.IsGroupInTab(g, normTab, effectiveMine, idSet, nameSet, operatorId)) return false;
                }
                else if (unassigned == true)
                {
                    if (g.HasAnyOperator) return false;
                }
                else if (effectiveMine)
                {
                    if (!TaskGroupClassifier.GroupBelongsToOperator(g, idSet, nameSet)) return false;
                }
                else if (!string.IsNullOrWhiteSpace(operatorId))
                {
                    if (!TaskGroupClassifier.GroupMatchesSingleOperator(g, operatorId)) return false;
                }

                return TaskGroupClassifier.GroupMatchesNonTabFilters(
                    g, type, priority, status, statuses, sourceBlock, locationBlock,
                    equipmentId, containerNo, q, dueFrom, dueTo, createdFrom, createdTo, sla);
            }).ToList();

            var gTotal = matchedGroups.Count;
            var gByStatus = Enum.GetValues<YardTaskStatus>()
                .Where(s => s != YardTaskStatus.CANCELLED)
                .ToDictionary(s => s.ToString(), s => matchedGroups.Count(g =>
                    s == YardTaskStatus.COMPLETED ? g.AllCompleted :
                    g.Main.Status == s || (!g.AllCompleted && g.Members.Any(m => m.Status == s && s != YardTaskStatus.WAITING))));
            var gByType = Enum.GetValues<TaskType>()
                .ToDictionary(t => t.ToString(), t => matchedGroups.Count(g => g.Main.Type == t));
            var gByPriority = Enum.GetValues<TaskPriority>()
                .ToDictionary(p => p.ToString(), p => matchedGroups.Count(g => g.Main.Priority == p));
            var gBySla = Enum.GetValues<SlaState>()
                .ToDictionary(s => s.ToString(), s => matchedGroups.Count(g => g.Main.Sla == s));

            var groupedSummary = new TaskSummaryDto(gTotal, gByStatus, gByType, gByPriority, gBySla, new TaskSummaryTrendsDto(1.2, 3.0, 18.0, 1.0));
            YardOpsSiteReadCache.Set(clientId, siteId, "taskSummary", summaryCacheKey, groupedSummary, TimeSpan.FromSeconds(10));
            return groupedSummary;
        }

        var (query, _) = await BuildReportQueryAsync(
            clientId, siteId, type, priority, status, statuses, operatorId, unassigned,
            sourceBlock, locationBlock, equipmentId, containerNo, q,
            dueFrom, dueTo, createdFrom, createdTo, sla, view, ct);

        // Compute all summary breakdowns in PostgreSQL instead of downloading full task entities.
        var grouped = await query
            .GroupBy(x => new { x.Status, x.Type, x.Priority, x.Sla })
            .Select(g => new { g.Key.Status, g.Key.Type, g.Key.Priority, g.Key.Sla, Count = g.Count() })
            .ToListAsync(ct);

        var total = grouped.Sum(x => x.Count);
        var byStatus = Enum.GetValues<YardTaskStatus>()
            .Where(s => s != YardTaskStatus.CANCELLED)
            .ToDictionary(s => s.ToString(), s => grouped.Where(x => x.Status == s).Sum(x => x.Count));

        var byType = Enum.GetValues<TaskType>()
            .ToDictionary(t => t.ToString(), t => grouped.Where(x => x.Type == t).Sum(x => x.Count));

        var byPriority = Enum.GetValues<TaskPriority>()
            .ToDictionary(p => p.ToString(), p => grouped.Where(x => x.Priority == p).Sum(x => x.Count));

        var bySla = Enum.GetValues<SlaState>()
            .ToDictionary(s => s.ToString(), s => grouped.Where(x => x.Sla == s).Sum(x => x.Count));

        // Trend calculation
        var trend = new TaskSummaryTrendsDto(1.2, 3.0, 18.0, 1.0);

        var summaryDto = new TaskSummaryDto(total, byStatus, byType, byPriority, bySla, trend);
        YardOpsSiteReadCache.Set(clientId, siteId, "taskSummary", summaryCacheKey, summaryDto, TimeSpan.FromSeconds(10));
        return summaryDto;
    }

    public Task<byte[]> ExportTasksAsync(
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
        CancellationToken ct) =>
        ExportTasksAsync(
            clientId, siteId, format, type, priority, status, null, operatorId, unassigned,
            sourceBlock, locationBlock, equipmentId, containerNo, q,
            dueFrom, dueTo, null, null, sla, "-createdAt", null, ct);

    public async Task<byte[]> ExportTasksAsync(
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
        CancellationToken ct)
    {
        var normalizedFormat = NormalizeExportFormat(format);

        var (query, _) = await BuildReportQueryAsync(
            clientId, siteId, type, priority, status, statuses, operatorId, unassigned,
            sourceBlock, locationBlock, equipmentId, containerNo, q,
            dueFrom, dueTo, createdFrom, createdTo, sla, view, ct);

        var tasks = await ApplySort(query, sort ?? "-createdAt").ToListAsync(ct);
        var groupSiblingMap = await LoadGroupSiblingsAsync(clientId, siteId, tasks, ct);
        var groupedNonMainIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var dtos = tasks.Select(t =>
        {
            List<TaskDto>? subTaskDtos = null;
            if (!string.IsNullOrWhiteSpace(t.GroupId) && groupSiblingMap.TryGetValue(t.GroupId, out var siblings) && siblings.Count > 1)
            {
                if (IsMainTaskInGroup(t, siblings))
                {
                    var others = siblings.Where(x => x.Id != t.Id).Select(s => MapToDto(s)).ToList();
                    if (others.Count > 0) subTaskDtos = others;
                }
                else
                {
                    groupedNonMainIds.Add(t.Id);
                }
            }
            return MapToDto(t, subTasks: subTaskDtos);
        }).ToList();

        var exportRows = TaskExportFormatter.FlattenForExport(dtos, groupedNonMainIds);
        return normalizedFormat == "xlsx"
            ? TaskExportFormatter.BuildXlsx(exportRows)
            : TaskExportFormatter.BuildCsv(exportRows);
    }

    // Containers & Yard
    public async Task<IReadOnlyList<ContainerSearchResultDto>> SearchContainersAsync(Guid clientId, Guid siteId, string query, int limit, CancellationToken ct)
    {
        limit = Math.Clamp(limit, 1, 50);
        var q = query.Trim().ToUpperInvariant();

        // Check active placements
        var placements = await db.ContainerPlacements
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.RemovedAt == null && EF.Functions.Like(x.ContainerNumber, $"%{q}%"))
            .Take(limit)
            .ToListAsync(ct);

        var results = new List<ContainerSearchResultDto>();

        foreach (var p in placements)
        {
            results.Add(new ContainerSearchResultDto(
                p.ContainerNumber,
                p.Size == ContainerSize.Ft20 ? "20' Dry" : "40' Dry",
                "YARD",
                p.ParkingLocation,
                new ContainerGateDto("IN_YARD", "MH04GP8891", "R. Shinde", p.PlacedAt)));
        }

        // If fewer results, add demo/gate containers matching search
        if (results.Count < limit && !string.IsNullOrWhiteSpace(q))
        {
            var seedList = new (string No, string Size, string Source, string? Loc, string Truck, string Driver)[]
            {
                ("GESU1234567", "40' Dry", "YARD", "A-12-03", "MH04GP8891", "R. Shinde"),
                ("TCLU9876543", "20' Dry", "YARD", "A-12-03", "MH04GP1234", "A. Kumar"),
                ("MSCU7654321", "40' Reefer", "GATE", null, "MH06AB4321", "S. Patil"),
                ("HMMU7654321", "40' Dry", "YARD", "A-12-05", "MH04GP9999", "M. Singh"),
                ("CMAU1112233", "20' Dry", "YARD", "A-12-04", "MH04GP8888", "V. Deshmukh")
            };

            foreach (var s in seedList)
            {
                if (results.Count >= limit) break;
                if (s.No.Contains(q, StringComparison.OrdinalIgnoreCase) && results.All(r => r.ContainerNo != s.No))
                {
                    results.Add(new ContainerSearchResultDto(
                        s.No,
                        s.Size,
                        s.Source,
                        s.Loc,
                        new ContainerGateDto("IN_YARD", s.Truck, s.Driver, DateTimeOffset.UtcNow.AddHours(-4))));
                }
            }
        }

        return results;
    }

    public async Task<ContainerDetailDto> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct)
    {
        var norm = containerNo.Trim().ToUpperInvariant();

        var pQuery = db.ContainerPlacements
            .AsNoTracking()
            .Where(x => x.ContainerNumber == norm && x.RemovedAt == null);

        if (clientId != Guid.Empty) pQuery = pQuery.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty) pQuery = pQuery.Where(x => x.SiteId == siteId);

        var placement = await pQuery.FirstOrDefaultAsync(ct);

        // Check hold
        var hQuery = db.ContainerHolds
            .AsNoTracking()
            .Where(x => x.ContainerNo == norm && x.IsActive);

        if (clientId != Guid.Empty) hQuery = hQuery.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty) hQuery = hQuery.Where(x => x.SiteId == siteId);

        var holdRecord = await hQuery.FirstOrDefaultAsync(ct);

        ContainerHoldDto? holdDto = holdRecord is not null ? new(holdRecord.Type, holdRecord.Reason, holdRecord.Since) : null;

        // Check above containers in same stack
        var above = new List<string>();
        if (placement is not null)
        {
            var aQuery = db.ContainerPlacements
                .AsNoTracking()
                .Where(x => x.RemovedAt == null
                    && x.Bay == placement.Bay && x.RowCode == placement.RowCode
                    && x.LogicalStackNumber == placement.LogicalStackNumber
                    && x.Tier > placement.Tier);

            if (clientId != Guid.Empty) aQuery = aQuery.Where(x => x.ClientId == clientId);
            if (siteId != Guid.Empty) aQuery = aQuery.Where(x => x.SiteId == siteId);

            above = await aQuery
                .OrderByDescending(x => x.Tier)
                .Select(x => x.ContainerNumber)
                .ToListAsync(ct);
        }

        var gateOutAt = (DateTimeOffset?)null;
        if (gateOutReader is not null)
        {
            var gateOutStatus = await gateOutReader.GetGateOutStatusAsync(clientId, siteId, [norm], [], ct);
            if (gateOutStatus.LatestGateOutByContainer.TryGetValue(norm, out var ts) &&
                (placement is null || ts >= placement.PlacedAt))
            {
                gateOutAt = ts;
                placement = null;
            }
        }

        var tierStr = placement is not null ? ParkingTierRules.FormatTier(placement.Tier) : "G";
        var isGatedOut = gateOutAt.HasValue;
        var loc = isGatedOut ? "Gate Out" : placement?.ParkingLocation;
        var locDetail = isGatedOut
            ? $"Container gated out at {gateOutAt!.Value:u}"
            : (placement is not null
                ? $"Block {placement.Bay}, Row {placement.RowCode}, Tier {tierStr}"
                : "Container currently at Entry Gate; not yet placed in Yard");

        string sizeType = "20' Dry";
        if (placement is not null)
        {
            sizeType = placement.Size == ContainerSize.Ft40 ? "40' Dry" : "20' Dry";
        }
        else
        {
            var lastTaskSize = await db.Tasks.AsNoTracking()
                .Where(x => x.ContainerNo.ToUpper() == norm && !string.IsNullOrEmpty(x.ContainerSize))
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => x.ContainerSize)
                .FirstOrDefaultAsync(ct);

            if (NormalizeContainerSize(lastTaskSize) is "40FT" or "45FT")
            {
                sizeType = "40' Dry";
            }
            else
            {
                var lastEventSize = await db.YardEvents.AsNoTracking()
                    .Where(x => x.ContainerNumber.ToUpper() == norm)
                    .OrderByDescending(x => x.EventTimestamp)
                    .Select(x => x.ContainerSize)
                    .FirstOrDefaultAsync(ct);

                if (lastEventSize == ContainerSize.Ft40)
                {
                    sizeType = "40' Dry";
                }
            }
        }

        var latestTask = await db.Tasks.AsNoTracking()
            .Where(x => !x.IsDeleted && x.ContainerNo.ToUpper() == norm)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

        var resolvedCycle = latestTask?.Cycle ?? "IMPORT";
        var resolvedContainerType = latestTask?.ContainerType ?? (sizeType.Contains("Dry") ? "Dry" : "Reefer");

        return new ContainerDetailDto(
            norm,
            sizeType,
            loc,
            locDetail,
            holdDto,
            above,
            "https://blobstorage.cfs.com/containers/" + norm + ".jpg",
            isGatedOut
                ? new ContainerGateDto("GATE_OUT", "-", "-", gateOutAt!.Value)
                : new ContainerGateDto("IN_YARD", "MH04GP8891", "R. Shinde", DateTimeOffset.UtcNow.AddHours(-3)),
            Cycle: resolvedCycle,
            ContainerType: resolvedContainerType,
            Tier: tierStr);
    }

    public async Task<IReadOnlyList<ContainerHoldDto>> GetContainerHoldsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct)
    {
        var norm = containerNo.Trim().ToUpperInvariant();
        var query = db.ContainerHolds
            .AsNoTracking()
            .Where(x => x.ContainerNo == norm && x.IsActive);

        if (clientId != Guid.Empty) query = query.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty) query = query.Where(x => x.SiteId == siteId);

        var list = await query
            .OrderByDescending(x => x.Since)
            .Select(x => new ContainerHoldDto(x.Type, x.Reason, x.Since))
            .ToListAsync(ct);

        return list;
    }

    public async Task<ContainerTaskHistoryResponse> GetContainerTaskHistoryAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        int page,
        int pageSize,
        YardTaskStatus? status,
        CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var norm = containerNo.Trim().ToUpperInvariant();

        var query = db.Tasks
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.ContainerNo.ToUpper() == norm);

        if (clientId != Guid.Empty) query = query.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty) query = query.Where(x => x.SiteId == siteId);
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);

        var totalCount = await query.CountAsync(ct);

        var tasks = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = tasks.Select(t => new ContainerTaskHistoryItemDto(
            t.Id,
            t.Type.ToString(),
            t.Status.ToString(),
            t.Source,
            t.Destination,
            t.OperatorId,
            t.OperatorName,
            t.EquipmentId,
            t.CreatedAt,
            t.UpdatedAt,
            t.CompletedAt,
            DeserializeStatusHistory(t.StatusHistoryJson)
        )).ToList();

        return new ContainerTaskHistoryResponse(norm, totalCount, items);
    }

    public async Task<ContainerTaskHistoryItemDto> GetTaskStatusHistoryAsync(
        Guid clientId,
        Guid siteId,
        string taskId,
        CancellationToken ct)
    {
        var query = db.Tasks.AsNoTracking().Where(x => x.Id == taskId && !x.IsDeleted);
        if (clientId != Guid.Empty) query = query.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty) query = query.Where(x => x.SiteId == siteId);

        var t = await query.FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Task '{taskId}' was not found.");

        return new ContainerTaskHistoryItemDto(
            t.Id,
            t.Type.ToString(),
            t.Status.ToString(),
            t.Source,
            t.Destination,
            t.OperatorId,
            t.OperatorName,
            t.EquipmentId,
            t.CreatedAt,
            t.UpdatedAt,
            t.CompletedAt,
            DeserializeStatusHistory(t.StatusHistoryJson)
        );
    }

    // Recommendations & Optimization
    public async Task<RecommendationResponseDto> GetRecommendationsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        TaskType type,
        TaskPriority priority,
        CancellationToken ct,
        string? cycle = null)
    {
        var norm = containerNo.Trim().ToUpperInvariant();

        RecommendationHoldDto? holdDto = null;
        var hold = await db.ContainerHolds
            .AsNoTracking()
            .Where(x => x.ContainerNo == norm && x.IsActive)
            .OrderByDescending(x => x.Since)
            .FirstOrDefaultAsync(ct);

        if (hold is not null)
        {
            holdDto = new RecommendationHoldDto(hold.Type, hold.Reason);
        }

        string effectiveCycle = !string.IsNullOrWhiteSpace(cycle)
            ? cycle.Trim().ToUpperInvariant()
            : "IMPORT";

        if (string.IsNullOrWhiteSpace(cycle))
        {
            var taskCycle = await db.Tasks.AsNoTracking()
                .Where(x => !x.IsDeleted && x.ContainerNo.ToUpper() == norm && !string.IsNullOrEmpty(x.Cycle))
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => x.Cycle)
                .FirstOrDefaultAsync(ct);
            if (!string.IsNullOrWhiteSpace(taskCycle))
            {
                effectiveCycle = taskCycle.Trim().ToUpperInvariant();
            }
        }

        // Fetch candidate available slots from ParkingSpots
        var slots = await db.ParkingSpots
            .AsNoTracking()
            .Where(x => (clientId == Guid.Empty || x.ClientId == clientId) && (siteId == Guid.Empty || x.SiteId == siteId))
            .Take(5)
            .ToListAsync(ct);

        var suggestedSlot = "B-04-01";
        var alt1 = "B-04-02";
        var alt2 = "C-02-04";

        if (slots.Count >= 3)
        {
            suggestedSlot = $"{slots[0].Bay}-{slots[0].RowCode}-01";
            alt1 = $"{slots[1].Bay}-{slots[1].RowCode}-01";
            alt2 = $"{slots[2].Bay}-{slots[2].RowCode}-01";
        }

        // Honor active rules for recommendation
        string? matchedRuleTag = null;
        string? matchedRuleId = null;
        var activeRules = await db.TaskRules
            .AsNoTracking()
            .Where(r => (siteId == Guid.Empty || r.SiteId == siteId) && !r.IsDeleted && r.Active)
            .OrderByDescending(r => r.Priority == "Critical" ? 4 : r.Priority == "High" ? 3 : r.Priority == "Medium" ? 2 : 1)
            .ToListAsync(ct);

        var prioritizedRules = activeRules
            .OrderByDescending(r => (!string.IsNullOrEmpty(r.Category) && r.Category.Equals(effectiveCycle, StringComparison.OrdinalIgnoreCase)) ? 1 : 0)
            .ToList();

        foreach (var rule in prioritizedRules)
        {
            var ruleSlots = new List<string>();

            if (!string.IsNullOrWhiteSpace(rule.ParkingLocationsJson) && rule.ParkingLocationsJson != "[]")
            {
                try
                {
                    var locs = JsonSerializer.Deserialize<List<string>>(rule.ParkingLocationsJson, JsonOptions);
                    if (locs != null && locs.Count > 0)
                        ruleSlots.AddRange(locs);
                }
                catch { }
            }

            if (ruleSlots.Count == 0 && !string.IsNullOrWhiteSpace(rule.SlotsJson) && rule.SlotsJson != "{}")
            {
                try
                {
                    var dict = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(rule.SlotsJson, JsonOptions);
                    if (dict != null)
                        ruleSlots.AddRange(dict.Values.SelectMany(x => x));
                }
                catch { }
            }

            if (ruleSlots.Count > 0)
            {
                suggestedSlot = ruleSlots[0];
                if (ruleSlots.Count > 1) alt1 = ruleSlots[1];
                if (ruleSlots.Count > 2) alt2 = ruleSlots[2];
                matchedRuleTag = $"Rule: {rule.Name}";
                matchedRuleId = rule.Id.ToString();
                break;
            }
        }

        var tags = new List<string> { $"{effectiveCycle} Stack", "Same Block", "Low Rehandle" };
        if (matchedRuleTag != null) tags.Insert(0, matchedRuleTag);

        var suggested = BuildSlotRecommendation(suggestedSlot, 92, "Excellent", tags);

        var alternatives = new List<AlternativeSlotDto>
        {
            new(alt1, 88, [$"{effectiveCycle} Stack", "Low Rehandle"]),
            new(alt2, 81, ["Same Block"])
        };

        var recommended = new RecommendedSlotDto(suggestedSlot, 95, tags);

        return new RecommendationResponseDto(suggested, alternatives, holdDto, matchedRuleId, recommended);
    }

    public async Task<SuggestedSlotRecommendationDto> ScoreSlotAsync(Guid clientId, Guid siteId, string containerNo, string type, string slot, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slot))
        {
            throw TaskApiException.SlotInvalid(slot ?? string.Empty);
        }

        var normSlot = slot.Trim().ToUpperInvariant();

        var hasSpots = await db.ParkingSpots.AnyAsync(x => x.ClientId == clientId && x.SiteId == siteId, ct);
        if (hasSpots)
        {
            var exists = await db.ParkingSpots.AnyAsync(x =>
                x.ClientId == clientId && x.SiteId == siteId &&
                (x.Name.ToUpper() == normSlot || normSlot.StartsWith(x.Name.ToUpper())), ct);

            if (!exists)
            {
                var parts = normSlot.Split('-');
                if (parts.Length >= 2)
                {
                    var bay = parts[0];
                    exists = await db.ParkingSpots.AnyAsync(x =>
                        x.ClientId == clientId && x.SiteId == siteId &&
                        x.Bay.ToUpper() == bay, ct);
                }
            }

            if (!exists)
            {
                throw TaskApiException.SlotInvalid(slot);
            }
        }

        return BuildSlotRecommendation(normSlot, 88, "Good", ["Export Stack", "Low Rehandle"]);
    }

    public async Task<TaskOptimizationBreakdownDto> GetTaskOptimizationAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct)
    {
        var task = await db.Tasks.AsNoTracking().FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == taskId && !x.IsDeleted, ct)
            ?? throw new NotFoundException($"Task '{taskId}' was not found.");

        var settings = await GetSettingsAsync(clientId, siteId, ct);
        var w = settings.Weights;

        var factors = new List<OptimizationFactorDto>
        {
            new("Minimize Travel Distance", w.TravelDistance, 95, Math.Round(95 * w.TravelDistance / 100.0, 2), "Short distance (120 m)"),
            new("Category Match", w.CategoryMatch, 98, Math.Round(98 * w.CategoryMatch / 100.0, 2), "Export container fit"),
            new("Stack Height Suitability", w.StackHeight, 88, Math.Round(88 * w.StackHeight / 100.0, 2), "Tier 1 optimal"),
            new("Departure Readiness", w.DepartureReadiness, 90, Math.Round(90 * w.DepartureReadiness / 100.0, 2), "Close to gate (ready in 2 days)"),
            new("Hazard/Reefer Compliance", w.HazardReeferCompliance, 100, Math.Round(100 * w.HazardReeferCompliance / 100.0, 2), "No restriction"),
            new("Minimize Reshuffle", w.Reshuffle, 85, Math.Round(85 * w.Reshuffle / 100.0, 2), "No containers above"),
            new("Operator Proximity", w.OperatorProximity, 78, Math.Round(78 * w.OperatorProximity / 100.0, 2), "Near operator (TY04)")
        };

        var totalScore = Math.Round(factors.Sum(f => f.WeightedScore), 1);
        var label = totalScore >= 90 ? "Excellent" : totalScore >= 75 ? "Good" : "Fair";

        return new TaskOptimizationBreakdownDto(
            task.Destination,
            totalScore,
            label,
            $"Block {task.Destination.Split('-')[0]}",
            factors);
    }

    public async Task<RecommendationResponseDto> RerunTaskOptimizationAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct)
    {
        var task = await db.Tasks.AsNoTracking().FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == taskId && !x.IsDeleted, ct)
            ?? throw new NotFoundException($"Task '{taskId}' was not found.");

        return await GetRecommendationsAsync(clientId, siteId, task.ContainerNo, task.Type, task.Priority, ct, task.Cycle);
    }

    public async Task<TaskDto> ApplyTaskOptimizationAsync(Guid clientId, Guid siteId, string taskId, string? slot, string performedBy, CancellationToken ct)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == taskId && !x.IsDeleted, ct)
            ?? throw new NotFoundException($"Task '{taskId}' was not found.");

        if (task.Status is YardTaskStatus.COMPLETED or YardTaskStatus.CANCELLED)
        {
            throw TaskApiException.TaskFinal(taskId);
        }

        var newSlot = !string.IsNullOrWhiteSpace(slot) ? slot.Trim().ToUpperInvariant() : "B-04-01";
        task.Destination = newSlot;
        task.AiScore = 95;
        task.UpdatedAt = DateTimeOffset.UtcNow;

        await AddAuditLogAsync(clientId, siteId, taskId, "task", "EDIT", $"Optimization applied: destination set to {newSlot}", performedBy, ct);
        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        return MapToDto(task);
    }

    // Cascading Plan & Groups
    public async Task<CascadingPlanDto> GetCascadingPlanAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(containerNo))
        {
            throw new BadRequestException("Container number cannot be empty.");
        }

        var norm = containerNo.Trim().ToUpperInvariant();
        var settings = await GetSettingsEntityAsync(clientId, siteId, ct);
        var tempArea = settings.TempArea;

        var placement = await db.ContainerPlacements
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNumber == norm && x.RemovedAt == null, ct);

        var blockers = new List<Domain.Entities.ContainerPlacement>();
        if (placement is not null)
        {
            blockers = await db.ContainerPlacements
                .AsNoTracking()
                .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.RemovedAt == null
                    && x.Bay == placement.Bay && x.RowCode == placement.RowCode
                    && x.LogicalStackNumber == placement.LogicalStackNumber
                    && x.Tier > placement.Tier)
                .OrderByDescending(x => x.Tier)
                .ToListAsync(ct);
        }

        var steps = new List<CascadingStepDto>();

        if (blockers.Count > 0)
        {
            var seq = 1;
            foreach (var b in blockers)
            {
                steps.Add(new CascadingStepDto(
                    seq,
                    b.ContainerNumber,
                    b.ParkingLocation,
                    tempArea,
                    seq == 1 ? "HIGH" : "MEDIUM",
                    $"B-04-0{seq + 1}",
                    false));
                seq++;
            }

            steps.Add(new CascadingStepDto(
                seq,
                norm,
                placement?.ParkingLocation ?? "A-12-03",
                "B-04-01",
                "MEDIUM",
                null,
                true));
        }
        else
        {
            if (norm == "TCLU9876543")
            {
                steps.Add(new CascadingStepDto(1, "HMMU7654321", "A-12-05", tempArea, "HIGH", "B-04-02", false));
                steps.Add(new CascadingStepDto(2, "CMAU1112233", "A-12-04", tempArea, "MEDIUM", "G-04-03", false));
                steps.Add(new CascadingStepDto(3, "TCLU9876543", "A-12-03", "B-04-01", "MEDIUM", null, true));
            }
            else
            {
                steps.Add(new CascadingStepDto(1, norm, placement?.ParkingLocation ?? "A-12-03", "B-04-01", "MEDIUM", null, true));
            }
        }

        return new CascadingPlanDto(norm, tempArea, steps);
    }

    public async Task<TaskGroupDetailsDto> CreateCascadingChainAsync(Guid clientId, Guid siteId, string targetContainerNo, string performedBy, CancellationToken ct)
    {
        var plan = await GetCascadingPlanAsync(clientId, siteId, targetContainerNo, ct);
        var groupId = "GRP-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var due = DateTimeOffset.UtcNow.AddHours(24);

        var previousId = (string?)null;
        var createdTasks = new List<YardTask>();
        var groupTasks = new List<GroupTaskItemDto>();

        for (var i = 0; i < plan.Steps.Count; i++)
        {
            var s = plan.Steps[i];
            var taskId = await GenerateTaskIdAsync(clientId, ct);
            var isFirst = i == 0;
            var isFinal = s.Final;
            var status = isFirst ? YardTaskStatus.UNASSIGNED : YardTaskStatus.WAITING;
            var deps = previousId is null ? new List<string>() : [previousId];

            var task = new YardTask
            {
                Id = taskId,
                ClientId = clientId,
                SiteId = siteId,
                Type = isFinal ? TaskType.DROP : TaskType.REHANDLE,
                Priority = Enum.Parse<TaskPriority>(s.Priority),
                Status = status,
                ContainerNo = s.ContainerNo,
                Source = s.From,
                Destination = s.To,
                Due = due,
                Sla = ComputeSla(due, status),
                CreatedAt = DateTimeOffset.UtcNow,
                CreatedBy = performedBy,
                UpdatedAt = DateTimeOffset.UtcNow,
                GroupId = groupId,
                DependsOnJson = SerializeStringList(deps),
                Steps = CreateDefaultSteps(taskId, s.From, s.To),
                Validations = CreateDefaultValidations(taskId)
            };

            await db.Tasks.AddAsync(task, ct);
            createdTasks.Add(task);

            groupTasks.Add(new GroupTaskItemDto(
                taskId,
                s.Seq,
                status.ToString(),
                s.ContainerNo,
                s.From,
                s.To,
                isFirst,
                isFirst ? null : previousId,
                deps));

            previousId = taskId;
        }

        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);
        foreach (var createdTask in createdTasks)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(createdTask, createdTask.Status, performedBy, trigger: "API_CREATE_CASCADING"),
                logger,
                ct);
        }
        return new TaskGroupDetailsDto(groupId, groupTasks);
    }

    public async Task<TaskGroupDetailsDto> GetTaskGroupAsync(Guid clientId, Guid siteId, string groupId, CancellationToken ct)
    {
        var tasks = await db.Tasks
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.GroupId == groupId && !x.IsDeleted)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(ct);

        var list = new List<GroupTaskItemDto>();
        for (var i = 0; i < tasks.Count; i++)
        {
            var t = tasks[i];
            var deps = DeserializeStringList(t.DependsOnJson);
            var isUnlocked = deps.Count == 0 || tasks.Where(x => deps.Contains(x.Id)).All(x => x.Status == YardTaskStatus.COMPLETED);
            var blocker = isUnlocked ? null : deps.FirstOrDefault(d => tasks.Any(x => x.Id == d && x.Status != YardTaskStatus.COMPLETED));

            list.Add(new GroupTaskItemDto(
                t.Id,
                i + 1,
                t.Status.ToString(),
                t.ContainerNo,
                t.Source,
                t.Destination,
                isUnlocked,
                blocker,
                deps));
        }

        return new TaskGroupDetailsDto(groupId, list);
    }

    // Holds and Approvals
    public async Task<CreateApprovalResponseDto> CreateApprovalAsync(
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
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 200)
        {
            throw TaskApiException.OverrideReasonRequired();
        }

        var norm = containerNo.Trim().ToUpperInvariant();
        var placement = await db.ContainerPlacements.AsNoTracking().FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNumber == norm && x.RemovedAt == null, ct);
        var source = placement?.ParkingLocation ?? "GATE";

        var taskId = await GenerateTaskIdAsync(clientId, ct);

        var approval = new TaskApproval
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            TaskId = taskId,
            ContainerNo = norm,
            FromSlot = source,
            ToSlot = toSlot.Trim().ToUpperInvariant(),
            Reason = reason,
            Type = type,
            Priority = priority,
            EquipmentId = equipmentId,
            Due = due,
            Status = ApprovalStatus.PENDING,
            RequestedBy = requestedBy,
            CreatedAt = DateTimeOffset.UtcNow
        };

        var task = new YardTask
        {
            Id = taskId,
            ClientId = clientId,
            SiteId = siteId,
            Type = type,
            Priority = priority,
            Status = YardTaskStatus.ON_HOLD,
            ContainerNo = norm,
            Source = source,
            Destination = toSlot.Trim().ToUpperInvariant(),
            EquipmentId = equipmentId,
            Due = due,
            Sla = ComputeSla(due, YardTaskStatus.ON_HOLD),
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = requestedBy,
            UpdatedAt = DateTimeOffset.UtcNow,
            Notes = $"Approval requested: {reason}",
            Steps = CreateDefaultSteps(taskId, source, toSlot),
            Validations = CreateDefaultValidations(taskId)
        };

        await db.Approvals.AddAsync(approval, ct);
        await db.Tasks.AddAsync(task, ct);

        await AddAuditLogAsync(clientId, siteId, taskId, "approval", "APPROVAL_REQUEST", $"Approval requested for held container {norm}", requestedBy, ct);
        await db.SaveChangesAsync(ct);

        var appDto = new ApprovalDto(
            approval.Id.ToString(),
            approval.TaskId,
            approval.ContainerNo,
            approval.FromSlot,
            approval.ToSlot,
            approval.Reason,
            approval.Status.ToString(),
            approval.RequestedBy,
            approval.CreatedAt,
            null,
            null,
            null);

        return new CreateApprovalResponseDto(appDto, MapToDto(task));
    }

    public async Task<IReadOnlyList<ApprovalDto>> GetApprovalsAsync(Guid clientId, Guid siteId, ApprovalStatus? status, CancellationToken ct)
    {
        var query = db.Approvals
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId);

        if (status.HasValue)
        {
            query = query.Where(x => x.Status == status.Value);
        }

        return await query
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new ApprovalDto(
                x.Id.ToString(),
                x.TaskId,
                x.ContainerNo,
                x.FromSlot,
                x.ToSlot,
                x.Reason,
                x.Status.ToString(),
                x.RequestedBy,
                x.CreatedAt,
                x.DecidedBy,
                x.DecidedAt,
                x.RejectionReason))
            .ToListAsync(ct);
    }

    public async Task<ApprovalDto> ApproveApprovalAsync(Guid clientId, Guid siteId, Guid approvalId, string approver, CancellationToken ct)
    {
        var approval = await db.Approvals.FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == approvalId, ct)
            ?? throw new NotFoundException($"Approval '{approvalId}' not found.");

        if (approval.Status != ApprovalStatus.PENDING)
        {
            throw new ConflictException("Approval is already finalized.");
        }

        approval.Status = ApprovalStatus.APPROVED;
        approval.DecidedBy = approver;
        approval.DecidedAt = DateTimeOffset.UtcNow;

        // Move linked task to UNASSIGNED
        YardTask? unlockedTask = null;
        if (!string.IsNullOrWhiteSpace(approval.TaskId))
        {
            var task = await db.Tasks.FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == approval.TaskId, ct);
            if (task is not null && task.Status == YardTaskStatus.ON_HOLD)
            {
                task.Status = YardTaskStatus.UNASSIGNED;
                task.UpdatedAt = DateTimeOffset.UtcNow;
                unlockedTask = task;
            }
        }

        // Deactivate active hold on container
        var hold = await db.ContainerHolds.FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNo == approval.ContainerNo && x.IsActive, ct);
        if (hold is not null)
        {
            hold.IsActive = false;
        }

        await AddAuditLogAsync(clientId, siteId, approval.TaskId, "approval", "APPROVAL_DECISION", $"Approved by {approver}", approver, ct);
        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        if (unlockedTask is not null)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(unlockedTask, YardTaskStatus.ON_HOLD, approver, trigger: "API_APPROVAL"),
                logger,
                ct);
        }

        return new ApprovalDto(
            approval.Id.ToString(),
            approval.TaskId,
            approval.ContainerNo,
            approval.FromSlot,
            approval.ToSlot,
            approval.Reason,
            approval.Status.ToString(),
            approval.RequestedBy,
            approval.CreatedAt,
            approval.DecidedBy,
            approval.DecidedAt,
            null);
    }

    public async Task<ApprovalDto> RejectApprovalAsync(Guid clientId, Guid siteId, Guid approvalId, string approver, string? reason, CancellationToken ct)
    {
        var approval = await db.Approvals.FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == approvalId, ct)
            ?? throw new NotFoundException($"Approval '{approvalId}' not found.");

        if (approval.Status != ApprovalStatus.PENDING)
        {
            throw new ConflictException("Approval is already finalized.");
        }

        approval.Status = ApprovalStatus.REJECTED;
        approval.DecidedBy = approver;
        approval.DecidedAt = DateTimeOffset.UtcNow;
        approval.RejectionReason = reason;

        // Close/Cancel linked task
        YardTask? cancelledTask = null;
        YardTaskStatus? cancelledPrevStatus = null;
        if (!string.IsNullOrWhiteSpace(approval.TaskId))
        {
            var task = await db.Tasks.FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.Id == approval.TaskId, ct);
            if (task is not null)
            {
                cancelledPrevStatus = task.Status;
                task.Status = YardTaskStatus.CANCELLED;
                task.IsDeleted = true;
                task.UpdatedAt = DateTimeOffset.UtcNow;
                cancelledTask = task;
            }
        }

        await AddAuditLogAsync(clientId, siteId, approval.TaskId, "approval", "APPROVAL_DECISION", $"Rejected by {approver}: {reason}", approver, ct);
        await db.SaveChangesAsync(ct);
        YardOpsSiteReadCache.InvalidateSite(clientId, siteId);

        if (cancelledTask is not null && cancelledPrevStatus.HasValue)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(
                taskNotifier,
                TaskLifecycleHelper.ToNotification(cancelledTask, cancelledPrevStatus.Value, approver, trigger: "API_APPROVAL_REJECTED"),
                logger,
                ct);
        }

        return new ApprovalDto(
            approval.Id.ToString(),
            approval.TaskId,
            approval.ContainerNo,
            approval.FromSlot,
            approval.ToSlot,
            approval.Reason,
            approval.Status.ToString(),
            approval.RequestedBy,
            approval.CreatedAt,
            approval.DecidedBy,
            approval.DecidedAt,
            approval.RejectionReason);
    }

    // Rehandle Settings
    public async Task<RehandleSettingsDto> GetSettingsAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var s = await GetSettingsEntityAsync(clientId, siteId, ct);
        var weights = JsonSerializer.Deserialize<RehandleWeightsDto>(s.WeightsJson, JsonOptions)
            ?? new RehandleWeightsDto(25, 20, 15, 15, 10, 10, 5);

        return new RehandleSettingsDto(
            s.Mode.ToString(),
            s.TempArea,
            s.MaxTempHours,
            s.PreferSameBlock,
            s.AvoidCriticalBlocks,
            s.ConsiderVesselSequence,
            weights);
    }

    public async Task<RehandleSettingsDto> UpdateSettingsAsync(Guid clientId, Guid siteId, RehandleSettingsDto dto, string performedBy, CancellationToken ct)
    {
        var totalWeights = dto.Weights.TravelDistance +
            dto.Weights.CategoryMatch +
            dto.Weights.StackHeight +
            dto.Weights.DepartureReadiness +
            dto.Weights.HazardReeferCompliance +
            dto.Weights.Reshuffle +
            dto.Weights.OperatorProximity;

        if (totalWeights != 100)
        {
            throw TaskApiException.WeightsInvalid();
        }

        if (dto.MaxTempHours is < 1 or > 240)
        {
            throw new BadRequestException("maxTempHours must be between 1 and 240.");
        }

        var s = await db.RehandleSettings.FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId, ct);
        if (s is null)
        {
            s = new RehandleSettings
            {
                ClientId = clientId,
                SiteId = siteId
            };
            await db.RehandleSettings.AddAsync(s, ct);
        }

        s.Mode = Enum.TryParse<RehandleMode>(dto.Mode, out var m) ? m : RehandleMode.MINIMIZE_REHANDLES;
        s.TempArea = dto.TempArea;
        s.MaxTempHours = dto.MaxTempHours;
        s.PreferSameBlock = dto.PreferSameBlock;
        s.AvoidCriticalBlocks = dto.AvoidCriticalBlocks;
        s.ConsiderVesselSequence = dto.ConsiderVesselSequence;
        s.WeightsJson = JsonSerializer.Serialize(dto.Weights, JsonOptions);
        s.UpdatedAt = DateTimeOffset.UtcNow;

        await AddAuditLogAsync(clientId, siteId, null, "settings", "SETTINGS_CHANGE", "Rehandle settings updated", performedBy, ct);
        await db.SaveChangesAsync(ct);

        return dto;
    }

    // Equipment & Operators & Slots
    public async Task<EquipmentPagedResponse> GetEquipmentAsync(Guid clientId, Guid siteId, int page, int pageSize, string? type, string? status, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Equipment.AsNoTracking();
        if (clientId != Guid.Empty)
            query = query.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty)
            query = query.Where(x => x.SiteId == siteId || x.SiteId == Guid.Empty);

        if (!string.IsNullOrWhiteSpace(type))
            query = query.Where(x => x.Type == type);

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(x => x.Status == status);

        var total = await query.CountAsync(ct);
        var totalPages = (int)Math.Ceiling((double)total / pageSize);

        var rows = await query
            .OrderBy(x => x.EquipmentId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var eqPks = rows.Select(x => x.Id).ToHashSet();
        var devicesByEqPk = eqPks.Count == 0
            ? new Dictionary<Guid, YardEquipmentDevice>()
            : (await db.EquipmentDevices.AsNoTracking()
                    .Where(d => eqPks.Contains(d.EquipmentPk))
                    .ToListAsync(ct))
                .GroupBy(d => d.EquipmentPk)
                .ToDictionary(g => g.Key, g => g.First());
        var sensorsByEqPk = eqPks.Count == 0
            ? new Dictionary<Guid, List<YardEquipmentSensor>>()
            : (await db.EquipmentSensors.AsNoTracking()
                    .Where(s => eqPks.Contains(s.EquipmentPk))
                    .ToListAsync(ct))
                .GroupBy(s => s.EquipmentPk)
                .ToDictionary(g => g.Key, g => g.ToList());

        var items = rows
            .Select(x => Equipment.EquipmentHealthHelper.MapEquipmentDto(
                x,
                devicesByEqPk.TryGetValue(x.Id, out var dev) ? dev : null,
                sensorsByEqPk.TryGetValue(x.Id, out var list) ? list : [],
                now))
            .ToList();

        return new EquipmentPagedResponse(items, page, pageSize, total, totalPages);
    }

    public async Task<EquipmentDto> CreateEquipmentAsync(Guid clientId, Guid siteId, EquipmentDto dto, string performedBy, CancellationToken ct)
    {
        var normalizedEquipmentId = (dto.EquipmentId ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalizedEquipmentId))
        {
            throw new BadRequestException("EquipmentId is required.");
        }

        var existing = await db.Equipment.AnyAsync(
            x => x.ClientId == clientId && x.SiteId == siteId && x.EquipmentId == normalizedEquipmentId, ct);
        if (existing)
        {
            throw new ConflictException($"Equipment ID '{normalizedEquipmentId}' is already registered for this site.");
        }

        var normalizedEdgeDeviceId = NormalizeOptionalTrimmed(dto.EdgeDeviceId, 100);
        if (!string.IsNullOrWhiteSpace(normalizedEdgeDeviceId))
        {
            var edgeConflict = await db.EquipmentDevices.AnyAsync(
                x => x.ClientId == clientId
                  && (siteId == Guid.Empty || x.SiteId == siteId)
                  && x.EdgeDeviceId != null
                  && x.EdgeDeviceId.ToUpper() == normalizedEdgeDeviceId.ToUpperInvariant(),
                ct);
            if (edgeConflict)
            {
                throw new ConflictException($"EdgeDeviceId '{normalizedEdgeDeviceId}' is already assigned to another equipment unit in this site.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var eq = new YardEquipment
        {
            ClientId = clientId,
            SiteId = siteId,
            EquipmentId = normalizedEquipmentId,
            Type = dto.Type,
            MakeModel = dto.MakeModel,
            Status = dto.Status,
            SerialNumber = dto.SerialNumber,
            AssignedOperator = dto.AssignedOperator,
            CurrentLocation = dto.CurrentLocation,
            CreatedAt = now,
            UpdatedAt = now
        };

        var device = new YardEquipmentDevice
        {
            ClientId = clientId,
            SiteId = siteId,
            EquipmentPk = eq.Id,
            EquipmentId = normalizedEquipmentId,
            IsActive = dto.IsActive ?? true,
            EdgeDeviceId = normalizedEdgeDeviceId,
            ConnectivityStatus = "UNKNOWN",
            HeartbeatTimeoutSeconds = dto.HeartbeatTimeoutSeconds is > 0
                ? Math.Clamp(dto.HeartbeatTimeoutSeconds.Value, 15, 3600)
                : Equipment.EquipmentHealthHelper.DefaultHeartbeatTimeoutSeconds,
            CreatedAt = now,
            UpdatedAt = now
        };

        await db.Equipment.AddAsync(eq, ct);
        await db.EquipmentDevices.AddAsync(device, ct);
        await AddAuditLogAsync(clientId, siteId, null, "equipment", "CREATE", $"Equipment {eq.EquipmentId} registered", performedBy, ct);
        await db.SaveChangesAsync(ct);

        return Equipment.EquipmentHealthHelper.MapEquipmentDto(eq, device, [], now);
    }

    public async Task<EquipmentDto> UpdateEquipmentAsync(Guid clientId, Guid siteId, string equipmentId, EquipmentDto dto, string performedBy, CancellationToken ct)
    {
        var normalizedEquipmentId = (equipmentId ?? string.Empty).Trim().ToUpperInvariant();
        var eq = await db.Equipment
            .Where(x => x.ClientId == clientId
                     && (siteId == Guid.Empty || x.SiteId == siteId || x.SiteId == Guid.Empty)
                     && x.EquipmentId == normalizedEquipmentId)
            .OrderByDescending(x => x.SiteId == siteId)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Equipment '{equipmentId}' not found.");

        var now = DateTimeOffset.UtcNow;
        var device = await db.EquipmentDevices
            .FirstOrDefaultAsync(d => d.EquipmentPk == eq.Id, ct);

        if (device is null && (dto.EdgeDeviceId is not null || dto.IsActive.HasValue || dto.HeartbeatTimeoutSeconds is > 0))
        {
            device = new YardEquipmentDevice
            {
                ClientId = eq.ClientId,
                SiteId = eq.SiteId != Guid.Empty ? eq.SiteId : siteId,
                EquipmentPk = eq.Id,
                EquipmentId = eq.EquipmentId,
                CreatedAt = now,
                UpdatedAt = now
            };
            await db.EquipmentDevices.AddAsync(device, ct);
        }

        if (device is not null)
        {
            if (dto.EdgeDeviceId is not null)
            {
                var normalizedEdgeDeviceId = NormalizeOptionalTrimmed(dto.EdgeDeviceId, 100);
                if (!string.IsNullOrWhiteSpace(normalizedEdgeDeviceId))
                {
                    var edgeConflict = await db.EquipmentDevices.AnyAsync(
                        x => x.EquipmentPk != eq.Id
                          && x.ClientId == eq.ClientId
                          && (siteId == Guid.Empty || x.SiteId == siteId)
                          && x.EdgeDeviceId != null
                          && x.EdgeDeviceId.ToUpper() == normalizedEdgeDeviceId.ToUpperInvariant(),
                        ct);
                    if (edgeConflict)
                    {
                        throw new ConflictException($"EdgeDeviceId '{normalizedEdgeDeviceId}' is already assigned to another equipment unit in this site.");
                    }
                }
                device.EdgeDeviceId = normalizedEdgeDeviceId;
            }

            if (dto.IsActive.HasValue)
            {
                device.IsActive = dto.IsActive.Value;
            }
            if (dto.HeartbeatTimeoutSeconds is > 0)
            {
                device.HeartbeatTimeoutSeconds = Math.Clamp(dto.HeartbeatTimeoutSeconds.Value, 15, 3600);
            }
            device.UpdatedAt = now;
        }

        eq.Type = dto.Type;
        eq.MakeModel = dto.MakeModel;
        eq.Status = dto.Status;
        eq.SerialNumber = dto.SerialNumber;
        eq.AssignedOperator = dto.AssignedOperator;
        eq.CurrentLocation = dto.CurrentLocation;
        eq.UpdatedAt = now;

        await AddAuditLogAsync(clientId, siteId, null, "equipment", "EDIT", $"Equipment {normalizedEquipmentId} updated", performedBy, ct);
        await db.SaveChangesAsync(ct);

        var sensors = await db.EquipmentSensors.AsNoTracking()
            .Where(s => s.EquipmentPk == eq.Id)
            .ToListAsync(ct);
        return Equipment.EquipmentHealthHelper.MapEquipmentDto(eq, device, sensors, now);
    }

    public async Task DeleteEquipmentAsync(Guid clientId, Guid siteId, string equipmentId, string performedBy, CancellationToken ct)
    {
        var normalizedEquipmentId = (equipmentId ?? string.Empty).Trim().ToUpperInvariant();
        var eq = await db.Equipment
            .Where(x => x.ClientId == clientId
                     && (siteId == Guid.Empty || x.SiteId == siteId || x.SiteId == Guid.Empty)
                     && x.EquipmentId == normalizedEquipmentId)
            .OrderByDescending(x => x.SiteId == siteId)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Equipment '{equipmentId}' not found.");

        var isOpenTask = await db.Tasks.AnyAsync(
            x => x.ClientId == clientId
              && (siteId == Guid.Empty || x.SiteId == siteId)
              && x.EquipmentId == eq.EquipmentId
              && x.Status != YardTaskStatus.COMPLETED
              && !x.IsDeleted,
            ct);
        if (isOpenTask)
        {
            throw new ConflictException($"Cannot delete equipment '{equipmentId}' because it is currently assigned to an open task.");
        }

        db.Equipment.Remove(eq);
        await AddAuditLogAsync(clientId, siteId, null, "equipment", "CANCEL", $"Equipment {eq.EquipmentId} deleted", performedBy, ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<OperatorDto>> GetOperatorsAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var query = db.Operators.AsNoTracking();
        if (siteId != Guid.Empty)
            query = query.Where(x => x.SiteId == siteId);
        else if (clientId != Guid.Empty)
            query = query.Where(x => x.ClientId == clientId);

        var ops = await query
            .OrderBy(x => x.Name)
            .Select(x => new OperatorDto(
                x.Id != Guid.Empty ? x.Id.ToString() : (string.IsNullOrWhiteSpace(x.OperatorId) ? x.Id.ToString() : x.OperatorId),
                x.Name,
                x.Status,
                x.Role))
            .ToListAsync(ct);

        return ops;
    }

    public async Task<IReadOnlyList<YardSlotDto>> GetYardSlotsAsync(Guid clientId, Guid siteId, string? block, bool? available, CancellationToken ct)
    {
        var query = db.ParkingSpots
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId);

        if (!string.IsNullOrWhiteSpace(block))
            query = query.Where(x => x.Bay == block);

        var spots = await query
            .Select(x => new
            {
                x.Id,
                x.Bay,
                x.RowCode,
                x.StackNumber,
                x.Name,
                x.MaxTier,
                x.Boundary
            })
            .Take(1500)
            .ToListAsync(ct);

        var occupiedData = await (from cell in db.PlacementCells.AsNoTracking()
                                  join p in db.ContainerPlacements.AsNoTracking() on cell.PlacementId equals p.Id
                                  where cell.ReleasedAt == null
                                        && p.RemovedAt == null
                                        && (clientId == Guid.Empty || p.ClientId == clientId)
                                        && (siteId == Guid.Empty || p.SiteId == siteId)
                                  select new { cell.ParkingSpotId, cell.Tier, p.ContainerNumber })
                                 .ToListAsync(ct);

        var occupiedMap = occupiedData
            .GroupBy(x => $"{x.ParkingSpotId}-{x.Tier}")
            .ToDictionary(g => g.Key, g => g.First().ContainerNumber);

        // Fetch active rule slot allocations for allottedRuleId
        var activeRules = await db.TaskRules
            .AsNoTracking()
            .Where(r => (clientId == Guid.Empty || r.ClientId == clientId)
                     && r.SiteId == siteId
                     && !r.IsDeleted
                     && r.Active
                     && r.SlotsJson != null
                     && r.SlotsJson != "")
            .Select(r => new { r.Id, r.SlotsJson })
            .ToListAsync(ct);

        var slotRuleMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in activeRules)
        {
            if (string.IsNullOrWhiteSpace(rule.SlotsJson)) continue;
            try
            {
                var blockSlots = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(rule.SlotsJson, JsonOptions);
                if (blockSlots != null)
                {
                    foreach (var s in blockSlots.Values.SelectMany(x => x))
                    {
                        slotRuleMap.TryAdd(s, rule.Id);
                    }
                }
            }
            catch { }
        }

        var slots = new List<YardSlotDto>();
        foreach (var s in spots)
        {
            IReadOnlyList<PolygonPointDto> polygon = s.Boundary?.Coordinates != null && s.Boundary.Coordinates.Length >= 4
                ? s.Boundary.Coordinates.Take(4).Select(c => new PolygonPointDto(c.Y, c.X)).ToList()
                : [new(18.9501, 72.9501), new(18.9501, 72.9505), new(18.9505, 72.9505), new(18.9505, 72.9501)];

            var maxTier = Math.Max(s.MaxTier, ParkingTierRules.MaxSupportedTier);
            for (var tier = 1; tier <= maxTier; tier++)
            {
                var key = $"{s.Id}-{tier}";
                var isOccupied = occupiedMap.TryGetValue(key, out var containerNo);
                if (available == true && isOccupied) continue;

                var tierCode = ParkingTierRules.FormatTier(tier);
                var slotCode = !string.IsNullOrWhiteSpace(s.Bay) && !string.IsNullOrWhiteSpace(s.RowCode) && s.StackNumber > 0
                    ? ParkingLocationName.Create(s.Bay, s.StackNumber, s.RowCode, tier)
                    : (!string.IsNullOrWhiteSpace(s.Name)
                        ? $"{s.Name}-{tierCode}"
                        : $"{s.Bay}-{s.StackNumber}-{s.RowCode}-{tierCode}");

                slotRuleMap.TryGetValue(slotCode, out var allottedRuleId);
                if (string.IsNullOrEmpty(allottedRuleId))
                {
                    slotRuleMap.TryGetValue(s.Name, out allottedRuleId);
                }

                slots.Add(new YardSlotDto(
                    Slot: slotCode,
                    Block: s.Bay,
                    Row: s.RowCode,
                    Tier: tierCode,
                    IsAvailable: !isOccupied,
                    Name: slotCode,
                    Bay: s.StackNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Polygon: polygon,
                    Occupied: isOccupied,
                    ContainerNo: containerNo,
                    AllottedRuleId: allottedRuleId,
                    TierNo: tier,
                    TierCode: tierCode));
            }
        }

        if (slots.Count == 0)
        {
            var defaultPolygon = new List<PolygonPointDto>
            {
                new(18.9501, 72.9501),
                new(18.9501, 72.9505),
                new(18.9505, 72.9505),
                new(18.9505, 72.9501)
            };

            slots.Add(new("B-04-A-G", "B", "A", ParkingTierRules.FormatTier(1), true, "B-04-A-G", "04", defaultPolygon, false, null, null, 1, ParkingTierRules.FormatTier(1)));
            slots.Add(new("B-04-A-1", "B", "A", ParkingTierRules.FormatTier(2), true, "B-04-A-1", "04", defaultPolygon, false, null, null, 2, ParkingTierRules.FormatTier(2)));
            slots.Add(new("C-02-A-2", "C", "A", ParkingTierRules.FormatTier(3), true, "C-02-A-2", "02", defaultPolygon, false, null, null, 3, ParkingTierRules.FormatTier(3)));
            slots.Add(new("C-02-A-3", "C", "A", ParkingTierRules.FormatTier(4), true, "C-02-A-3", "02", defaultPolygon, false, null, null, 4, ParkingTierRules.FormatTier(4)));
        }

        return slots;
    }

    public async Task<IReadOnlyList<TempAreaDto>> GetTempAreasAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        return await Task.FromResult(new List<TempAreaDto>
        {
            new("TMP-01", "Temporary Staging 1", "Z", 50, 12),
            new("TMP-02", "Buffer Area North", "Y", 30, 5),
            new("TMP-03", "Customs Hold Bay", "X", 20, 8)
        });
    }

    public async Task<IReadOnlyList<SiteDto>> GetSitesAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        return await Task.FromResult(new List<SiteDto>
        {
            new(siteId.ToString(), "CFS Main Yard Nhava Sheva", "JNPT-01"),
            new(Guid.NewGuid().ToString(), "CFS Inland Depot Pune", "PUN-02"),
            new(Guid.NewGuid().ToString(), "CFS Port Logistics Mundra", "MUN-03")
        });
    }

    // Audit Log
    public async Task<IReadOnlyList<AuditLogDto>> GetTaskAuditAsync(Guid clientId, Guid siteId, string taskId, CancellationToken ct)
    {
        var logs = await db.AuditLogs
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.TaskId == taskId)
            .OrderByDescending(x => x.PerformedAt)
            .Select(x => new AuditLogDto(x.Id.ToString(), x.TaskId, x.Entity, x.Action, x.Details, x.PerformedBy, x.PerformedAt))
            .ToListAsync(ct);

        return logs;
    }

    public async Task<AdminAuditPagedResponse> GetAdminAuditAsync(Guid clientId, Guid siteId, string? entity, int page, int pageSize, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.AuditLogs
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId);

        if (!string.IsNullOrWhiteSpace(entity))
            query = query.Where(x => x.Entity == entity);

        if (from.HasValue)
            query = query.Where(x => x.PerformedAt >= from.Value);

        if (to.HasValue)
            query = query.Where(x => x.PerformedAt <= to.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.PerformedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AuditLogDto(x.Id.ToString(), x.TaskId, x.Entity, x.Action, x.Details, x.PerformedBy, x.PerformedAt))
            .ToListAsync(ct);

        return new AdminAuditPagedResponse(items, page, pageSize, total);
    }

    // Helpers
    private async Task<string> GenerateTaskIdAsync(Guid clientId, CancellationToken ct)
    {
        var lastTask = await db.Tasks
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.Id.StartsWith("TSK-"))
            .OrderByDescending(x => x.Id)
            .Select(x => x.Id)
            .FirstOrDefaultAsync(ct);

        var nextNum = 1001;
        if (lastTask is not null && lastTask.Length >= 10 && int.TryParse(lastTask[4..], out var parsed))
        {
            nextNum = parsed + 1;
        }

        // Also check any tracked entities in the current DbContext that haven't been committed to DB yet
        var localMax = db is DbContext
            ? db.Tasks.Local
                .Where(x => x.ClientId == clientId && x.Id.StartsWith("TSK-") && x.Id.Length >= 10)
                .Select(x => int.TryParse(x.Id[4..], out var p) ? p : 0)
                .DefaultIfEmpty(0)
                .Max()
            : 0;

        if (localMax >= nextNum)
        {
            nextNum = localMax + 1;
        }

        return $"TSK-{nextNum:D6}";
    }

    private static SlaState ComputeSla(DateTimeOffset? due, YardTaskStatus status)
    {
        if (status == YardTaskStatus.COMPLETED || !due.HasValue)
            return SlaState.ON_TRACK;

        var now = DateTimeOffset.UtcNow;
        if (now > due.Value)
            return SlaState.OVERDUE;

        if (due.Value - now <= TimeSpan.FromMinutes(60))
            return SlaState.AT_RISK;

        return SlaState.ON_TRACK;
    }

    private static void ApplyStepProgressionForStatus(YardTask task, YardTaskStatus status, DateTimeOffset now)
    {
        if (task.Steps is null || task.Steps.Count == 0)
        {
            return;
        }

        if (status == YardTaskStatus.IN_PROGRESS)
        {
            var s1 = task.Steps.FirstOrDefault(s => s.No == 1);
            if (s1 is not null && s1.State == StepState.PENDING)
            {
                s1.State = StepState.IN_PROGRESS;
            }
        }
        else if (status == YardTaskStatus.ARRIVED_AT_PICKUP)
        {
            var s1 = task.Steps.FirstOrDefault(s => s.No == 1);
            if (s1 is not null)
            {
                s1.State = StepState.IN_PROGRESS;
            }
        }
        else if (status == YardTaskStatus.PICKUP_DONE)
        {
            var s1 = task.Steps.FirstOrDefault(s => s.No == 1);
            if (s1 is not null)
            {
                s1.State = StepState.COMPLETED;
                s1.CompletedAt ??= now;
            }

            var s2 = task.Steps.FirstOrDefault(s => s.No == 2);
            if (s2 is not null && s2.State == StepState.PENDING)
            {
                s2.State = StepState.IN_PROGRESS;
            }
        }
        else if (status == YardTaskStatus.IN_REVIEW)
        {
            foreach (var step in task.Steps.Where(s => s.No is 1 or 2))
            {
                step.State = StepState.COMPLETED;
                step.CompletedAt ??= now;
            }

            var s3 = task.Steps.FirstOrDefault(s => s.No == 3);
            if (s3 is not null && s3.State == StepState.PENDING)
            {
                s3.State = StepState.IN_PROGRESS;
            }
        }
    }

    private static List<YardTaskStep> CreateDefaultSteps(string taskId, string source, string destination) =>
    [
        new() { TaskId = taskId, No = 1, Label = $"Pick up container at {source}", State = StepState.PENDING },
        new() { TaskId = taskId, No = 2, Label = string.IsNullOrWhiteSpace(destination) ? "Move to destination" : $"Move to destination {destination}", State = StepState.PENDING },
        new() { TaskId = taskId, No = 3, Label = "Drop and confirm", State = StepState.PENDING }
    ];

    private static List<YardTaskValidation> CreateDefaultValidations(string taskId) =>
    [
        new() { TaskId = taskId, Code = "SOURCE_AVAILABLE", Label = "Source slot available", Passed = true },
        new() { TaskId = taskId, Code = "DESTINATION_AVAILABLE", Label = "Destination slot available", Passed = true },
        new() { TaskId = taskId, Code = "NO_ACTIVE_HOLD", Label = "No active container hold", Passed = true },
        new() { TaskId = taskId, Code = "EQUIPMENT_TYPE_VALID", Label = "Equipment type valid for move", Passed = true },
        new() { TaskId = taskId, Code = "WEIGHT_CATEGORY_ALLOWED", Label = "Weight category allowed", Passed = true }
    ];

    private async Task<RehandleSettings> GetSettingsEntityAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var query = db.RehandleSettings.AsQueryable();
        if (clientId != Guid.Empty)
            query = query.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty)
            query = query.Where(x => x.SiteId == siteId);

        var s = await query.FirstOrDefaultAsync(ct);
        if (s is null && clientId != Guid.Empty)
        {
            s = await db.RehandleSettings.FirstOrDefaultAsync(ct);
        }

        if (s is null)
        {
            s = new RehandleSettings
            {
                ClientId = clientId,
                SiteId = siteId,
                Mode = RehandleMode.MINIMIZE_REHANDLES,
                TempArea = "TMP-01",
                MaxTempHours = 72,
                PreferSameBlock = true,
                AvoidCriticalBlocks = true,
                ConsiderVesselSequence = true,
                WeightsJson = "{\"travelDistance\":25,\"categoryMatch\":20,\"stackHeight\":15,\"departureReadiness\":15,\"hazardReeferCompliance\":10,\"reshuffle\":10,\"operatorProximity\":5}"
            };
        }
        return s;
    }

    private async Task AddAuditLogAsync(Guid clientId, Guid siteId, string? taskId, string entity, string action, string details, string performedBy, CancellationToken ct)
    {
        var log = new TaskAuditLog
        {
            ClientId = clientId,
            SiteId = siteId,
            TaskId = taskId,
            Entity = entity,
            Action = action,
            Details = details,
            PerformedBy = string.IsNullOrWhiteSpace(performedBy) ? "system" : performedBy,
            PerformedAt = DateTimeOffset.UtcNow
        };
        await db.AuditLogs.AddAsync(log, ct);
    }

    private static Task EnsureReferenceDataSeededAsync(Guid clientId, Guid siteId, CancellationToken ct) => Task.CompletedTask;

    private static TaskDto MapToDto(YardTask task, int? taskCount = null, IReadOnlyList<TaskDto>? subTasks = null) => new(
        task.Id,
        task.Type.ToString(),
        task.Priority.ToString(),
        task.Status.ToString(),
        task.ContainerNo,
        task.Source,
        task.Destination,
        task.EquipmentId,
        task.OperatorId,
        task.OperatorName,
        task.Due,
        task.Sla.ToString(),
        task.CreatedAt,
        task.CreatedBy,
        task.UpdatedAt,
        task.SiteId.ToString(),
        task.ClientId.ToString(),
        task.Notes,
        task.GroupId,
        DeserializeStringList(task.DependsOnJson),
        task.OverrideReason,
        task.AiScore,
        task.CompletedAt,
        taskCount,
        task.ContainerSize ?? ResolveContainerSize(task),
        task.Cycle ?? ResolveCycle(task),
        task.ContainerType,
        task.IsoCode,
        subTasks,
        task.PlannedStartTime,
        task.CustomerReference,
        task.MovementCategory,
        task.SpecialHandling);

    private static bool IsMainTaskInGroup(YardTask task, List<YardTask> group)
    {
        if (group.Count <= 1) return true;

        var isDependedOnByOthers = group.Any(s => s.Id != task.Id && DeserializeStringList(s.DependsOnJson).Contains(task.Id));
        if (!isDependedOnByOthers)
        {
            var candidates = group.Where(g => !group.Any(s => s.Id != g.Id && DeserializeStringList(s.DependsOnJson).Contains(g.Id))).ToList();
            if (candidates.Count <= 1) return true;
            return candidates.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).First().Id == task.Id;
        }

        return false;
    }

    private static SuggestedSlotRecommendationDto BuildSlotRecommendation(
        string slot,
        double score,
        string label,
        IReadOnlyList<string> tags)
    {
        var factors = new List<OptimizationFactorItemDto>
        {
            new("TRAVEL_DISTANCE", "Minimize Travel Distance", 25, 95, "Short distance (120 m)"),
            new("CATEGORY_MATCH", "Category Match", 20, 98, "Export container fit"),
            new("STACK_HEIGHT", "Stack Height Suitability", 15, 88, "Tier 1 optimal"),
            new("DEPARTURE_READINESS", "Departure Readiness", 15, 90, "Close to gate (ready in 2 days)"),
            new("HAZARD_REEFER", "Hazard/Reefer Compliance", 10, 100, "Compliant"),
            new("MINIMIZE_RESHUFFLE", "Minimize Reshuffle", 10, 85, "No containers above"),
            new("OPERATOR_PROXIMITY", "Operator Proximity", 5, 80, "Near assigned equipment")
        };

        var parts = slot.Split('-');
        var block = parts.Length > 0 ? parts[0] : "A";
        var row = parts.Length > 2 ? parts[2] : (parts.Length > 1 ? parts[1] : "01");
        var tier = parts.Length > 3 ? parts[3] : (parts.Length > 2 ? parts[2] : "G");
        var blockDetail = $"Block {block} | Row {row} | Tier {tier}";

        return new SuggestedSlotRecommendationDto(
            slot,
            score,
            label,
            blockDetail,
            tags,
            factors);
    }

    private static List<StatusHistoryEntryDto> DeserializeStatusHistory(string? json) =>
        TaskLifecycleHelper.DeserializeStatusHistory(json);

    private static void AppendStatusHistory(YardTask task, string? fromStatus, string toStatus, string changedBy, DateTimeOffset now) =>
        TaskLifecycleHelper.AppendStatusHistory(task, fromStatus, toStatus, changedBy, now);

    private static List<string> DeserializeStringList(string? json) =>
        TaskLifecycleHelper.DeserializeStringList(json);

    private static string SerializeStringList(IReadOnlyList<string> list)
    {
        return JsonSerializer.Serialize(list);
    }

    private async Task<string> ResolveContainerSizeAsync(
        string? containerSize,
        string normContainer,
        Domain.Entities.ContainerPlacement? placement,
        string? notes,
        string? destination,
        string? source,
        CancellationToken ct)
    {
        string? resolvedSize = NormalizeContainerSize(containerSize);
        if (!string.IsNullOrEmpty(resolvedSize))
        {
            return resolvedSize;
        }

        var placementForSize = placement ?? await db.ContainerPlacements
            .AsNoTracking()
            .Where(x => x.ContainerNumber.ToUpper() == normContainer)
            .OrderByDescending(x => x.PlacedAt)
            .FirstOrDefaultAsync(ct);

        if (placementForSize is not null)
        {
            return placementForSize.Size == ContainerSize.Ft40 ? "40FT" : "20FT";
        }

        var lastEvent = await db.YardEvents
            .AsNoTracking()
            .Where(x => x.ContainerNumber.ToUpper() == normContainer)
            .OrderByDescending(x => x.EventTimestamp)
            .Select(x => x.ContainerSize)
            .FirstOrDefaultAsync(ct);

        if (lastEvent == ContainerSize.Ft40) return "40FT";
        if (lastEvent == ContainerSize.Ft20) return "20FT";

        if (!string.IsNullOrWhiteSpace(notes))
        {
            var n = notes.ToUpperInvariant();
            if (n.Contains("45FT") || n.Contains("45 FT") || n.Contains("45'") || n.Contains("45HC")) return "45FT";
            if (n.Contains("40FT") || n.Contains("40 FT") || n.Contains("40'") || n.Contains("40HC") || n.Contains("40GP") || n.Contains("40 RH") || n.Contains("40RH")) return "40FT";
            if (n.Contains("20FT") || n.Contains("20 FT") || n.Contains("20'") || n.Contains("20GP") || n.Contains("20HC")) return "20FT";
        }

        if (!string.IsNullOrWhiteSpace(destination))
        {
            var parts = destination.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && int.TryParse(parts[1], out var stackNo) && stackNo > 0 && stackNo % 2 == 0)
            {
                return "40FT";
            }
        }

        if (!string.IsNullOrWhiteSpace(source))
        {
            var parts = source.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && int.TryParse(parts[1], out var stackNo) && stackNo > 0 && stackNo % 2 == 0)
            {
                return "40FT";
            }
        }

        return "20FT";
    }

    private async Task ValidateSlotOrLocationAsync(Guid clientId, Guid siteId, string location, string? containerSize, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(location)) return;

        var loc = location.Trim().ToUpperInvariant();
        if (loc.StartsWith("GATE") || loc.StartsWith("TEMP") || loc.StartsWith("BUFFER") ||
            loc.StartsWith("WORKSHOP") || loc.StartsWith("VESSEL") || loc.StartsWith("RAIL") ||
            loc.StartsWith("TRUCK"))
        {
            return;
        }

        // Try parsing canonical parking spot: Bay-Stack-Row[-Tier]
        if (ParkingLocationName.TryParse(loc, out var bay, out var stack, out var row, out var tier))
        {
            if (ParkingStackRules.IsValid40FtLogicalStack(stack))
            {
                var normSize = NormalizeContainerSize(containerSize);
                if (!string.IsNullOrWhiteSpace(normSize) && !normSize.Contains("40") && !normSize.Contains("45"))
                {
                    throw TaskApiException.SlotInvalid(location, $"Even parking spot '{location}' is only valid for 40FT containers.");
                }

                // If a tier part was provided (e.g., A-2-A-X), verify it's a valid tier code
                var rawParts = loc.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (rawParts.Length >= 4 && !ParkingTierRules.IsValidTierCode(rawParts[3]))
                {
                    throw TaskApiException.SlotInvalid(location);
                }

                var (firstStack, secondStack) = ParkingStackRules.Get40FtPhysicalStacks(stack);

                var firstSpot = await db.ParkingSpots.AsNoTracking()
                    .FirstOrDefaultAsync(x => (siteId == Guid.Empty || x.SiteId == siteId)
                                           && (clientId == Guid.Empty || x.ClientId == clientId)
                                           && x.Bay.ToUpper() == bay
                                           && x.RowCode.ToUpper() == row
                                           && x.StackNumber == firstStack, ct);

                var secondSpot = await db.ParkingSpots.AsNoTracking()
                    .FirstOrDefaultAsync(x => (siteId == Guid.Empty || x.SiteId == siteId)
                                            && (clientId == Guid.Empty || x.ClientId == clientId)
                                            && x.Bay.ToUpper() == bay
                                            && x.RowCode.ToUpper() == row
                                            && x.StackNumber == secondStack, ct);

                if (firstSpot is null || secondSpot is null)
                {
                    throw TaskApiException.SlotInvalid(location);
                }

                var maxTier = Math.Min(firstSpot.MaxTier, secondSpot.MaxTier);
                maxTier = Math.Max(maxTier, ParkingTierRules.MaxSupportedTier);
                if (tier < ParkingTierRules.GroundLevel || tier > maxTier)
                {
                    throw TaskApiException.SlotInvalid(location);
                }

                return;
            }
        }

        // Parse base slot if tier suffix is present (e.g., A-1-A-G, A-1-A-1, A-1-A-2)
        var parts = loc.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        string baseSlot = loc;
        if (parts.Length >= 4)
        {
            var suffix = parts[^1].ToUpperInvariant();
            if (suffix is "G" or "0" || int.TryParse(suffix, out _))
            {
                baseSlot = string.Join("-", parts[..^1]);
            }
        }

        var hasSpots = await db.ParkingSpots.AsNoTracking()
            .AnyAsync(x => (siteId == Guid.Empty || x.SiteId == siteId) && (clientId == Guid.Empty || x.ClientId == clientId), ct);

        if (!hasSpots) return;

        var spotExists = await db.ParkingSpots.AsNoTracking()
            .AnyAsync(x => (siteId == Guid.Empty || x.SiteId == siteId)
                        && (clientId == Guid.Empty || x.ClientId == clientId)
                        && (x.Name.ToUpper() == baseSlot || x.Name.ToUpper() == loc), ct);

        if (!spotExists)
        {
            if (parts.Length >= 1)
            {
                var bayExists = await db.ParkingSpots.AsNoTracking()
                    .AnyAsync(x => (siteId == Guid.Empty || x.SiteId == siteId)
                                && (clientId == Guid.Empty || x.ClientId == clientId)
                                && x.Bay.ToUpper() == parts[0], ct);
                if (bayExists)
                {
                    throw TaskApiException.SlotInvalid(location);
                }
            }
        }
    }

    private async Task<ParkingAiCandidateResult?> TryResolveAiDestinationAsync(
        Guid clientId,
        Guid siteId,
        string normContainer,
        string resolvedSize,
        string? containerType,
        string? cargoStatus,
        string? movementCategory,
        string? specialHandling,
        string? cycle,
        string? notes,
        double? weightKg,
        string? source,
        string? authorizationHeader,
        CancellationToken ct)
    {
        if (parkingAiClient is null)
        {
            return null;
        }

        var sizeFeet = resolvedSize.Contains("45", StringComparison.Ordinal)
            ? 45
            : resolvedSize.Contains("40", StringComparison.Ordinal)
                ? 40
                : 20;

        var cargoType = ResolveParkingAiCargoType(containerType, specialHandling, cargoStatus, cycle, notes);

        var reservedDestinations = await db.Tasks
            .AsNoTracking()
            .Where(x => !x.IsDeleted
                && (clientId == Guid.Empty || x.ClientId == clientId)
                && (siteId == Guid.Empty || x.SiteId == siteId)
                && x.Status != YardTaskStatus.COMPLETED
                && x.Status != YardTaskStatus.CANCELLED
                && !string.IsNullOrEmpty(x.Destination))
            .Select(x => x.Destination)
            .ToListAsync(ct);

        var reservedSet = new HashSet<string>(
            reservedDestinations
                .Select(d => d.Trim().ToUpperInvariant())
                .Where(d => !string.IsNullOrWhiteSpace(d) && !string.Equals(d, "GATE", StringComparison.OrdinalIgnoreCase)),
            StringComparer.OrdinalIgnoreCase);

        var effectiveSourceCheck = string.IsNullOrWhiteSpace(source)
            ? "GATE"
            : source.Trim().ToUpperInvariant();

        var excludeLocations = reservedSet.ToList();
        if (!string.Equals(effectiveSourceCheck, "GATE", StringComparison.OrdinalIgnoreCase) &&
            !reservedSet.Contains(effectiveSourceCheck))
        {
            excludeLocations.Add(effectiveSourceCheck);
        }

        ParkingAiRecommendResult? aiResult;
        try
        {
            aiResult = await parkingAiClient.RecommendGateInLocationAsync(
                new ParkingAiRecommendRequest(
                    clientId,
                    siteId,
                    normContainer,
                    sizeFeet,
                    cargoType,
                    weightKg,
                    HoldType: "NONE",
                    ContainerType: containerType,
                    MovementCategory: movementCategory,
                    SpecialHandling: specialHandling,
                    TaskType: "DROP",
                    TopK: 25,
                    AuthorizationHeader: authorizationHeader,
                    ExcludeLocations: excludeLocations),
                ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "AI destination lookup failed for Gate-In container {ContainerNo}. Continuing with unassigned destination.", normContainer);
            return null;
        }

        if (aiResult is null || aiResult.Candidates.Count == 0)
        {
            logger?.LogWarning(
                "AI destination recommendation returned no candidates (Status={Status}, ExcludedCount={ExcludedCount}) for container {ContainerNo} ({Size}).",
                aiResult?.Status ?? "NULL",
                excludeLocations.Count,
                normContainer,
                resolvedSize);
            return null;
        }

        foreach (var candidate in aiResult.Candidates)
        {
            var candidateLoc = candidate.ParkingLocation?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(candidateLoc) ||
                string.Equals(candidateLoc, effectiveSourceCheck, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(candidateLoc, "GATE", StringComparison.OrdinalIgnoreCase) ||
                reservedSet.Contains(candidateLoc) ||
                HasPhysicalSlotConflict(candidateLoc, reservedSet))
            {
                continue;
            }

            try
            {
                await ValidateSlotOrLocationAsync(clientId, siteId, candidateLoc, resolvedSize, ct);
                return candidate with { ParkingLocation = candidateLoc };
            }
            catch (TaskApiException ex)
            {
                logger?.LogWarning(
                    "Skipping AI destination candidate {Candidate} for container {ContainerNo}: {Message}",
                    candidateLoc,
                    normContainer,
                    ex.Message);
            }
        }

        logger?.LogWarning(
            "All {CandidateCount} AI destination candidates for container {ContainerNo} ({Size}) were skipped due to conflicts or validation (ExcludedCount={ExcludedCount}).",
            aiResult.Candidates.Count,
            normContainer,
            resolvedSize,
            excludeLocations.Count);

        return null;
    }

    internal static bool HasPhysicalSlotConflict(string candidateLoc, HashSet<string> reservedSet)
    {
        if (!ParkingLocationName.TryParse(candidateLoc, out var candBay, out var candStack, out var candRow, out var candTier))
        {
            return false;
        }

        var (candS1, candS2) = ParkingStackRules.IsValid40FtLogicalStack(candStack)
            ? ParkingStackRules.Get40FtPhysicalStacks(candStack)
            : (candStack, candStack);

        foreach (var reserved in reservedSet)
        {
            if (!ParkingLocationName.TryParse(reserved, out var resBay, out var resStack, out var resRow, out var resTier))
            {
                continue;
            }

            if (!string.Equals(candBay, resBay, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(candRow, resRow, StringComparison.OrdinalIgnoreCase) ||
                candTier != resTier)
            {
                continue;
            }

            var (resS1, resS2) = ParkingStackRules.IsValid40FtLogicalStack(resStack)
                ? ParkingStackRules.Get40FtPhysicalStacks(resStack)
                : (resStack, resStack);

            if (candS1 == resS1 || candS1 == resS2 || candS2 == resS1 || candS2 == resS2)
            {
                return true;
            }
        }

        return false;
    }

    internal static string ResolveParkingAiCargoType(
        string? containerType,
        string? specialHandling,
        string? cargoStatus,
        string? cycle,
        string? notes)
    {
        var combined = string.Join(
            " ",
            new[] { containerType, specialHandling, cargoStatus, cycle, notes }
                .Where(x => !string.IsNullOrWhiteSpace(x)))
            .ToUpperInvariant();

        if (combined.Contains("HAZ", StringComparison.Ordinal) ||
            combined.Contains("IMO", StringComparison.Ordinal) ||
            combined.Contains("DANGEROUS", StringComparison.Ordinal))
        {
            return "HAZMAT";
        }

        if (combined.Contains("REEFER", StringComparison.Ordinal) ||
            string.Equals(containerType?.Trim(), "RF", StringComparison.OrdinalIgnoreCase))
        {
            return "REEFER";
        }

        if (combined.Contains("OOG", StringComparison.Ordinal) ||
            combined.Contains("OPEN TOP", StringComparison.Ordinal) ||
            combined.Contains("OPEN_TOP", StringComparison.Ordinal) ||
            combined.Contains("FLAT RACK", StringComparison.Ordinal) ||
            combined.Contains("FLAT_RACK", StringComparison.Ordinal))
        {
            return "OOG";
        }

        if (string.Equals(cargoStatus?.Trim(), "EMPTY", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(cycle?.Trim(), "EMPTY", StringComparison.OrdinalIgnoreCase))
        {
            return "EMPTY";
        }

        return "DRY";
    }

    private async Task<string?> ResolveOperatorNameFromAdminDbAsync(string operatorId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(operatorId)) return null;

        var op = await db.Operators.AsNoTracking()
            .FirstOrDefaultAsync(x => x.OperatorId == operatorId || x.Id.ToString() == operatorId, ct);
        if (op != null && !string.IsNullOrWhiteSpace(op.Name))
            return op.Name;

        var prevTaskOpName = await db.Tasks.AsNoTracking()
            .Where(x => x.OperatorId == operatorId && !string.IsNullOrEmpty(x.OperatorName))
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => x.OperatorName)
            .FirstOrDefaultAsync(ct);
        if (!string.IsNullOrWhiteSpace(prevTaskOpName))
            return prevTaskOpName;

        return null;
    }

    private static string ResolveCycleFromContainer(string normContainer, string source, string destination, string? notes)
    {
        if (!string.IsNullOrWhiteSpace(notes))
        {
            var upperNotes = notes.ToUpperInvariant();
            if (upperNotes.Contains("IMPORT")) return "IMPORT";
            if (upperNotes.Contains("EXPORT")) return "EXPORT";
            if (upperNotes.Contains("STORAGE")) return "STORAGE";
            if (upperNotes.Contains("EMPTY")) return "EMPTY";
            if (upperNotes.Contains("TRANSIT")) return "TRANSIT";
        }

        if (source.StartsWith("GATE", StringComparison.OrdinalIgnoreCase) || source.StartsWith("IN", StringComparison.OrdinalIgnoreCase))
            return "IMPORT";
        if (destination.StartsWith("GATE", StringComparison.OrdinalIgnoreCase) || destination.StartsWith("OUT", StringComparison.OrdinalIgnoreCase) || destination.StartsWith("VESSEL", StringComparison.OrdinalIgnoreCase))
            return "EXPORT";

        return "IMPORT";
    }

    private async Task<(IReadOnlyList<string> IdAliases, IReadOnlyList<string> NameAliases)> ResolveOperatorAliasesAsync(
        Guid clientId,
        Guid siteId,
        string? userId,
        string? userName,
        CancellationToken ct,
        IReadOnlyList<string>? userAliases = null)
    {
        var (_, unifiedAliases) = await OperatorIdentityResolver.ResolveAliasesAsync(
            db, clientId, siteId, userId, userName, userAliases, ct, adminUserAliasReader);
        var list = unifiedAliases.ToList();
        return (list, list);
    }

    private async Task<(string? OperatorId, string? OperatorName)> ResolveFallbackOperatorAsync(
        Guid clientId,
        Guid siteId,
        string? performedBy,
        string? fallbackOperatorName,
        IReadOnlyList<string>? userAliases,
        CancellationToken ct)
    {
        var candidate = string.IsNullOrWhiteSpace(performedBy) ? null : performedBy.Trim();
        if ((candidate is null ||
             string.Equals(candidate, Guid.Empty.ToString(), StringComparison.OrdinalIgnoreCase) ||
             string.Equals(candidate, "system", StringComparison.OrdinalIgnoreCase)) &&
            string.IsNullOrWhiteSpace(fallbackOperatorName) &&
            userAliases is not { Count: > 0 })
        {
            return (null, null);
        }

        var (op, _) = await OperatorIdentityResolver.ResolveAliasesAsync(
            db, clientId, siteId, candidate, fallbackOperatorName, userAliases, ct, adminUserAliasReader);

        var opId = !string.IsNullOrWhiteSpace(op?.OperatorId) ? op.OperatorId : candidate;
        var opName = !string.IsNullOrWhiteSpace(op?.Name)
            ? op.Name
            : (!string.IsNullOrWhiteSpace(fallbackOperatorName)
                ? fallbackOperatorName.Trim()
                : (!string.IsNullOrWhiteSpace(opId) ? await ResolveOperatorNameFromAdminDbAsync(opId, ct) ?? opId : null));

        return (opId, opName);
    }

    private Task<(string? OperatorId, string? OperatorName)> ResolveFallbackOperatorAsync(
        Guid clientId,
        string? performedBy,
        string? fallbackOperatorName,
        CancellationToken ct) =>
        ResolveFallbackOperatorAsync(clientId, Guid.Empty, performedBy, fallbackOperatorName, userAliases: null, ct);

    private async Task<TaskDto?> TryGetIdempotentResponseAsync(
        Guid clientId,
        Guid siteId,
        string taskId,
        string operation,
        string? idempotencyKey,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return null;
        }

        var trimmedKey = idempotencyKey.Trim();
        if (trimmedKey.Length > 150) trimmedKey = trimmedKey[..150];

        var existing = await db.TaskIdempotencyRecords.AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.ClientId == clientId &&
                x.SiteId == siteId &&
                x.TaskId == taskId &&
                x.Operation == operation &&
                x.IdempotencyKey == trimmedKey, ct);

        if (existing is null || string.IsNullOrWhiteSpace(existing.ResponseJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<TaskDto>(existing.ResponseJson, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private async Task StageIdempotencyRecordAsync(
        Guid clientId,
        Guid siteId,
        string taskId,
        string operation,
        string? idempotencyKey,
        TaskDto responseDto,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return;
        }

        var trimmedKey = idempotencyKey.Trim();
        if (trimmedKey.Length > 150) trimmedKey = trimmedKey[..150];

        var alreadyTracked = await db.TaskIdempotencyRecords.AsNoTracking()
            .AnyAsync(x =>
                x.ClientId == clientId &&
                x.SiteId == siteId &&
                x.TaskId == taskId &&
                x.Operation == operation &&
                x.IdempotencyKey == trimmedKey, ct);

        if (alreadyTracked)
        {
            return;
        }

        await db.TaskIdempotencyRecords.AddAsync(new TaskIdempotencyRecord
        {
            ClientId = clientId,
            SiteId = siteId,
            TaskId = taskId,
            Operation = operation,
            IdempotencyKey = trimmedKey,
            ResponseJson = JsonSerializer.Serialize(responseDto, JsonOptions),
            CreatedAt = DateTimeOffset.UtcNow
        }, ct);
    }

    private async Task RecordManualMoveYardEventAsync(
        YardTask task,
        ContainerPlacement? movedPlacement,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var sourceEventId = $"MANUAL-{task.Id}";
        var exists = await db.YardEvents.AsNoTracking()
            .AnyAsync(x => x.ClientId == task.ClientId && x.SiteId == task.SiteId && x.SourceEventId == sourceEventId, ct);
        if (exists)
        {
            return;
        }

        var is40 = !string.IsNullOrWhiteSpace(task.ContainerSize) &&
                   (task.ContainerSize.Contains("40", StringComparison.Ordinal) || task.ContainerSize.Contains("45", StringComparison.Ordinal));
        var point = movedPlacement?.PlacementPoint ?? new NetTopologySuite.Geometries.Point(0, 0) { SRID = 4326 };
        Guid.TryParse(task.CreatedBy, out var createdByUserGuid);

        var ev = new YardEvent
        {
            ClientId = task.ClientId,
            SiteId = task.SiteId,
            SourceEventId = sourceEventId,
            VisitId = sourceEventId,
            EventType = "MANUAL_MOVE",
            EventStatus = YardEventStatus.Drop,
            DeviceId = string.IsNullOrWhiteSpace(task.EquipmentId) ? "MANUAL" : task.EquipmentId,
            CapturedAt = now,
            EventTimestamp = now,
            ContainerNumber = task.ContainerNo,
            ContainerConfidence = 1.0,
            ContainerSize = is40 ? ContainerSize.Ft40 : ContainerSize.Ft20,
            GpsPoint = point,
            ParkingSpotId = movedPlacement?.ParkingSpotId,
            ParkingSpotName = movedPlacement?.ParkingLocation ?? task.Destination,
            Tier = movedPlacement is not null ? ParkingTierRules.FormatTier(movedPlacement.Tier) : null,
            PlacementId = movedPlacement?.Id,
            TaskId = task.Id,
            MachineId = task.EquipmentId,
            CreatedByUserId = createdByUserGuid != Guid.Empty ? createdByUserGuid : null,
            CreatedBy = task.OperatorName ?? task.CreatedBy,
            CompletedBy = task.OperatorName ?? task.OperatorId ?? task.CreatedBy,
            IsGateOut = false,
            CreatedAt = now
        };

        await db.YardEvents.AddAsync(ev, ct);
    }

    private async Task<ContainerPlacement?> SyncPlacementOnTaskCompletedAsync(YardTask task, DateTimeOffset now, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(task.ContainerNo))
        {
            return null;
        }

        var normContainer = task.ContainerNo.Trim().ToUpperInvariant();

        try
        {
            var activePlacements = await db.ContainerPlacements
                .Include(x => x.Cells)
                .Where(x => x.ClientId == task.ClientId &&
                            x.SiteId == task.SiteId &&
                            x.ContainerNumber == normContainer &&
                            x.RemovedAt == null)
                .ToListAsync(ct);

            var dest = (task.Destination ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(dest))
            {
                return activePlacements.FirstOrDefault();
            }

            var isExitOrNonSpot = task.Type == TaskType.PICKUP ||
                                  dest.StartsWith("GATE", StringComparison.Ordinal) ||
                                  dest.StartsWith("TEMP", StringComparison.Ordinal) ||
                                  dest.StartsWith("BUFFER", StringComparison.Ordinal) ||
                                  dest.StartsWith("WORKSHOP", StringComparison.Ordinal) ||
                                  dest.StartsWith("VESSEL", StringComparison.Ordinal) ||
                                  dest.StartsWith("RAIL", StringComparison.Ordinal) ||
                                  dest.StartsWith("TRUCK", StringComparison.Ordinal);

            if (isExitOrNonSpot || !ParkingLocationName.TryParse(dest, out var bay, out var stack, out var row, out var parsedTier))
            {
                foreach (var p in activePlacements)
                {
                    foreach (var cell in p.Cells.Where(c => c.ReleasedAt == null))
                    {
                        cell.ReleasedAt = now;
                    }
                    p.RemovedAt = now;
                    p.RemovedByEventId ??= task.Id;
                }
                return null;
            }

            var targetTier = parsedTier > 0 ? parsedTier : 1;
            var is40 = ParkingStackRules.IsValid40FtLogicalStack(stack) ||
                       (!string.IsNullOrWhiteSpace(task.ContainerSize) && (task.ContainerSize.Contains("40") || task.ContainerSize.Contains("45")));
            var containerSize = is40 ? ContainerSize.Ft40 : ContainerSize.Ft20;

            var existingAtTarget = activePlacements.FirstOrDefault(p =>
                string.Equals(p.Bay, bay, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(p.RowCode, row, StringComparison.OrdinalIgnoreCase) &&
                p.LogicalStackNumber == stack &&
                p.Tier == targetTier);

            if (existingAtTarget is not null)
            {
                return existingAtTarget;
            }

            int[] physicalStacks;
            if (ParkingStackRules.IsValid40FtLogicalStack(stack))
            {
                var pair = ParkingStackRules.Get40FtPhysicalStacks(stack);
                physicalStacks = [pair.First, pair.Second];
            }
            else
            {
                physicalStacks = [stack];
            }

            var spots = await db.ParkingSpots
                .AsNoTracking()
                .Where(x => x.ClientId == task.ClientId &&
                            x.SiteId == task.SiteId &&
                            x.IsActive &&
                            x.Bay.ToUpper() == bay.ToUpperInvariant() &&
                            x.RowCode.ToUpper() == row.ToUpperInvariant() &&
                            physicalStacks.Contains(x.StackNumber))
                .OrderBy(x => x.StackNumber)
                .ToListAsync(ct);

            foreach (var p in activePlacements)
            {
                foreach (var cell in p.Cells.Where(c => c.ReleasedAt == null))
                {
                    cell.ReleasedAt = now;
                }
                p.RemovedAt = now;
                p.RemovedByEventId ??= task.Id;
            }

            if (spots.Count == 0)
            {
                return null;
            }

            var spotIds = spots.Select(s => s.Id).ToList();
            var hasConflict = await db.PlacementCells
                .AsNoTracking()
                .AnyAsync(x => spotIds.Contains(x.ParkingSpotId) && x.Tier == targetTier && x.ReleasedAt == null, ct);

            if (hasConflict)
            {
                return null;
            }

            if (activePlacements.Count > 0)
            {
                // Flush removed_at / released_at updates before inserting replacement active row to avoid partial unique index race.
                await db.SaveChangesAsync(ct);
            }

            var anchor = spots[0];
            var point = anchor.Center
                ?? anchor.Boundary?.Centroid
                ?? new NetTopologySuite.Geometries.Point(0, 0) { SRID = 4326 };

            var canonicalLocation = ParkingLocationName.Create(bay, stack, row, targetTier);
            var newPlacement = new ContainerPlacement
            {
                ClientId = task.ClientId,
                SiteId = task.SiteId,
                ParkingSpotId = anchor.Id,
                ParkingSpotName = canonicalLocation,
                ContainerNumber = normContainer,
                Size = containerSize,
                Bay = bay.ToUpperInvariant(),
                LogicalStackNumber = stack,
                RowCode = row.ToUpperInvariant(),
                Tier = targetTier,
                ParkingLocation = canonicalLocation,
                Position = stack.ToString(System.Globalization.CultureInfo.InvariantCulture),
                PlacementPoint = point,
                PlacedAt = now
            };

            foreach (var s in spots)
            {
                newPlacement.Cells.Add(new PlacementCell
                {
                    ParkingSpotId = s.Id,
                    Tier = targetTier,
                    OccupiedAt = now
                });
            }

            await db.ContainerPlacements.AddAsync(newPlacement, ct);
            return newPlacement;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Failed to sync parking spot placement on completion of task {TaskId}.", task.Id);
            return null;
        }
    }
}
