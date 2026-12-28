using System.Text.Json;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CFS.YardOps.Application.Tasks;

internal static class TaskLifecycleHelper
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static List<StatusHistoryEntryDto> DeserializeStatusHistory(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<StatusHistoryEntryDto>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static void AppendStatusHistory(
        YardTask task,
        string? fromStatus,
        string toStatus,
        string changedBy,
        DateTimeOffset now)
    {
        var history = DeserializeStatusHistory(task.StatusHistoryJson);
        history.Add(new StatusHistoryEntryDto(now, fromStatus, toStatus, changedBy));
        task.StatusHistoryJson = JsonSerializer.Serialize(history, JsonOptions);
    }

    public static List<string> DeserializeStringList(string? json)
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

    public static void MarkAllStepsCompleted(YardTask task, string? updatedDestination, DateTimeOffset now)
    {
        if (task.Steps is null || task.Steps.Count == 0) return;

        foreach (var step in task.Steps)
        {
            if (step.No == 2 && !string.IsNullOrWhiteSpace(updatedDestination))
            {
                step.Label = $"Move to destination {updatedDestination}";
            }

            step.State = StepState.COMPLETED;
            step.CompletedAt ??= now;
        }
    }

    public static async Task<IReadOnlyList<(YardTask Task, YardTaskStatus PreviousStatus)>> UnlockWaitingTasksAsync(
        IYardOpsDbContext db,
        Guid clientId,
        Guid siteId,
        YardTask completedTask,
        string performedBy,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(completedTask.GroupId))
        {
            return [];
        }

        var waitingTasks = await db.Tasks
            .Where(x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && x.GroupId == completedTask.GroupId
                     && x.Status == YardTaskStatus.WAITING
                     && !x.IsDeleted)
            .ToListAsync(ct);

        if (waitingTasks.Count == 0)
        {
            return [];
        }

        var unlocked = new List<(YardTask Task, YardTaskStatus PreviousStatus)>();

        foreach (var wt in waitingTasks)
        {
            var wDeps = DeserializeStringList(wt.DependsOnJson);
            var allDone = wDeps.Count == 0 || await db.Tasks
                .AsNoTracking()
                .Where(x => x.ClientId == clientId && x.SiteId == siteId && wDeps.Contains(x.Id) && !x.IsDeleted)
                .AllAsync(x => x.Id == completedTask.Id || x.Status == YardTaskStatus.COMPLETED, ct);

            if (!allDone) continue;

            var oldStatus = wt.Status;
            wt.Status = YardTaskStatus.UNASSIGNED;
            wt.UpdatedAt = now;
            AppendStatusHistory(wt, oldStatus.ToString(), YardTaskStatus.UNASSIGNED.ToString(), performedBy, now);
            unlocked.Add((wt, oldStatus));
        }

        return unlocked;
    }

    public static TaskStatusNotificationDto ToNotification(
        YardTask task,
        YardTaskStatus previousStatus,
        string changedBy,
        string trigger,
        string? previousDestination = null,
        Guid? yardEventId = null,
        IReadOnlyList<string>? unlockedTaskIds = null) =>
        new(
            TaskId: task.Id,
            ClientId: task.ClientId,
            SiteId: task.SiteId,
            ContainerNo: task.ContainerNo,
            Type: task.Type.ToString(),
            Status: task.Status.ToString(),
            PreviousStatus: previousStatus.ToString(),
            Source: task.Source,
            Destination: task.Destination,
            PreviousDestination: previousDestination,
            EquipmentId: task.EquipmentId,
            OperatorId: task.OperatorId,
            OperatorName: task.OperatorName,
            CompletedAt: task.CompletedAt,
            UpdatedAt: task.UpdatedAt,
            ChangedBy: changedBy,
            Trigger: trigger,
            YardEventId: yardEventId,
            UnlockedTaskIds: unlockedTaskIds is { Count: > 0 } ? unlockedTaskIds : null);

    public static async Task SafeNotifyAsync(
        ITaskEventNotifier? notifier,
        TaskStatusNotificationDto notification,
        ILogger? logger,
        CancellationToken ct)
    {
        YardOpsSiteReadCache.InvalidateSite(notification.ClientId, notification.SiteId);
        if (notifier is null) return;

        try
        {
            await notifier.NotifyTaskStatusChangedAsync(notification, ct);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Failed to publish real-time task status notification for Task {TaskId} ({Status}).",
                notification.TaskId, notification.Status);
        }
    }
}
