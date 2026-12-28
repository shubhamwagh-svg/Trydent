using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.YardOps.Infrastructure.Tasks;

/// <summary>
/// Periodically reconciles tasks in IN_REVIEW against delayed hardware DROP yard events
/// and completes them once a matching drop event has arrived.
/// </summary>
public sealed class ReviewTaskCompletionBackgroundService(
    IServiceScopeFactory scopes,
    IOptions<TaskReviewSyncOptions> options,
    ILogger<ReviewTaskCompletionBackgroundService> logger,
    ITaskEventNotifier? taskNotifier = null) : BackgroundService
{
    private const long AdvisoryLockKey = 74829103L;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("ReviewTaskCompletionBackgroundService is disabled by configuration.");
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(5, options.Value.IntervalSeconds));
        logger.LogInformation(
            "ReviewTaskCompletionBackgroundService started with {IntervalSeconds}s interval.",
            interval.TotalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await ReconcileOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Review task completion background reconciliation failed.");
            }
        }
    }

    public async Task<IReadOnlyList<TaskStatusNotificationDto>> ReconcileOnceAsync(CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<YardOpsDbContext>();
        var syncService = scope.ServiceProvider.GetRequiredService<ITaskYardEventSyncService>();

        IReadOnlyList<TaskStatusNotificationDto> notifications;

        if (db.Database.IsNpgsql())
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (!await TryAcquireAdvisoryLockAsync(db, tx, ct))
            {
                await tx.RollbackAsync(ct);
                return [];
            }

            notifications = await syncService.ReconcileReviewTasksAsync(ct);
            await tx.CommitAsync(ct);
        }
        else
        {
            notifications = await syncService.ReconcileReviewTasksAsync(ct);
        }

        if (notifications.Count > 0)
        {
            logger.LogInformation(
                "Reconciled {NotificationCount} task update(s) from delayed hardware DROP yard events.",
                notifications.Count);

            if (taskNotifier is not null)
            {
                foreach (var notification in notifications)
                {
                    try
                    {
                        await taskNotifier.NotifyTaskStatusChangedAsync(notification, ct);
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(
                            ex,
                            "Failed to publish real-time task status notification for Task {TaskId} ({Status}).",
                            notification.TaskId,
                            notification.Status);
                    }
                }
            }
        }

        return notifications;
    }

    private static async Task<bool> TryAcquireAdvisoryLockAsync(
        YardOpsDbContext db,
        IDbContextTransaction tx,
        CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open)
        {
            await conn.OpenAsync(ct);
        }

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx.GetDbTransaction();
        cmd.CommandText = $"SELECT pg_try_advisory_xact_lock({AdvisoryLockKey})";
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is true;
    }
}
