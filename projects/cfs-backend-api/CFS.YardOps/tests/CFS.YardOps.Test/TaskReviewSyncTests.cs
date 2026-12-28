using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Data;
using CFS.YardOps.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class TaskReviewSyncTests
{
    private const string ConnectionString =
        "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    private static YardOpsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        return new YardOpsDbContext(options);
    }

    private static YardTask BuildTask(
        Guid clientId,
        Guid siteId,
        string taskId,
        string containerNo,
        YardTaskStatus status,
        DateTimeOffset createdAt,
        string? groupId = null,
        string? dependsOnJson = null) => new()
    {
        Id = taskId,
        ClientId = clientId,
        SiteId = siteId,
        Type = TaskType.DROP,
        Priority = TaskPriority.HIGH,
        Status = status,
        ContainerNo = containerNo,
        Source = "GATE",
        Destination = "B-10-A-G",
        OperatorId = "OP-REV-01",
        OperatorName = "Review Operator",
        Sla = SlaState.ON_TRACK,
        CreatedAt = createdAt,
        CreatedBy = "test-user",
        UpdatedAt = createdAt,
        GroupId = groupId,
        DependsOnJson = dependsOnJson,
        Steps =
        [
            new YardTaskStep { TaskId = taskId, No = 1, Label = "Pick up container at GATE", State = StepState.IN_PROGRESS },
            new YardTaskStep { TaskId = taskId, No = 2, Label = "Move to destination B-10-A-G", State = StepState.PENDING },
            new YardTaskStep { TaskId = taskId, No = 3, Label = "Drop and confirm", State = StepState.PENDING }
        ]
    };

    private static YardEvent BuildDropEvent(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string spotName,
        DateTimeOffset timestamp,
        string? linkedTaskId = null) => new()
    {
        Id = Guid.NewGuid(),
        ClientId = clientId,
        SiteId = siteId,
        SourceEventId = $"REV-{Guid.NewGuid():N}"[..20],
        VisitId = "VISIT-" + Guid.NewGuid().ToString("N")[..6],
        EventType = "STACKER_DROP",
        EventStatus = YardEventStatus.Drop,
        DeviceId = "EDGE-STACKER-REV",
        CapturedAt = timestamp,
        EventTimestamp = timestamp,
        ContainerNumber = containerNo,
        ContainerConfidence = 0.99,
        ContainerSize = ContainerSize.Ft20,
        GpsPoint = new Point(73.0468, 18.9037) { SRID = 4326 },
        ParkingSpotName = spotName,
        TaskId = linkedTaskId,
        CreatedAt = timestamp
    };

    private static async Task CleanupAsync(YardOpsDbContext db, IEnumerable<string> taskIds, IEnumerable<Guid>? eventIds = null)
    {
        var ids = taskIds.ToList();
        var audits = await db.AuditLogs.Where(x => x.TaskId != null && ids.Contains(x.TaskId)).ToListAsync();
        if (audits.Count > 0) db.AuditLogs.RemoveRange(audits);

        if (eventIds is not null)
        {
            var eids = eventIds.ToList();
            var events = await db.YardEvents.Where(x => eids.Contains(x.Id)).ToListAsync();
            if (events.Count > 0) db.YardEvents.RemoveRange(events);
        }

        var tasks = await db.Tasks.Include(x => x.Steps).Where(x => ids.Contains(x.Id)).ToListAsync();
        if (tasks.Count > 0) db.Tasks.RemoveRange(tasks);

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task UpdateStatusAsync_ToInReview_UpdatesStepsHistoryAndEmitsNotification()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var taskId = $"TST-REV-{Random.Shared.Next(100000, 999999)}";
        var containerNo = "REVS" + Random.Shared.Next(1000000, 9999999);

        var task = BuildTask(clientId, siteId, taskId, containerNo, YardTaskStatus.IN_PROGRESS, now.AddMinutes(-2));
        await db.Tasks.AddAsync(task);
        await db.SaveChangesAsync();

        try
        {
            var notifier = new CapturingTaskEventNotifier();
            var service = new TaskService(db, notifier, NullLogger<TaskService>.Instance, new TaskYardEventSyncService(db));

            var dto = await service.UpdateStatusAsync(
                clientId,
                siteId,
                taskId,
                "op-user",
                YardTaskStatus.IN_REVIEW,
                operatorId: null,
                CancellationToken.None);

            Assert.Equal("IN_REVIEW", dto.Status);

            var reloaded = await db.Tasks.AsNoTracking().Include(x => x.Steps).FirstAsync(x => x.Id == taskId);
            Assert.Equal(YardTaskStatus.IN_REVIEW, reloaded.Status);
            Assert.Null(reloaded.CompletedAt);
            Assert.Equal(StepState.COMPLETED, reloaded.Steps.Single(s => s.No == 1).State);
            Assert.Equal(StepState.COMPLETED, reloaded.Steps.Single(s => s.No == 2).State);
            Assert.Equal(StepState.IN_PROGRESS, reloaded.Steps.Single(s => s.No == 3).State);

            var notification = Assert.Single(notifier.Notifications);
            Assert.Equal("IN_REVIEW", notification.Status);
            Assert.Equal("IN_PROGRESS", notification.PreviousStatus);
            Assert.Equal("API_STATUS", notification.Trigger);
        }
        finally
        {
            await CleanupAsync(db, [taskId]);
        }
    }

    [Fact]
    public async Task SyncOnDropEventAsync_WhenTaskIsInReview_CompletesReviewTaskFirst()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var containerNo = "REVP" + Random.Shared.Next(1000000, 9999999);
        var assignedId = $"TST-ASG-{Random.Shared.Next(100000, 999999)}";
        var reviewId = $"TST-REV-{Random.Shared.Next(100000, 999999)}";

        var assignedTask = BuildTask(clientId, siteId, assignedId, containerNo, YardTaskStatus.ASSIGNED, now.AddMinutes(-1));
        var reviewTask = BuildTask(clientId, siteId, reviewId, containerNo, YardTaskStatus.IN_REVIEW, now.AddMinutes(-5));
        var dropEvent = BuildDropEvent(clientId, siteId, containerNo, "B-12-C-1", now);

        await db.Tasks.AddRangeAsync(assignedTask, reviewTask);
        await db.YardEvents.AddAsync(dropEvent);
        await db.SaveChangesAsync();

        try
        {
            var sync = new TaskYardEventSyncService(db);
            var notifications = await sync.SyncOnDropEventAsync(dropEvent, "B-12-C-1", CancellationToken.None);
            await db.SaveChangesAsync();

            var n = Assert.Single(notifications);
            Assert.Equal(reviewId, n.TaskId);
            Assert.Equal("COMPLETED", n.Status);
            Assert.Equal("IN_REVIEW", n.PreviousStatus);

            var reloadedReview = await db.Tasks.AsNoTracking().FirstAsync(x => x.Id == reviewId);
            var reloadedAssigned = await db.Tasks.AsNoTracking().FirstAsync(x => x.Id == assignedId);
            Assert.Equal(YardTaskStatus.COMPLETED, reloadedReview.Status);
            Assert.Equal("B-12-C-1", reloadedReview.Destination);
            Assert.Equal(YardTaskStatus.ASSIGNED, reloadedAssigned.Status);
        }
        finally
        {
            await CleanupAsync(db, [assignedId, reviewId], [dropEvent.Id]);
        }
    }

    [Fact]
    public async Task BackgroundService_ReconcileOnceAsync_CompletesReviewTaskAndUnlocksCascadingTask()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var groupId = "GRP-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var containerNo = "REVB" + Random.Shared.Next(1000000, 9999999);
        var reviewId = $"TST-REV-{Random.Shared.Next(100000, 999999)}";
        var waitingId = $"TST-WAIT-{Random.Shared.Next(100000, 999999)}";

        var reviewTask = BuildTask(clientId, siteId, reviewId, containerNo, YardTaskStatus.IN_REVIEW, now.AddMinutes(-4), groupId: groupId);
        var waitingTask = BuildTask(clientId, siteId, waitingId, "WAIT" + Random.Shared.Next(1000000, 9999999), YardTaskStatus.WAITING, now.AddMinutes(-4), groupId: groupId, dependsOnJson: $"[\"{reviewId}\"]");
        var delayedDrop = BuildDropEvent(clientId, siteId, containerNo, "UNKNOWN", now.AddMinutes(-1));

        await db.Tasks.AddRangeAsync(reviewTask, waitingTask);
        await db.YardEvents.AddAsync(delayedDrop);
        await db.SaveChangesAsync();

        try
        {
            var notifier = new CapturingTaskEventNotifier();
            var services = new ServiceCollection();
            services.AddDbContext<YardOpsDbContext>(o => o.UseNpgsql(ConnectionString, n => n.UseNetTopologySuite()));
            services.AddScoped<IYardOpsDbContext>(sp => sp.GetRequiredService<YardOpsDbContext>());
            services.AddScoped<ITaskYardEventSyncService, TaskYardEventSyncService>();
            await using var provider = services.BuildServiceProvider();

            var worker = new ReviewTaskCompletionBackgroundService(
                provider.GetRequiredService<IServiceScopeFactory>(),
                Options.Create(new TaskReviewSyncOptions { Enabled = true, IntervalSeconds = 30 }),
                NullLogger<ReviewTaskCompletionBackgroundService>.Instance,
                notifier);

            var notifications = await worker.ReconcileOnceAsync(CancellationToken.None);

            Assert.Equal(2, notifications.Count);
            Assert.Contains(notifier.Notifications, n => n.TaskId == reviewId && n.Status == "COMPLETED" && n.PreviousStatus == "IN_REVIEW");
            Assert.Contains(notifier.Notifications, n => n.TaskId == waitingId && n.Status == "UNASSIGNED" && n.Trigger == "CASCADE_UNLOCK");

            var completedTask = await db.Tasks.AsNoTracking().Include(x => x.Steps).FirstAsync(x => x.Id == reviewId);
            var unlockedTask = await db.Tasks.AsNoTracking().FirstAsync(x => x.Id == waitingId);
            var linkedEvent = await db.YardEvents.AsNoTracking().FirstAsync(x => x.Id == delayedDrop.Id);

            Assert.Equal(YardTaskStatus.COMPLETED, completedTask.Status);
            Assert.Equal("UNKNOWN", completedTask.Destination);
            Assert.NotNull(completedTask.CompletedAt);
            Assert.All(completedTask.Steps, s => Assert.Equal(StepState.COMPLETED, s.State));
            Assert.Equal(YardTaskStatus.UNASSIGNED, unlockedTask.Status);
            Assert.Equal(reviewId, linkedEvent.TaskId);
        }
        finally
        {
            await CleanupAsync(db, [reviewId, waitingId], [delayedDrop.Id]);
        }
    }

    [Fact]
    public async Task ReconcileReviewTasksAsync_IgnoresStaleAndAlreadyLinkedDropEvents()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var containerNo = "REVI" + Random.Shared.Next(1000000, 9999999);
        var reviewId = $"TST-REV-{Random.Shared.Next(100000, 999999)}";
        var priorTaskId = $"TST-OLD-{Random.Shared.Next(100000, 999999)}";

        var priorTask = BuildTask(clientId, siteId, priorTaskId, containerNo, YardTaskStatus.COMPLETED, now.AddHours(-2));
        var reviewTask = BuildTask(clientId, siteId, reviewId, containerNo, YardTaskStatus.IN_REVIEW, now.AddMinutes(-2));
        var staleDrop = BuildDropEvent(clientId, siteId, containerNo, "A-1-A-G", now.AddMinutes(-20));
        var alreadyLinkedDrop = BuildDropEvent(clientId, siteId, containerNo, "A-1-A-1", now.AddMinutes(-1), linkedTaskId: priorTaskId);

        await db.Tasks.AddRangeAsync(priorTask, reviewTask);
        await db.YardEvents.AddRangeAsync(staleDrop, alreadyLinkedDrop);
        await db.SaveChangesAsync();

        try
        {
            var sync = new TaskYardEventSyncService(db);
            var notifications = await sync.ReconcileReviewTasksAsync(CancellationToken.None);

            Assert.Empty(notifications);
            var reloaded = await db.Tasks.AsNoTracking().FirstAsync(x => x.Id == reviewId);
            Assert.Equal(YardTaskStatus.IN_REVIEW, reloaded.Status);
        }
        finally
        {
            await CleanupAsync(db, [priorTaskId, reviewId], [staleDrop.Id, alreadyLinkedDrop.Id]);
        }
    }

    [Fact]
    public async Task CompleteTaskAsync_WhenInReview_AllowsManualOverrideCompletion()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var taskId = $"TST-REV-{Random.Shared.Next(100000, 999999)}";
        var containerNo = "REVM" + Random.Shared.Next(1000000, 9999999);

        var task = BuildTask(clientId, siteId, taskId, containerNo, YardTaskStatus.IN_REVIEW, now.AddMinutes(-3));
        await db.Tasks.AddAsync(task);
        await db.SaveChangesAsync();

        try
        {
            var notifier = new CapturingTaskEventNotifier();
            var service = new TaskService(db, notifier, NullLogger<TaskService>.Instance, new TaskYardEventSyncService(db));

            var dto = await service.CompleteTaskAsync(clientId, siteId, taskId, "admin-user", stepNo: null, CancellationToken.None);

            Assert.Equal("COMPLETED", dto.Status);
            var reloaded = await db.Tasks.AsNoTracking().Include(x => x.Steps).FirstAsync(x => x.Id == taskId);
            Assert.Equal(YardTaskStatus.COMPLETED, reloaded.Status);
            Assert.All(reloaded.Steps, s => Assert.Equal(StepState.COMPLETED, s.State));

            var n = Assert.Single(notifier.Notifications);
            Assert.Equal("COMPLETED", n.Status);
            Assert.Equal("IN_REVIEW", n.PreviousStatus);
            Assert.Equal("API_COMPLETE", n.Trigger);
        }
        finally
        {
            await CleanupAsync(db, [taskId]);
        }
    }

    private sealed class CapturingTaskEventNotifier : ITaskEventNotifier
    {
        public List<TaskStatusNotificationDto> Notifications { get; } = [];

        public Task NotifyTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default)
        {
            Notifications.Add(notification);
            return Task.CompletedTask;
        }

        public Task NotifyYardEventCreatedAsync(YardEventCreatedNotificationDto notification, CancellationToken ct = default)
            => Task.CompletedTask;
    }
}
