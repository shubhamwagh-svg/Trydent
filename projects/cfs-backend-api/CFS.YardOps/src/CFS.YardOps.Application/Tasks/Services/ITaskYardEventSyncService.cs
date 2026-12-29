using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Application.Tasks.Services;

/// <summary>
/// Synchronizes yard tasks with hardware DROP yard events across event ingestion,
/// event updates, and operator task-start transitions.
/// </summary>
public interface ITaskYardEventSyncService
{
    Task<IReadOnlyList<TaskStatusNotificationDto>> SyncOnDropEventAsync(
        YardEvent ev,
        string finalDropLocation,
        CancellationToken ct = default);

    Task<IReadOnlyList<TaskStatusNotificationDto>> SyncOnTaskStartedAsync(
        YardTask task,
        YardTaskStatus previousStatusBeforeStart,
        CancellationToken ct = default);

    Task<IReadOnlyList<TaskStatusNotificationDto>> SyncOnPickEventAsync(
        YardEvent ev,
        CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TaskStatusNotificationDto>>([]);

    Task<IReadOnlyList<TaskStatusNotificationDto>> ReconcileReviewTasksAsync(
        CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TaskStatusNotificationDto>>([]);
}
