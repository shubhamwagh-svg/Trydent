using System.Text.Json;
using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Application.Tasks;

internal sealed record TaskProjection(
    string Id,
    string ContainerNo,
    string? GroupId,
    string? DependsOnJson,
    TaskType Type,
    TaskPriority Priority,
    YardTaskStatus Status,
    SlaState Sla,
    string Source,
    string Destination,
    string? EquipmentId,
    string? OperatorId,
    string? OperatorName,
    DateTimeOffset? Due,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? CompletedAt);

internal sealed record ClassifiedTaskGroup(
    string GroupKey,
    TaskProjection Main,
    IReadOnlyList<TaskProjection> Members,
    bool HasAnyOperator,
    bool AllCompleted,
    bool OnlyUnfinishedAreInReview);

internal static class TaskGroupClassifier
{
    public static List<string> ParseDependsOn(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static TaskProjection FindMainTask(List<TaskProjection> group)
    {
        if (group.Count <= 1) return group[0];

        var candidates = group
            .Where(g => !group.Any(s => s.Id != g.Id && ParseDependsOn(s.DependsOnJson).Contains(g.Id)))
            .ToList();

        if (candidates.Count == 1) return candidates[0];
        if (candidates.Count > 1) return candidates.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).First();
        return group.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).First();
    }

    public static List<ClassifiedTaskGroup> BuildGroups(
        IReadOnlyList<TaskProjection> tasks,
        string? view)
    {
        if (tasks.Count == 0) return [];

        HashSet<string>? latestContainerTaskIds = null;
        if (string.Equals(view, "latest", StringComparison.OrdinalIgnoreCase))
        {
            latestContainerTaskIds = tasks
                .GroupBy(x => x.ContainerNo, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id).First().Id)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var groups = new List<ClassifiedTaskGroup>();
        var byGroupId = tasks
            .Where(x => !string.IsNullOrWhiteSpace(x.GroupId))
            .GroupBy(x => x.GroupId!, StringComparer.OrdinalIgnoreCase);

        foreach (var g in byGroupId)
        {
            var members = g.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToList();
            if (members.Count == 0) continue;

            var main = FindMainTask(members);
            if (latestContainerTaskIds is not null)
            {
                // Keep chain if Main (or any latest container task in the chain when Main isn't overridden) is in latest view
                var isLatestMain = latestContainerTaskIds.Contains(main.Id);
                if (!isLatestMain)
                {
                    // Check if any member with same container is newer non-group task? No: if Main container's latest task IS Main, keep it
                    var mainHasNewerOutsideGroup = tasks.Any(t =>
                        string.Equals(t.ContainerNo, main.ContainerNo, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(t.GroupId, main.GroupId, StringComparison.OrdinalIgnoreCase) &&
                        (t.CreatedAt > main.CreatedAt || (t.CreatedAt == main.CreatedAt && string.CompareOrdinal(t.Id, main.Id) > 0)));
                    if (mainHasNewerOutsideGroup) continue;
                }
            }

            groups.Add(CreateGroupEntry($"GRP:{g.Key}", main, members));
        }

        foreach (var t in tasks.Where(x => string.IsNullOrWhiteSpace(x.GroupId)))
        {
            if (latestContainerTaskIds is not null && !latestContainerTaskIds.Contains(t.Id))
            {
                continue;
            }

            groups.Add(CreateGroupEntry($"TASK:{t.Id}", t, [t]));
        }

        return groups;
    }

    private static ClassifiedTaskGroup CreateGroupEntry(string key, TaskProjection main, IReadOnlyList<TaskProjection> members)
    {
        var hasAnyOp = members.Any(m => !string.IsNullOrWhiteSpace(m.OperatorId) || !string.IsNullOrWhiteSpace(m.OperatorName));
        var allCompleted = members.All(m => m.Status == YardTaskStatus.COMPLETED);
        var unfinished = members.Where(m => m.Status != YardTaskStatus.COMPLETED).ToList();
        var onlyReviewLeft = unfinished.Count > 0 && unfinished.All(m => m.Status == YardTaskStatus.IN_REVIEW);

        return new ClassifiedTaskGroup(key, main, members, hasAnyOp, allCompleted, onlyReviewLeft);
    }

    public static bool MatchesOperatorAliases(
        TaskProjection task,
        IReadOnlySet<string> idAliases,
        IReadOnlySet<string> nameAliases) =>
        (!string.IsNullOrWhiteSpace(task.OperatorId) && idAliases.Contains(task.OperatorId.Trim().ToUpperInvariant())) ||
        (!string.IsNullOrWhiteSpace(task.OperatorName) && nameAliases.Contains(task.OperatorName.Trim().ToUpperInvariant()));

    public static bool GroupBelongsToOperator(
        ClassifiedTaskGroup group,
        IReadOnlySet<string> idAliases,
        IReadOnlySet<string> nameAliases) =>
        group.Members.Any(m => MatchesOperatorAliases(m, idAliases, nameAliases));

    public static bool GroupMatchesSingleOperator(ClassifiedTaskGroup group, string operatorId)
    {
        var norm = operatorId.Trim();
        return group.Members.Any(m =>
            (!string.IsNullOrWhiteSpace(m.OperatorId) && string.Equals(m.OperatorId.Trim(), norm, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(m.OperatorName) && string.Equals(m.OperatorName.Trim(), norm, StringComparison.OrdinalIgnoreCase)));
    }

    public static bool IsGroupInTab(
        ClassifiedTaskGroup group,
        string normalizedTab,
        bool mineFilter,
        IReadOnlySet<string> idAliases,
        IReadOnlySet<string> nameAliases,
        string? explicitOperatorId)
    {
        switch (normalizedTab)
        {
            case "completed":
                if (!group.AllCompleted) return false;
                if (mineFilter) return GroupBelongsToOperator(group, idAliases, nameAliases);
                if (!string.IsNullOrWhiteSpace(explicitOperatorId)) return GroupMatchesSingleOperator(group, explicitOperatorId);
                return true;

            case "unassigned":
                return !group.AllCompleted && !group.OnlyUnfinishedAreInReview && !group.HasAnyOperator;

            case "assigned":
                if (group.AllCompleted || group.OnlyUnfinishedAreInReview || !group.HasAnyOperator) return false;
                if (mineFilter) return GroupBelongsToOperator(group, idAliases, nameAliases);
                if (!string.IsNullOrWhiteSpace(explicitOperatorId)) return GroupMatchesSingleOperator(group, explicitOperatorId);
                return true;

            case "all":
                if (group.AllCompleted || group.OnlyUnfinishedAreInReview) return false;
                if (mineFilter) return GroupBelongsToOperator(group, idAliases, nameAliases);
                if (!string.IsNullOrWhiteSpace(explicitOperatorId)) return GroupMatchesSingleOperator(group, explicitOperatorId);
                return true;

            default:
                return false;
        }
    }

    public static (int All, int Assigned, int Unassigned, int Completed, int Review) ComputeOperatorCounts(
        IReadOnlyList<TaskProjection> tasks,
        IReadOnlySet<string> idAliases,
        IReadOnlySet<string> nameAliases,
        string? view,
        bool scopeAllAndCompletedToMine = false)
    {
        var groups = BuildGroups(tasks, view);
        var groupByGroupId = groups
            .Where(g => !string.IsNullOrWhiteSpace(g.Main.GroupId))
            .ToDictionary(g => g.Main.GroupId!, StringComparer.OrdinalIgnoreCase);

        var allCount = groups.Count(g => IsGroupInTab(g, "all", scopeAllAndCompletedToMine, idAliases, nameAliases, null));
        var assignedCount = groups.Count(g => IsGroupInTab(g, "assigned", true, idAliases, nameAliases, null));
        var unassignedCount = groups.Count(g => IsGroupInTab(g, "unassigned", false, idAliases, nameAliases, null));
        var completedCount = groups.Count(g => IsGroupInTab(g, "completed", true, idAliases, nameAliases, null));

        var reviewCount = 0;
        foreach (var t in tasks.Where(x => x.Status == YardTaskStatus.IN_REVIEW))
        {
            if (MatchesOperatorAliases(t, idAliases, nameAliases))
            {
                reviewCount++;
                continue;
            }

            if (!string.IsNullOrWhiteSpace(t.GroupId) &&
                groupByGroupId.TryGetValue(t.GroupId, out var grp) &&
                GroupBelongsToOperator(grp, idAliases, nameAliases))
            {
                reviewCount++;
            }
        }

        return (allCount, assignedCount, unassignedCount, completedCount, reviewCount);
    }

    public static bool TaskMatchesNonTabFilters(
        TaskProjection t,
        TaskType? type,
        TaskPriority? priority,
        YardTaskStatus? status,
        IReadOnlyList<YardTaskStatus>? statuses,
        string? sourceBlock,
        string? locationBlock,
        string? equipmentId,
        string? containerNo,
        string? q,
        DateTimeOffset? dueFrom,
        DateTimeOffset? dueTo,
        DateTimeOffset? createdFrom,
        DateTimeOffset? createdTo,
        SlaState? sla)
    {
        if (type.HasValue && t.Type != type.Value) return false;
        if (priority.HasValue && t.Priority != priority.Value) return false;
        if (status.HasValue && t.Status != status.Value) return false;
        if (statuses is { Count: > 0 } && !statuses.Contains(t.Status)) return false;
        if (!string.IsNullOrWhiteSpace(sourceBlock) && !t.Source.StartsWith(sourceBlock, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(locationBlock) &&
            !t.Source.StartsWith(locationBlock, StringComparison.OrdinalIgnoreCase) &&
            !t.Destination.StartsWith(locationBlock, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(equipmentId) && !string.Equals(t.EquipmentId, equipmentId, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(containerNo) && !t.ContainerNo.Contains(containerNo.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            var match = t.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        t.ContainerNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(t.OperatorName) && t.OperatorName.Contains(term, StringComparison.OrdinalIgnoreCase));
            if (!match) return false;
        }
        if (dueFrom.HasValue && (!t.Due.HasValue || t.Due.Value < dueFrom.Value.ToUniversalTime())) return false;
        if (dueTo.HasValue && (!t.Due.HasValue || t.Due.Value > dueTo.Value.ToUniversalTime())) return false;
        if (createdFrom.HasValue && t.CreatedAt < createdFrom.Value.ToUniversalTime()) return false;
        if (createdTo.HasValue && t.CreatedAt > createdTo.Value.ToUniversalTime()) return false;
        if (sla.HasValue && t.Sla != sla.Value) return false;
        return true;
    }

    public static bool GroupMatchesNonTabFilters(
        ClassifiedTaskGroup g,
        TaskType? type,
        TaskPriority? priority,
        YardTaskStatus? status,
        IReadOnlyList<YardTaskStatus>? statuses,
        string? sourceBlock,
        string? locationBlock,
        string? equipmentId,
        string? containerNo,
        string? q,
        DateTimeOffset? dueFrom,
        DateTimeOffset? dueTo,
        DateTimeOffset? createdFrom,
        DateTimeOffset? createdTo,
        SlaState? sla)
    {
        var m = g.Main;
        if (type.HasValue && m.Type != type.Value) return false;
        if (priority.HasValue && m.Priority != priority.Value) return false;
        if (sla.HasValue && m.Sla != sla.Value) return false;
        if (dueFrom.HasValue && (!m.Due.HasValue || m.Due.Value < dueFrom.Value.ToUniversalTime())) return false;
        if (dueTo.HasValue && (!m.Due.HasValue || m.Due.Value > dueTo.Value.ToUniversalTime())) return false;
        if (createdFrom.HasValue && m.CreatedAt < createdFrom.Value.ToUniversalTime()) return false;
        if (createdTo.HasValue && m.CreatedAt > createdTo.Value.ToUniversalTime()) return false;

        if (status.HasValue && !g.Members.Any(x => x.Status == status.Value)) return false;
        if (statuses is { Count: > 0 } && !g.Members.Any(x => statuses.Contains(x.Status))) return false;
        if (!string.IsNullOrWhiteSpace(sourceBlock) && !g.Members.Any(x => x.Source.StartsWith(sourceBlock, StringComparison.OrdinalIgnoreCase))) return false;
        if (!string.IsNullOrWhiteSpace(locationBlock) && !g.Members.Any(x =>
            x.Source.StartsWith(locationBlock, StringComparison.OrdinalIgnoreCase) ||
            x.Destination.StartsWith(locationBlock, StringComparison.OrdinalIgnoreCase))) return false;
        if (!string.IsNullOrWhiteSpace(equipmentId) && !g.Members.Any(x => string.Equals(x.EquipmentId, equipmentId, StringComparison.OrdinalIgnoreCase))) return false;

        if (!string.IsNullOrWhiteSpace(containerNo))
        {
            var cn = containerNo.Trim();
            if (!g.Members.Any(x => x.ContainerNo.Contains(cn, StringComparison.OrdinalIgnoreCase))) return false;
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            if (!g.Members.Any(x =>
                x.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.ContainerNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(x.OperatorName) && x.OperatorName.Contains(term, StringComparison.OrdinalIgnoreCase))))
            {
                return false;
            }
        }

        return true;
    }

    public static IEnumerable<TaskProjection> ApplySort(IEnumerable<TaskProjection> source, string? sort) =>
        sort switch
        {
            "updatedAt" => source.OrderBy(x => x.UpdatedAt).ThenBy(x => x.Id),
            "-updatedAt" => source.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id),
            "createdAt" => source.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id),
            "-createdAt" or "" or null => source.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id),
            "due" => source.OrderBy(x => x.Due).ThenBy(x => x.Id),
            "-due" => source.OrderByDescending(x => x.Due).ThenByDescending(x => x.Id),
            "priority" => source.OrderBy(x => x.Priority).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id),
            "-priority" => source.OrderByDescending(x => x.Priority).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id),
            "id" => source.OrderBy(x => x.Id),
            "-id" => source.OrderByDescending(x => x.Id),
            _ => source.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
        };
}
