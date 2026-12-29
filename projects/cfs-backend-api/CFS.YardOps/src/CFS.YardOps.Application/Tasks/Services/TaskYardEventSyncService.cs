using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Tasks.Services;

public sealed class TaskYardEventSyncService(IYardOpsDbContext db) : ITaskYardEventSyncService
{
    private static readonly TimeSpan PreCreationClockSkewTolerance = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyList<TaskStatusNotificationDto>> SyncOnDropEventAsync(
        YardEvent ev,
        string finalDropLocation,
        CancellationToken ct = default)
    {
        if (ev.EventStatus != YardEventStatus.Drop)
        {
            return [];
        }

        var normContainer = ev.ContainerNumber.Trim().ToUpperInvariant();
        var effectiveDropLocation = string.IsNullOrWhiteSpace(finalDropLocation) ? "UNKNOWN" : finalDropLocation.Trim();

        if (!string.IsNullOrWhiteSpace(ev.TaskId))
        {
            var linkedTask = await db.Tasks
                .Include(x => x.Steps)
                .FirstOrDefaultAsync(x => x.ClientId == ev.ClientId
                                       && x.SiteId == ev.SiteId
                                       && x.Id == ev.TaskId
                                       && !x.IsDeleted, ct);

            if (linkedTask is not null)
            {
                var isUnknownContainer = string.IsNullOrWhiteSpace(normContainer) ||
                    string.Equals(normContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase);

                if (isUnknownContainer ||
                    string.Equals(linkedTask.ContainerNo.Trim(), normContainer, StringComparison.OrdinalIgnoreCase))
                {
                    if (isUnknownContainer && !string.IsNullOrWhiteSpace(linkedTask.ContainerNo))
                    {
                        ev.ContainerNumber = linkedTask.ContainerNo.Trim().ToUpperInvariant();
                    }

                    if (linkedTask.Status is not YardTaskStatus.COMPLETED and not YardTaskStatus.CANCELLED)
                    {
                        return await ApplyDropCompletionAsync(
                            linkedTask,
                            ev,
                            effectiveDropLocation,
                            linkedTask.Status,
                            "HARDWARE_DROP_COMPLETED",
                            ct);
                    }

                    ApplyAttributionSync(ev, linkedTask, setCompletedBy: linkedTask.Status == YardTaskStatus.COMPLETED);
                    await LinkMatchingPickEventsAsync(linkedTask, ev, linkedTask.CreatedAt - PreCreationClockSkewTolerance, claimedEventIds: null, ct);

                    if (!string.Equals(linkedTask.Destination, effectiveDropLocation, StringComparison.OrdinalIgnoreCase))
                    {
                        var now = DateTimeOffset.UtcNow;
                        var prevDest = linkedTask.Destination;
                        var changedBy = FormatChangedBy(ev.DeviceId);

                        linkedTask.Destination = effectiveDropLocation;
                        linkedTask.UpdatedAt = now;
                        if (linkedTask.Steps is not null)
                        {
                            foreach (var step in linkedTask.Steps.Where(s => s.No == 2))
                            {
                                step.Label = $"Move to destination {effectiveDropLocation}";
                            }
                        }

                        await db.AuditLogs.AddAsync(new TaskAuditLog
                        {
                            ClientId = ev.ClientId,
                            SiteId = ev.SiteId,
                            TaskId = linkedTask.Id,
                            Entity = "task",
                            Action = "YARD_EVENT_LOCATION_SYNCED",
                            Details = $"Destination updated from '{prevDest}' to '{effectiveDropLocation}' from updated yard drop event {ev.Id} ({ev.DeviceId}).",
                            PerformedBy = changedBy,
                            PerformedAt = now
                        }, ct);

                        return
                        [
                            TaskLifecycleHelper.ToNotification(
                                linkedTask,
                                linkedTask.Status,
                                changedBy,
                                trigger: "YARD_EVENT_UPDATED",
                                previousDestination: prevDest,
                                yardEventId: ev.Id)
                        ];
                    }

                    return [];
                }

                // Container on the yard event was corrected away from the previously linked task.
                await db.AuditLogs.AddAsync(new TaskAuditLog
                {
                    ClientId = ev.ClientId,
                    SiteId = ev.SiteId,
                    TaskId = linkedTask.Id,
                    Entity = "task",
                    Action = "YARD_EVENT_UNLINKED",
                    Details = $"Yard event {ev.Id} container changed from '{linkedTask.ContainerNo}' to '{normContainer}'; unlinked event from task.",
                    PerformedBy = FormatChangedBy(ev.DeviceId),
                    PerformedAt = DateTimeOffset.UtcNow
                }, ct);

                ev.TaskId = null;
            }
            else
            {
                ev.TaskId = null;
            }
        }

        if (string.IsNullOrWhiteSpace(normContainer) || string.Equals(normContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var activeTask = await FindMatchingActiveTaskAsync(
            ev.ClientId,
            ev.SiteId,
            normContainer,
            includeSteps: true,
            preferDropOrder: true,
            ct);

        if (activeTask is null)
        {
            return [];
        }

        return await ApplyDropCompletionAsync(
            activeTask,
            ev,
            effectiveDropLocation,
            activeTask.Status,
            "HARDWARE_DROP_COMPLETED",
            ct);
    }

    public async Task<IReadOnlyList<TaskStatusNotificationDto>> SyncOnPickEventAsync(YardEvent ev, CancellationToken ct = default)
    {
        if (ev.EventStatus != YardEventStatus.Pick)
        {
            return [];
        }

        var normContainer = YardEventMetadataHelper.NormalizeOptional(ev.ContainerNumber)?.ToUpperInvariant();
        var isUnknownContainer = string.IsNullOrWhiteSpace(normContainer) ||
            string.Equals(normContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(ev.TaskId))
        {
            var linkedTask = await db.Tasks
                .Include(x => x.Steps)
                .FirstOrDefaultAsync(x => x.ClientId == ev.ClientId
                                       && x.SiteId == ev.SiteId
                                       && x.Id == ev.TaskId
                                       && !x.IsDeleted, ct);

            if (linkedTask is not null &&
                (isUnknownContainer || string.Equals(linkedTask.ContainerNo.Trim(), normContainer, StringComparison.OrdinalIgnoreCase)))
            {
                if (isUnknownContainer && !string.IsNullOrWhiteSpace(linkedTask.ContainerNo))
                {
                    ev.ContainerNumber = linkedTask.ContainerNo.Trim().ToUpperInvariant();
                }

                ApplyAttributionSync(ev, linkedTask, setCompletedBy: false);
                return await TryPromoteAssignedTaskToInProgressAsync(linkedTask, ev, ct);
            }

            ev.TaskId = null;
        }

        if (isUnknownContainer || normContainer is null)
        {
            return [];
        }

        var activeTask = await FindMatchingActiveTaskAsync(
            ev.ClientId,
            ev.SiteId,
            normContainer,
            includeSteps: true,
            preferDropOrder: false,
            ct);

        if (activeTask is null && !string.IsNullOrWhiteSpace(ev.VisitId))
        {
            // Pair late or retried PICK with a recently completed task whose linked DROP shares the same hardware VisitId.
            var normVisit = ev.VisitId.Trim();
            var matchedTaskId = await db.YardEvents
                .AsNoTracking()
                .Where(d => d.ClientId == ev.ClientId
                         && d.SiteId == ev.SiteId
                         && d.EventStatus == YardEventStatus.Drop
                         && d.TaskId != null
                         && d.VisitId == normVisit)
                .OrderByDescending(d => d.EventTimestamp)
                .Select(d => d.TaskId)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(matchedTaskId))
            {
                activeTask = await db.Tasks
                    .Include(x => x.Steps)
                    .FirstOrDefaultAsync(x => x.ClientId == ev.ClientId
                                           && x.SiteId == ev.SiteId
                                           && !x.IsDeleted
                                           && x.Id == matchedTaskId
                                           && x.ContainerNo.ToUpper() == normContainer, ct);
            }
        }

        if (activeTask is null)
        {
            return [];
        }

        ev.TaskId = activeTask.Id;
        ApplyAttributionSync(ev, activeTask, setCompletedBy: false);
        return await TryPromoteAssignedTaskToInProgressAsync(activeTask, ev, ct);
    }

    private async Task<IReadOnlyList<TaskStatusNotificationDto>> TryPromoteAssignedTaskToInProgressAsync(
        YardTask task,
        YardEvent ev,
        CancellationToken ct)
    {
        if (task.Status != YardTaskStatus.ASSIGNED)
        {
            return [];
        }

        var deps = TaskLifecycleHelper.DeserializeStringList(task.DependsOnJson);
        if (deps.Count > 0)
        {
            var hasPendingDeps = await db.Tasks
                .AsNoTracking()
                .AnyAsync(x => x.ClientId == task.ClientId
                            && x.SiteId == task.SiteId
                            && deps.Contains(x.Id)
                            && x.Status != YardTaskStatus.COMPLETED
                            && !x.IsDeleted, ct);
            if (hasPendingDeps)
            {
                return [];
            }
        }

        var now = DateTimeOffset.UtcNow;
        var prevStatus = task.Status;
        task.Status = YardTaskStatus.IN_PROGRESS;
        task.UpdatedAt = now;

        if (string.IsNullOrWhiteSpace(task.EquipmentId))
        {
            var machineOrDevice = YardEventMetadataHelper.NormalizeOptional(ev.MachineId)
                ?? YardEventMetadataHelper.NormalizeOptional(ev.DeviceId);
            if (!string.IsNullOrWhiteSpace(machineOrDevice))
            {
                task.EquipmentId = machineOrDevice;
            }
        }

        if (string.IsNullOrWhiteSpace(task.OperatorId) && ev.CreatedByUserId.HasValue && ev.CreatedByUserId.Value != Guid.Empty)
        {
            task.OperatorId = ev.CreatedByUserId.Value.ToString("D");
            if (string.IsNullOrWhiteSpace(task.OperatorName))
            {
                task.OperatorName = YardEventMetadataHelper.NormalizeOptional(ev.CompletedBy)
                    ?? YardEventMetadataHelper.NormalizeOptional(ev.CreatedBy);
            }
        }

        var firstStep = task.Steps?.FirstOrDefault(s => s.No == 1);
        if (firstStep is not null && firstStep.State == StepState.PENDING)
        {
            firstStep.State = StepState.IN_PROGRESS;
        }

        var changedBy = YardEventMetadataHelper.NormalizeOptional(ev.CompletedBy)
            ?? YardEventMetadataHelper.NormalizeOptional(ev.CreatedBy)
            ?? YardEventMetadataHelper.NormalizeOptional(ev.MachineId)
            ?? YardEventMetadataHelper.NormalizeOptional(ev.DeviceId)
            ?? "edge-hardware";

        TaskLifecycleHelper.AppendStatusHistory(task, prevStatus.ToString(), YardTaskStatus.IN_PROGRESS.ToString(), changedBy, now);
        await db.AuditLogs.AddAsync(new TaskAuditLog
        {
            ClientId = task.ClientId,
            SiteId = task.SiteId,
            TaskId = task.Id,
            Entity = "task",
            Action = "HARDWARE_PICK_STARTED",
            Details = $"Pick event {ev.SourceEventId} ({ev.ContainerNumber}) moved task from ASSIGNED to IN_PROGRESS.",
            PerformedBy = changedBy,
            PerformedAt = now
        }, ct);

        return
        [
            TaskLifecycleHelper.ToNotification(
                task,
                prevStatus,
                changedBy,
                trigger: "HARDWARE_PICK_STARTED",
                yardEventId: ev.Id)
        ];
    }

    public async Task<IReadOnlyList<TaskStatusNotificationDto>> SyncOnTaskStartedAsync(
        YardTask task,
        YardTaskStatus previousStatusBeforeStart,
        CancellationToken ct = default)
    {
        if (task.Status is not (YardTaskStatus.IN_REVIEW
                               or YardTaskStatus.IN_PROGRESS
                               or YardTaskStatus.ARRIVED_AT_PICKUP
                               or YardTaskStatus.PICKUP_DONE))
        {
            return [];
        }

        var normContainer = task.ContainerNo.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normContainer) || string.Equals(normContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var matchingDrop = await FindMatchingUnlinkedDropAsync(
            task.ClientId,
            task.SiteId,
            normContainer,
            task.CreatedAt - PreCreationClockSkewTolerance,
            excludedEventIds: null,
            ct);

        if (matchingDrop is null)
        {
            await LinkMatchingPickEventsAsync(
                task,
                dropEvent: null,
                task.CreatedAt - PreCreationClockSkewTolerance,
                claimedEventIds: null,
                ct);
            return [];
        }

        var effectiveDropLocation = await ResolveEffectiveDropLocationAsync(matchingDrop, ct);

        return await ApplyDropCompletionAsync(
            task,
            matchingDrop,
            effectiveDropLocation,
            previousStatusBeforeStart,
            "HARDWARE_DROP_SYNCED_ON_START",
            ct);
    }

    /// <summary>
    /// Reconciles tasks waiting in <see cref="YardTaskStatus.IN_REVIEW"/> against delayed unlinked DROP yard events
    /// and persists any completions via <see cref="IYardOpsDbContext.SaveChangesAsync"/>.
    /// </summary>
    public async Task<IReadOnlyList<TaskStatusNotificationDto>> ReconcileReviewTasksAsync(CancellationToken ct = default)
    {
        var reviewTasks = await db.Tasks
            .Include(x => x.Steps)
            .Where(t => !t.IsDeleted
                     && t.Status == YardTaskStatus.IN_REVIEW
                     && t.ContainerNo != null
                     && t.ContainerNo.Trim() != ""
                     && t.ContainerNo.Trim().ToUpper() != "UNKNOWN"
                     && db.YardEvents.Any(ev =>
                         ev.ClientId == t.ClientId
                         && ev.SiteId == t.SiteId
                         && ev.EventStatus == YardEventStatus.Drop
                         && ev.TaskId == null
                         && ev.ContainerNumber != null
                         && ev.ContainerNumber.Trim().ToUpper() == t.ContainerNo.Trim().ToUpper()
                         && ev.EventTimestamp >= t.CreatedAt - PreCreationClockSkewTolerance))
            .OrderBy(t => t.UpdatedAt)
            .ThenBy(t => t.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        if (reviewTasks.Count == 0)
        {
            return [];
        }

        var notifications = new List<TaskStatusNotificationDto>();
        var claimedEventIds = new HashSet<Guid>();

        foreach (var task in reviewTasks)
        {
            var normContainer = task.ContainerNo.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(normContainer) || string.Equals(normContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var matchingDrop = await FindMatchingUnlinkedDropAsync(
                task.ClientId,
                task.SiteId,
                normContainer,
                task.CreatedAt - PreCreationClockSkewTolerance,
                claimedEventIds,
                ct);

            if (matchingDrop is null)
            {
                continue;
            }

            claimedEventIds.Add(matchingDrop.Id);
            var effectiveDropLocation = await ResolveEffectiveDropLocationAsync(matchingDrop, ct);

            var taskNotifications = await ApplyDropCompletionAsync(
                task,
                matchingDrop,
                effectiveDropLocation,
                task.Status,
                "HARDWARE_DROP_REVIEW_RECONCILED",
                ct);

            notifications.AddRange(taskNotifications);
        }

        if (notifications.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        return notifications;
    }

    private async Task LinkMatchingPickEventsAsync(
        YardTask task,
        YardEvent? dropEvent,
        DateTimeOffset minTimestamp,
        HashSet<Guid>? claimedEventIds,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(task.ContainerNo))
        {
            return;
        }

        var normContainer = task.ContainerNo.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normContainer) || string.Equals(normContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var visitId = !string.IsNullOrWhiteSpace(dropEvent?.VisitId) ? dropEvent.VisitId.Trim() : null;
        var maxTimestamp = dropEvent?.EventTimestamp;

        var query = db.YardEvents
            .Where(x => x.ClientId == task.ClientId
                     && x.SiteId == task.SiteId
                     && x.EventStatus == YardEventStatus.Pick
                     && x.TaskId == null
                     && x.EventTimestamp >= minTimestamp);

        if (maxTimestamp.HasValue)
        {
            var upperBound = maxTimestamp.Value;
            query = query.Where(x => x.EventTimestamp <= upperBound);
        }

        if (claimedEventIds is { Count: > 0 })
        {
            query = query.Where(x => !claimedEventIds.Contains(x.Id));
        }

        if (visitId is not null)
        {
            query = query.Where(x =>
                (x.ContainerNumber != null && x.ContainerNumber.Trim().ToUpper() == normContainer) ||
                (x.VisitId == visitId && (x.ContainerNumber == null || x.ContainerNumber.Trim().ToUpper() == "UNKNOWN" || x.ContainerNumber.Trim().ToUpper() == normContainer)));
        }
        else
        {
            query = query.Where(x => x.ContainerNumber != null && x.ContainerNumber.Trim().ToUpper() == normContainer);
        }

        var matchingPicks = await query
            .OrderByDescending(x => x.EventTimestamp)
            .ThenByDescending(x => x.CreatedAt)
            .Take(5)
            .ToListAsync(ct);

        foreach (var pickEv in matchingPicks)
        {
            if (claimedEventIds is not null && !claimedEventIds.Add(pickEv.Id))
            {
                continue;
            }

            pickEv.TaskId = task.Id;
            if (string.IsNullOrWhiteSpace(pickEv.ContainerNumber) ||
                string.Equals(pickEv.ContainerNumber.Trim(), "UNKNOWN", StringComparison.OrdinalIgnoreCase))
            {
                pickEv.ContainerNumber = normContainer;
            }

            ApplyAttributionSync(pickEv, task, setCompletedBy: false);
        }
    }

    private Task<YardEvent?> FindMatchingUnlinkedDropAsync(
        Guid clientId,
        Guid siteId,
        string normContainer,
        DateTimeOffset minTimestamp,
        IReadOnlyCollection<Guid>? excludedEventIds,
        CancellationToken ct)
    {
        var query = db.YardEvents
            .Where(x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && x.EventStatus == YardEventStatus.Drop
                     && x.TaskId == null
                     && x.ContainerNumber != null
                     && x.ContainerNumber.Trim().ToUpper() == normContainer
                     && x.EventTimestamp >= minTimestamp);

        if (excludedEventIds is { Count: > 0 })
        {
            query = query.Where(x => !excludedEventIds.Contains(x.Id));
        }

        return query
            .OrderByDescending(x => x.EventTimestamp)
            .ThenByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<string> ResolveEffectiveDropLocationAsync(YardEvent dropEvent, CancellationToken ct)
    {
        var finalDropLocation = dropEvent.ParkingSpotName;
        if (dropEvent.PlacementId.HasValue)
        {
            var placementLocation = await db.ContainerPlacements
                .AsNoTracking()
                .Where(x => x.Id == dropEvent.PlacementId.Value)
                .Select(x => x.ParkingLocation)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(placementLocation))
            {
                finalDropLocation = placementLocation;
            }
        }

        return string.IsNullOrWhiteSpace(finalDropLocation) ? "UNKNOWN" : finalDropLocation.Trim();
    }

    private async Task<IReadOnlyList<TaskStatusNotificationDto>> ApplyDropCompletionAsync(
        YardTask task,
        YardEvent dropEvent,
        string finalDropLocation,
        YardTaskStatus notificationPreviousStatus,
        string auditAction,
        CancellationToken ct)
    {
        var completionNow = DateTimeOffset.UtcNow;
        var historyFromStatus = task.Status;
        var previousDestination = task.Destination;
        var changedBy = FormatChangedBy(dropEvent.DeviceId);

        task.Destination = finalDropLocation;
        task.Status = YardTaskStatus.COMPLETED;
        task.CompletedAt = completionNow;
        task.UpdatedAt = completionNow;
        task.Sla = SlaState.ON_TRACK;
        dropEvent.TaskId = task.Id;
        ApplyAttributionSync(dropEvent, task, setCompletedBy: true);
        await LinkMatchingPickEventsAsync(
            task,
            dropEvent,
            task.CreatedAt - PreCreationClockSkewTolerance,
            claimedEventIds: null,
            ct);

        TaskLifecycleHelper.MarkAllStepsCompleted(task, finalDropLocation, completionNow);
        TaskLifecycleHelper.AppendStatusHistory(
            task,
            historyFromStatus.ToString(),
            YardTaskStatus.COMPLETED.ToString(),
            changedBy,
            completionNow);

        var unlocked = await TaskLifecycleHelper.UnlockWaitingTasksAsync(
            db, task.ClientId, task.SiteId, task, changedBy, completionNow, ct);
        var unlockedIds = unlocked.Select(u => u.Task.Id).ToList();

        await db.AuditLogs.AddAsync(new TaskAuditLog
        {
            ClientId = task.ClientId,
            SiteId = task.SiteId,
            TaskId = task.Id,
            Entity = "task",
            Action = auditAction,
            Details = string.Equals(previousDestination, finalDropLocation, StringComparison.OrdinalIgnoreCase)
                ? $"Task auto-completed from hardware drop event {dropEvent.Id} ({dropEvent.DeviceId}) at {finalDropLocation}."
                : $"Task auto-completed from hardware drop event {dropEvent.Id} ({dropEvent.DeviceId}). Destination updated from '{previousDestination}' to '{finalDropLocation}'.",
            PerformedBy = changedBy,
            PerformedAt = completionNow
        }, ct);

        var notifications = new List<TaskStatusNotificationDto>(1 + unlocked.Count)
        {
            TaskLifecycleHelper.ToNotification(
                task,
                notificationPreviousStatus,
                changedBy,
                trigger: "HARDWARE_DROP",
                previousDestination: previousDestination,
                yardEventId: dropEvent.Id,
                unlockedTaskIds: unlockedIds)
        };

        foreach (var (unlockedTask, unlockedPrevStatus) in unlocked)
        {
            notifications.Add(TaskLifecycleHelper.ToNotification(
                unlockedTask,
                unlockedPrevStatus,
                changedBy,
                trigger: "CASCADE_UNLOCK"));
        }

        return notifications;
    }

    private Task<YardTask?> FindMatchingActiveTaskAsync(
        Guid clientId,
        Guid siteId,
        string normContainer,
        bool includeSteps,
        bool preferDropOrder,
        CancellationToken ct)
    {
        IQueryable<YardTask> query = includeSteps ? db.Tasks.Include(x => x.Steps) : db.Tasks;

        return query
            .Where(x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && !x.IsDeleted
                     && x.ContainerNo.ToUpper() == normContainer
                     && (x.Status == YardTaskStatus.IN_REVIEW
                         || x.Status == YardTaskStatus.IN_PROGRESS
                         || x.Status == YardTaskStatus.PICKUP_DONE
                         || x.Status == YardTaskStatus.ARRIVED_AT_PICKUP
                         || x.Status == YardTaskStatus.ASSIGNED))
            .OrderByDescending(x => x.Status == YardTaskStatus.IN_REVIEW ? 4
                                  : x.Status == YardTaskStatus.IN_PROGRESS ? 3
                                  : x.Status == YardTaskStatus.PICKUP_DONE ? 2
                                  : x.Status == YardTaskStatus.ARRIVED_AT_PICKUP ? 1
                                  : 0)
            .ThenByDescending(x => preferDropOrder
                ? (x.Type == TaskType.DROP ? 2 : x.Type == TaskType.REHANDLE ? 1 : 0)
                : (x.Type == TaskType.PICKUP ? 2 : x.Type == TaskType.REHANDLE ? 1 : 0))
            .ThenByDescending(x => x.UpdatedAt)
            .ThenByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    private static void ApplyAttributionSync(YardEvent ev, YardTask task, bool setCompletedBy)
    {
        var eventMachine = YardEventMetadataHelper.NormalizeOptional(ev.MachineId)
            ?? YardEventMetadataHelper.NormalizeOptional(ev.DeviceId);

        if (string.IsNullOrWhiteSpace(task.EquipmentId) && eventMachine is not null)
        {
            task.EquipmentId = eventMachine;
        }

        if (string.IsNullOrWhiteSpace(ev.MachineId))
        {
            ev.MachineId = YardEventMetadataHelper.NormalizeOptional(task.EquipmentId) ?? eventMachine;
        }

        var actorName = YardEventMetadataHelper.NormalizeOptional(ev.UpdatedBy)
            ?? YardEventMetadataHelper.NormalizeOptional(ev.CreatedBy);
        if (string.IsNullOrWhiteSpace(task.OperatorName) && actorName is not null)
        {
            task.OperatorName = actorName;
        }

        var actorUserId = ev.UpdatedByUserId ?? ev.CreatedByUserId;
        if (string.IsNullOrWhiteSpace(task.OperatorId) && actorUserId.HasValue && actorUserId.Value != Guid.Empty)
        {
            task.OperatorId = actorUserId.Value.ToString("D");
        }

        if (setCompletedBy)
        {
            ev.CompletedBy = YardEventMetadataHelper.ResolveCompletedBy(ev, task);
        }
    }

    private static string FormatChangedBy(string? deviceId) =>
        string.IsNullOrWhiteSpace(deviceId) ? "hardware" : $"hardware:{deviceId.Trim()}";
}
