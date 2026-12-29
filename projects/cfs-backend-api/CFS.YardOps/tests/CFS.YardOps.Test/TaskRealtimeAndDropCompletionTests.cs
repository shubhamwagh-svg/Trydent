using CFS.YardOps.Api.Hubs;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Data;
using CFS.YardOps.Infrastructure.Messaging;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class TaskRealtimeAndDropCompletionTests
{
    private const string ConnectionString = "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    private static int _schemaEnsured;

    private static YardOpsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        var db = new YardOpsDbContext(options);
        if (Interlocked.Exchange(ref _schemaEnsured, 1) == 0)
        {
            db.Database.ExecuteSqlRaw(@"
                ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS task_id VARCHAR(50);
                CREATE INDEX IF NOT EXISTS ix_yard_events_task_id ON public.yard_events(task_id);");
        }
        return db;
    }

    [Fact]
    public async Task CreateYardEvent_HardwareDrop_CompletesInProgressTaskAndOverwritesDestination()
    {
        await using var db = CreateDbContext();
        var spot = await db.ParkingSpots
            .FirstOrDefaultAsync(x => x.IsActive && x.StackNumber % 2 == 1 && !db.PlacementCells.Any(pc => pc.ParkingSpotId == x.Id && pc.ReleasedAt == null));

        if (spot is null) return;

        var testContainer = "RTDP" + Random.Shared.Next(1000000, 9999999);
        var taskId = $"TST-DROP-{Random.Shared.Next(100000, 999999)}";
        var operatorId = "OP-TEST-01";
        var initialDest = "Z-99-Z-G";
        var now = DateTimeOffset.UtcNow;

        var task = new YardTask
        {
            Id = taskId,
            ClientId = spot.ClientId,
            SiteId = spot.SiteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.HIGH,
            Status = YardTaskStatus.IN_PROGRESS,
            ContainerNo = testContainer,
            Source = "GATE",
            Destination = initialDest,
            OperatorId = operatorId,
            OperatorName = "Test Operator",
            Sla = SlaState.ON_TRACK,
            CreatedAt = now.AddMinutes(-5),
            CreatedBy = "test-user",
            UpdatedAt = now.AddMinutes(-1),
            Steps =
            [
                new YardTaskStep { TaskId = taskId, No = 1, Label = "Pick up container at GATE", State = StepState.COMPLETED, CompletedAt = now.AddMinutes(-2) },
                new YardTaskStep { TaskId = taskId, No = 2, Label = $"Move to destination {initialDest}", State = StepState.IN_PROGRESS },
                new YardTaskStep { TaskId = taskId, No = 3, Label = "Drop and confirm", State = StepState.PENDING }
            ]
        };
        await db.Tasks.AddAsync(task);
        await db.SaveChangesAsync();

        var capturingNotifier = new CapturingTaskEventNotifier();
        var handler = new CreateYardEventHandler(
            db,
            new FakeRequestContextAccessor(spot.ClientId, spot.SiteId, Guid.NewGuid()),
            new FakeImageStorage(),
            taskNotifier: capturingNotifier);

        var tDrop = DateTimeOffset.UtcNow;
        var dropCommand = new CreateYardEventCommand(
            VisitId: "VISIT-RT-" + testContainer,
            EventType: "STACKER_DROP",
            DeviceId: "EDGE-STACKER-RT",
            CapturedAt: tDrop,
            Container: new ContainerInput(testContainer, 0.98, "20FT"),
            Event: new EventInput("DROP", tDrop),
            Gps: new GpsInput(spot.Boundary.Centroid.Y, spot.Boundary.Centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, tDrop),
            Sensor: null,
            Images: [],
            Sensors: null,
            Tier: "1");

        try
        {
            var expectedFinalSpot = $"{spot.Bay}-{spot.StackNumber}-{spot.RowCode}-1";

            var result = await handler.Handle(dropCommand, CancellationToken.None);
            Assert.Equal(expectedFinalSpot, result.ParkingSpot);

            db.ChangeTracker.Clear();
            var updatedTask = await db.Tasks.Include(x => x.Steps).AsNoTracking().FirstAsync(x => x.Id == taskId);

            Assert.Equal(YardTaskStatus.COMPLETED, updatedTask.Status);
            Assert.Equal(expectedFinalSpot, updatedTask.Destination);
            Assert.NotNull(updatedTask.CompletedAt);
            Assert.All(updatedTask.Steps, s =>
            {
                Assert.Equal(StepState.COMPLETED, s.State);
                Assert.NotNull(s.CompletedAt);
            });
            Assert.Contains(expectedFinalSpot, updatedTask.Steps.First(s => s.No == 2).Label);

            var notification = Assert.Single(capturingNotifier.Notifications);
            Assert.Equal(taskId, notification.TaskId);
            Assert.Equal("COMPLETED", notification.Status);
            Assert.Equal("IN_PROGRESS", notification.PreviousStatus);
            Assert.Equal(expectedFinalSpot, notification.Destination);
            Assert.Equal(initialDest, notification.PreviousDestination);
            Assert.Equal(operatorId, notification.OperatorId);
            Assert.Equal("HARDWARE_DROP", notification.Trigger);
            Assert.Equal(result.EventId, notification.YardEventId);

            var syncedEvent = await db.YardEvents.AsNoTracking().FirstAsync(x => x.Id == result.EventId);
            Assert.Equal(taskId, syncedEvent.TaskId);

            // Idempotent duplicate DROP should not emit a second notification
            await handler.Handle(dropCommand, CancellationToken.None);
            Assert.Single(capturingNotifier.Notifications);
        }
        finally
        {
            db.ChangeTracker.Clear();
            var placements = await db.ContainerPlacements.Include(x => x.Cells).Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);
            var audits = await db.AuditLogs.Where(x => x.TaskId == taskId).ToListAsync();
            db.AuditLogs.RemoveRange(audits);
            var tasks = await db.Tasks.Include(x => x.Steps).Where(x => x.Id == taskId).ToListAsync();
            db.Tasks.RemoveRange(tasks);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task CreateYardEvent_HardwareDrop_CompletesAssignedTaskAndOverwritesDestination()
    {
        await using var db = CreateDbContext();
        var spot = await db.ParkingSpots
            .FirstOrDefaultAsync(x => x.IsActive && x.StackNumber % 2 == 1 && !db.PlacementCells.Any(pc => pc.ParkingSpotId == x.Id && pc.ReleasedAt == null));

        if (spot is null) return;

        var testContainer = "RTAS" + Random.Shared.Next(1000000, 9999999);
        var taskId = $"TST-ASSN-{Random.Shared.Next(100000, 999999)}";
        var initialDest = "Z-97-Z-G";
        var now = DateTimeOffset.UtcNow;

        var task = new YardTask
        {
            Id = taskId,
            ClientId = spot.ClientId,
            SiteId = spot.SiteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.ASSIGNED,
            ContainerNo = testContainer,
            Source = "GATE",
            Destination = initialDest,
            OperatorId = "OP-TEST-02",
            Sla = SlaState.ON_TRACK,
            CreatedAt = now,
            CreatedBy = "test-user",
            UpdatedAt = now,
            Steps =
            [
                new YardTaskStep { TaskId = taskId, No = 1, Label = "Pick up container at GATE", State = StepState.PENDING },
                new YardTaskStep { TaskId = taskId, No = 2, Label = $"Move to destination {initialDest}", State = StepState.PENDING },
                new YardTaskStep { TaskId = taskId, No = 3, Label = "Drop and confirm", State = StepState.PENDING }
            ]
        };
        await db.Tasks.AddAsync(task);
        await db.SaveChangesAsync();

        var capturingNotifier = new CapturingTaskEventNotifier();
        var handler = new CreateYardEventHandler(
            db,
            new FakeRequestContextAccessor(spot.ClientId, spot.SiteId, Guid.NewGuid()),
            new FakeImageStorage(),
            taskNotifier: capturingNotifier);

        var tDrop = DateTimeOffset.UtcNow;
        var dropCommand = new CreateYardEventCommand(
            VisitId: "VISIT-AS-" + testContainer,
            EventType: "STACKER_DROP",
            DeviceId: "EDGE-STACKER-RT",
            CapturedAt: tDrop,
            Container: new ContainerInput(testContainer, 0.98, "20FT"),
            Event: new EventInput("DROP", tDrop),
            Gps: new GpsInput(spot.Boundary.Centroid.Y, spot.Boundary.Centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, tDrop),
            Sensor: null,
            Images: [],
            Sensors: null,
            Tier: "G");

        try
        {
            var expectedFinalSpot = $"{spot.Bay}-{spot.StackNumber}-{spot.RowCode}-G";
            var res = await handler.Handle(dropCommand, CancellationToken.None);

            db.ChangeTracker.Clear();
            var fetched = await db.Tasks.Include(x => x.Steps).AsNoTracking().FirstAsync(x => x.Id == taskId);
            Assert.Equal(YardTaskStatus.COMPLETED, fetched.Status);
            Assert.Equal(expectedFinalSpot, fetched.Destination);
            Assert.All(fetched.Steps, s => Assert.Equal(StepState.COMPLETED, s.State));

            var syncedEvent = await db.YardEvents.AsNoTracking().FirstAsync(x => x.Id == res.EventId);
            Assert.Equal(taskId, syncedEvent.TaskId);

            var notification = Assert.Single(capturingNotifier.Notifications);
            Assert.Equal("COMPLETED", notification.Status);
            Assert.Equal("ASSIGNED", notification.PreviousStatus);
            Assert.Equal(expectedFinalSpot, notification.Destination);
            Assert.Equal(initialDest, notification.PreviousDestination);
        }
        finally
        {
            db.ChangeTracker.Clear();
            var placements = await db.ContainerPlacements.Include(x => x.Cells).Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);
            var audits = await db.AuditLogs.Where(x => x.TaskId == taskId).ToListAsync();
            db.AuditLogs.RemoveRange(audits);
            var tasks = await db.Tasks.Include(x => x.Steps).Where(x => x.Id == taskId).ToListAsync();
            db.Tasks.RemoveRange(tasks);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task CreateYardEvent_HardwarePick_DoesNotChangeInProgressTaskStatus()
    {
        await using var db = CreateDbContext();
        var spot = await db.ParkingSpots
            .FirstOrDefaultAsync(x => x.IsActive && x.StackNumber % 2 == 1 && !db.PlacementCells.Any(pc => pc.ParkingSpotId == x.Id && pc.ReleasedAt == null));

        if (spot is null) return;

        var testContainer = "RTPK" + Random.Shared.Next(1000000, 9999999);
        var taskId = $"TST-PICK-{Random.Shared.Next(100000, 999999)}";
        var initialDest = "Z-97-Z-G";
        var now = DateTimeOffset.UtcNow;

        var placement = new ContainerPlacement
        {
            ClientId = spot.ClientId,
            SiteId = spot.SiteId,
            ParkingSpotId = spot.Id,
            ParkingSpotName = spot.Name,
            ContainerNumber = testContainer,
            Size = ContainerSize.Ft20,
            Bay = spot.Bay,
            LogicalStackNumber = spot.StackNumber,
            RowCode = spot.RowCode,
            Tier = 1,
            ParkingLocation = $"{spot.Bay}-{spot.StackNumber}-{spot.RowCode}-G",
            Position = spot.StackNumber.ToString(),
            PlacementPoint = spot.Boundary.Centroid,
            PlacedAt = now.AddMinutes(-10),
            Cells = [new PlacementCell { ParkingSpotId = spot.Id, Tier = 1, OccupiedAt = now.AddMinutes(-10) }]
        };
        await db.ContainerPlacements.AddAsync(placement);

        await db.Tasks.AddAsync(new YardTask
        {
            Id = taskId,
            ClientId = spot.ClientId,
            SiteId = spot.SiteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.IN_PROGRESS,
            ContainerNo = testContainer,
            Source = "GATE",
            Destination = initialDest,
            OperatorId = "OP-TEST-03",
            Sla = SlaState.ON_TRACK,
            CreatedAt = now,
            CreatedBy = "test-user",
            UpdatedAt = now
        });
        await db.SaveChangesAsync();

        var capturingNotifier = new CapturingTaskEventNotifier();
        var handler = new CreateYardEventHandler(
            db,
            new FakeRequestContextAccessor(spot.ClientId, spot.SiteId, Guid.NewGuid()),
            new FakeImageStorage(),
            taskNotifier: capturingNotifier);

        var tPick = DateTimeOffset.UtcNow;
        var pickCommand = new CreateYardEventCommand(
            VisitId: "VISIT-PK-" + testContainer,
            EventType: "STACKER_PICK",
            DeviceId: "EDGE-STACKER-RT",
            CapturedAt: tPick,
            Container: new ContainerInput(testContainer, 0.98, "20FT"),
            Event: new EventInput("PICK", tPick),
            Gps: new GpsInput(spot.Boundary.Centroid.Y, spot.Boundary.Centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, tPick),
            Sensor: null,
            Images: [],
            Sensors: null,
            Tier: "G");

        try
        {
            await handler.Handle(pickCommand, CancellationToken.None);

            db.ChangeTracker.Clear();
            var fetched = await db.Tasks.AsNoTracking().FirstAsync(x => x.Id == taskId);
            Assert.Equal(YardTaskStatus.IN_PROGRESS, fetched.Status);
            Assert.Equal(initialDest, fetched.Destination);
            Assert.Empty(capturingNotifier.Notifications);
        }
        finally
        {
            db.ChangeTracker.Clear();
            var placements = await db.ContainerPlacements.Include(x => x.Cells).Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);
            var tasks = await db.Tasks.Where(x => x.Id == taskId).ToListAsync();
            db.Tasks.RemoveRange(tasks);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task TaskService_UpdateStatusToInProgress_ReconcilesWithEarlierDropAndIgnoresStaleDrop()
    {
        await using var db = CreateDbContext();
        var spots = await db.ParkingSpots
            .Where(x => x.IsActive && x.StackNumber % 2 == 1 && !db.PlacementCells.Any(pc => pc.ParkingSpotId == x.Id && pc.ReleasedAt == null))
            .Take(2)
            .ToListAsync();

        if (spots.Count == 0) return;

        var spot = spots[0];
        var testContainerFresh = "RTFR" + Random.Shared.Next(1000000, 9999999);
        var testContainerStale = "RTST" + Random.Shared.Next(1000000, 9999999);
        var freshTaskId = $"TST-FRSH-{Random.Shared.Next(100000, 999999)}";
        var staleTaskId = $"TST-STAL-{Random.Shared.Next(100000, 999999)}";
        var now = DateTimeOffset.UtcNow;

        // 1. Fresh UNASSIGNED task created right before hardware DROP arrives
        await db.Tasks.AddRangeAsync(
            new YardTask
            {
                Id = freshTaskId,
                ClientId = spot.ClientId,
                SiteId = spot.SiteId,
                Type = TaskType.DROP,
                Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.UNASSIGNED,
                ContainerNo = testContainerFresh,
                Source = "GATE",
                Destination = "Z-90-Z-G",
                Sla = SlaState.ON_TRACK,
                CreatedAt = now.AddMinutes(-2),
                CreatedBy = "test-user",
                UpdatedAt = now.AddMinutes(-2),
                Steps =
                [
                    new YardTaskStep { TaskId = freshTaskId, No = 1, Label = "Pick up container at GATE", State = StepState.PENDING },
                    new YardTaskStep { TaskId = freshTaskId, No = 2, Label = "Move to destination Z-90-Z-G", State = StepState.PENDING },
                    new YardTaskStep { TaskId = freshTaskId, No = 3, Label = "Drop and confirm", State = StepState.PENDING }
                ]
            },
            new YardTask
            {
                Id = staleTaskId,
                ClientId = spot.ClientId,
                SiteId = spot.SiteId,
                Type = TaskType.DROP,
                Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.UNASSIGNED,
                ContainerNo = testContainerStale,
                Source = "GATE",
                Destination = "Z-91-Z-G",
                Sla = SlaState.ON_TRACK,
                CreatedAt = now,
                CreatedBy = "test-user",
                UpdatedAt = now
            });
        await db.SaveChangesAsync();

        var freshDropSpot = $"{spot.Bay}-{spot.StackNumber}-{spot.RowCode}-2";
        var freshEvent = new YardEvent
        {
            ClientId = spot.ClientId,
            SiteId = spot.SiteId,
            SourceEventId = "SRC-FR-" + testContainerFresh,
            VisitId = "VISIT-FR",
            EventType = "STACKER_DROP",
            EventStatus = YardEventStatus.Drop,
            DeviceId = "EDGE-STACKER-09",
            CapturedAt = now.AddMinutes(-1),
            EventTimestamp = now.AddMinutes(-1),
            ContainerNumber = testContainerFresh,
            ContainerConfidence = 0.99,
            ContainerSize = ContainerSize.Ft20,
            GpsPoint = spot.Boundary.Centroid,
            ParkingSpotId = spot.Id,
            ParkingSpotName = freshDropSpot,
            Tier = "2"
        };

        var staleEvent = new YardEvent
        {
            ClientId = spot.ClientId,
            SiteId = spot.SiteId,
            SourceEventId = "SRC-ST-" + testContainerStale,
            VisitId = "VISIT-ST",
            EventType = "STACKER_DROP",
            EventStatus = YardEventStatus.Drop,
            DeviceId = "EDGE-STACKER-09",
            CapturedAt = now.AddHours(-2),
            EventTimestamp = now.AddHours(-2),
            ContainerNumber = testContainerStale,
            ContainerConfidence = 0.99,
            ContainerSize = ContainerSize.Ft20,
            GpsPoint = spot.Boundary.Centroid,
            ParkingSpotId = spot.Id,
            ParkingSpotName = freshDropSpot,
            Tier = "2"
        };
        await db.YardEvents.AddRangeAsync(freshEvent, staleEvent);
        await db.SaveChangesAsync();

        var notifier = new CapturingTaskEventNotifier();
        var svc = new TaskService(db, notifier);

        try
        {
            // Operator starts the fresh task AFTER hardware DROP already ran -> immediately completes with DROP spot
            var freshDto = await svc.UpdateStatusAsync(spot.ClientId, spot.SiteId, freshTaskId, "op-user", YardTaskStatus.IN_PROGRESS, "OP-44", CancellationToken.None);
            Assert.Equal("COMPLETED", freshDto.Status);
            Assert.Equal(freshDropSpot, freshDto.Destination);

            var claimedEvent = await db.YardEvents.AsNoTracking().FirstAsync(x => x.Id == freshEvent.Id);
            Assert.Equal(freshTaskId, claimedEvent.TaskId);

            // Operator starts the stale-drop task -> old DROP from 2 hours before task creation is ignored
            var staleDto = await svc.UpdateStatusAsync(spot.ClientId, spot.SiteId, staleTaskId, "op-user", YardTaskStatus.IN_PROGRESS, "OP-44", CancellationToken.None);
            Assert.Equal("IN_PROGRESS", staleDto.Status);
            Assert.Equal("Z-91-Z-G", staleDto.Destination);

            Assert.Equal(2, notifier.Notifications.Count);
            Assert.Equal("HARDWARE_DROP", notifier.Notifications[0].Trigger);
            Assert.Equal("COMPLETED", notifier.Notifications[0].Status);
            Assert.Equal("API_STATUS", notifier.Notifications[1].Trigger);
            Assert.Equal("IN_PROGRESS", notifier.Notifications[1].Status);
        }
        finally
        {
            db.ChangeTracker.Clear();
            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainerFresh || x.ContainerNumber == testContainerStale).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var audits = await db.AuditLogs.Where(x => x.TaskId == freshTaskId || x.TaskId == staleTaskId).ToListAsync();
            db.AuditLogs.RemoveRange(audits);
            var tasks = await db.Tasks.Include(x => x.Steps).Where(x => x.Id == freshTaskId || x.Id == staleTaskId).ToListAsync();
            db.Tasks.RemoveRange(tasks);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task UpdateYardEvent_GpsCorrection_SyncsLinkedTaskDestination()
    {
        await using var db = CreateDbContext();
        var spots = await db.ParkingSpots
            .Where(x => x.IsActive && x.StackNumber % 2 == 1 && !db.PlacementCells.Any(pc => pc.ParkingSpotId == x.Id && pc.ReleasedAt == null))
            .Take(2)
            .ToListAsync();

        if (spots.Count < 2) return;

        var spot1 = spots[0];
        var spot2 = spots[1];
        var testContainer = "RTUP" + Random.Shared.Next(1000000, 9999999);
        var taskId = $"TST-UPD-{Random.Shared.Next(100000, 999999)}";
        var now = DateTimeOffset.UtcNow;

        await db.Tasks.AddAsync(new YardTask
        {
            Id = taskId,
            ClientId = spot1.ClientId,
            SiteId = spot1.SiteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.IN_PROGRESS,
            ContainerNo = testContainer,
            Source = "GATE",
            Destination = "Z-95-Z-G",
            OperatorId = "OP-TEST-05",
            Sla = SlaState.ON_TRACK,
            CreatedAt = now,
            CreatedBy = "test-user",
            UpdatedAt = now,
            Steps =
            [
                new YardTaskStep { TaskId = taskId, No = 1, Label = "Pick up container at GATE", State = StepState.COMPLETED },
                new YardTaskStep { TaskId = taskId, No = 2, Label = "Move to destination Z-95-Z-G", State = StepState.IN_PROGRESS },
                new YardTaskStep { TaskId = taskId, No = 3, Label = "Drop and confirm", State = StepState.PENDING }
            ]
        });
        await db.SaveChangesAsync();

        var notifier = new CapturingTaskEventNotifier();
        var ctxAccessor = new FakeRequestContextAccessor(spot1.ClientId, spot1.SiteId, Guid.NewGuid());
        var storage = new FakeImageStorage();
        var createHandler = new CreateYardEventHandler(db, ctxAccessor, storage, taskNotifier: notifier);
        var updateHandler = new UpdateYardEventHandler(db, ctxAccessor, storage, taskNotifier: notifier);

        try
        {
            var tDrop = DateTimeOffset.UtcNow;
            var created = await createHandler.Handle(new CreateYardEventCommand(
                VisitId: "VISIT-UP-" + testContainer,
                EventType: "STACKER_DROP",
                DeviceId: "EDGE-STACKER-UP",
                CapturedAt: tDrop,
                Container: new ContainerInput(testContainer, 0.98, "20FT"),
                Event: new EventInput("DROP", tDrop),
                Gps: new GpsInput(spot1.Boundary.Centroid.Y, spot1.Boundary.Centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, tDrop),
                Sensor: null,
                Images: [],
                Sensors: null,
                Tier: "1"), CancellationToken.None);

            // Now update GPS coordinates on the same YardEvent to spot2
            await updateHandler.Handle(new UpdateYardEventCommand(
                Id: created.EventId,
                SourceEventId: null,
                VisitId: null,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: null,
                Gps: new GpsInput(spot2.Boundary.Centroid.Y, spot2.Boundary.Centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, tDrop.AddSeconds(5)),
                Sensor: null,
                Images: null), CancellationToken.None);

            var expectedSpot2 = $"{spot2.Bay}-{spot2.StackNumber}-{spot2.RowCode}-1";
            db.ChangeTracker.Clear();
            var updatedTask = await db.Tasks.Include(x => x.Steps).AsNoTracking().FirstAsync(x => x.Id == taskId);
            Assert.Equal(YardTaskStatus.COMPLETED, updatedTask.Status);
            Assert.Equal(expectedSpot2, updatedTask.Destination);
            Assert.Contains(expectedSpot2, updatedTask.Steps.First(s => s.No == 2).Label);

            Assert.Equal(2, notifier.Notifications.Count);
            Assert.Equal("HARDWARE_DROP", notifier.Notifications[0].Trigger);
            Assert.Equal("YARD_EVENT_UPDATED", notifier.Notifications[1].Trigger);
            Assert.Equal(expectedSpot2, notifier.Notifications[1].Destination);
        }
        finally
        {
            db.ChangeTracker.Clear();
            var placements = await db.ContainerPlacements.Include(x => x.Cells).Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);
            var audits = await db.AuditLogs.Where(x => x.TaskId == taskId).ToListAsync();
            db.AuditLogs.RemoveRange(audits);
            var tasks = await db.Tasks.Include(x => x.Steps).Where(x => x.Id == taskId).ToListAsync();
            db.Tasks.RemoveRange(tasks);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task TaskService_UpdateStatusAndComplete_EmitsNotificationsIncludingCascadeUnlock()
    {
        await using var db = CreateDbContext();
        var spot = await db.ParkingSpots.AsNoTracking().FirstOrDefaultAsync(x => x.IsActive);
        if (spot is null) return;

        var testContainer = "RTSV" + Random.Shared.Next(1000000, 9999999);
        var blockerId = $"TST-BLK-{Random.Shared.Next(100000, 999999)}";
        var waitingId = $"TST-WT-{Random.Shared.Next(100000, 999999)}";
        var groupId = "GRP-RT-" + Random.Shared.Next(1000, 9999);
        var now = DateTimeOffset.UtcNow;

        await db.Tasks.AddRangeAsync(
            new YardTask
            {
                Id = blockerId,
                ClientId = spot.ClientId,
                SiteId = spot.SiteId,
                Type = TaskType.REHANDLE,
                Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.UNASSIGNED,
                ContainerNo = testContainer,
                Source = "GATE",
                Destination = "TEMP-01",
                GroupId = groupId,
                Sla = SlaState.ON_TRACK,
                CreatedAt = now,
                CreatedBy = "test-user",
                UpdatedAt = now
            },
            new YardTask
            {
                Id = waitingId,
                ClientId = spot.ClientId,
                SiteId = spot.SiteId,
                Type = TaskType.DROP,
                Priority = TaskPriority.HIGH,
                Status = YardTaskStatus.WAITING,
                ContainerNo = testContainer + "B",
                Source = "GATE",
                Destination = "TEMP-02",
                GroupId = groupId,
                DependsOnJson = $"[\"{blockerId}\"]",
                Sla = SlaState.ON_TRACK,
                CreatedAt = now.AddSeconds(1),
                CreatedBy = "test-user",
                UpdatedAt = now.AddSeconds(1)
            });
        await db.SaveChangesAsync();

        var notifier = new CapturingTaskEventNotifier();
        var svc = new TaskService(db, notifier);

        try
        {
            await svc.UpdateStatusAsync(spot.ClientId, spot.SiteId, blockerId, "op-user", YardTaskStatus.IN_PROGRESS, "OP-99", CancellationToken.None);
            await svc.CompleteTaskAsync(spot.ClientId, spot.SiteId, blockerId, "op-user", null, CancellationToken.None);

            Assert.Equal(3, notifier.Notifications.Count);

            Assert.Equal(blockerId, notifier.Notifications[0].TaskId);
            Assert.Equal("IN_PROGRESS", notifier.Notifications[0].Status);
            Assert.Equal("UNASSIGNED", notifier.Notifications[0].PreviousStatus);
            Assert.Equal("API_STATUS", notifier.Notifications[0].Trigger);

            Assert.Equal(blockerId, notifier.Notifications[1].TaskId);
            Assert.Equal("COMPLETED", notifier.Notifications[1].Status);
            Assert.Equal("IN_PROGRESS", notifier.Notifications[1].PreviousStatus);
            Assert.Equal("API_COMPLETE", notifier.Notifications[1].Trigger);
            Assert.NotNull(notifier.Notifications[1].UnlockedTaskIds);
            Assert.Contains(waitingId, notifier.Notifications[1].UnlockedTaskIds!);

            Assert.Equal(waitingId, notifier.Notifications[2].TaskId);
            Assert.Equal("UNASSIGNED", notifier.Notifications[2].Status);
            Assert.Equal("WAITING", notifier.Notifications[2].PreviousStatus);
            Assert.Equal("CASCADE_UNLOCK", notifier.Notifications[2].Trigger);
        }
        finally
        {
            db.ChangeTracker.Clear();
            var audits = await db.AuditLogs.Where(x => x.TaskId == blockerId || x.TaskId == waitingId).ToListAsync();
            db.AuditLogs.RemoveRange(audits);
            var tasks = await db.Tasks.Where(x => x.Id == blockerId || x.Id == waitingId).ToListAsync();
            db.Tasks.RemoveRange(tasks);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task TaskService_CreateTaskAsync_EmitsRealtimeNotification()
    {
        await using var db = CreateDbContext();
        var spot = await db.ParkingSpots.AsNoTracking().FirstOrDefaultAsync(x => x.IsActive);
        if (spot is null) return;

        var testContainer = "RTCR" + Random.Shared.Next(1000000, 9999999);
        var notifier = new CapturingTaskEventNotifier();
        var svc = new TaskService(db, notifier);
        string? createdId = null;

        try
        {
            var (mainTask, _) = await svc.CreateTaskAsync(
                spot.ClientId,
                spot.SiteId,
                "gate-auto-user",
                TaskType.DROP,
                TaskPriority.HIGH,
                YardTaskStatus.UNASSIGNED,
                testContainer,
                destination: spot.Name,
                aiScore: null,
                overrideSlot: null,
                overrideReason: null,
                equipmentId: null,
                operatorId: null,
                due: null,
                notes: null,
                source: "GATE",
                CancellationToken.None,
                containerSize: "20FT");
            createdId = mainTask.Id;

            Assert.Single(notifier.Notifications);
            Assert.Equal(createdId, notifier.Notifications[0].TaskId);
            Assert.Equal(testContainer, notifier.Notifications[0].ContainerNo);
            Assert.Equal("UNASSIGNED", notifier.Notifications[0].Status);
            Assert.Equal("API_CREATE", notifier.Notifications[0].Trigger);
        }
        finally
        {
            if (createdId is not null)
            {
                db.ChangeTracker.Clear();
                var audits = await db.AuditLogs.Where(x => x.TaskId == createdId).ToListAsync();
                db.AuditLogs.RemoveRange(audits);
                var tasks = await db.Tasks.Where(x => x.Id == createdId).ToListAsync();
                db.Tasks.RemoveRange(tasks);
                await db.SaveChangesAsync();
            }
        }
    }

    [Fact]
    public async Task TaskService_GetTaskStatusAsync_ReturnsTaskStatusAndEnforcesTenantAndNotFound()
    {
        await using var db = CreateDbContext();
        var spot = await db.ParkingSpots.AsNoTracking().FirstOrDefaultAsync(x => x.IsActive);
        if (spot is null) return;

        var testContainer = "RTGS" + Random.Shared.Next(1000000, 9999999);
        var taskId = $"TST-STAT-{Random.Shared.Next(100000, 999999)}";
        var now = DateTimeOffset.UtcNow;

        await db.Tasks.AddAsync(new YardTask
        {
            Id = taskId,
            ClientId = spot.ClientId,
            SiteId = spot.SiteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.HIGH,
            Status = YardTaskStatus.IN_PROGRESS,
            ContainerNo = testContainer,
            Source = "GATE",
            Destination = "A-1-A-G",
            EquipmentId = "RS-07",
            OperatorId = "OP-88",
            OperatorName = "Operator 88",
            Sla = SlaState.ON_TRACK,
            CreatedAt = now,
            CreatedBy = "test-user",
            UpdatedAt = now
        });
        await db.SaveChangesAsync();

        var svc = new TaskService(db);

        try
        {
            var statusDto = await svc.GetTaskStatusAsync(spot.ClientId, spot.SiteId, taskId, CancellationToken.None);
            Assert.Equal(taskId, statusDto.Id);
            Assert.Equal("IN_PROGRESS", statusDto.Status);
            Assert.Equal("DROP", statusDto.Type);
            Assert.Equal("HIGH", statusDto.Priority);
            Assert.Equal(testContainer, statusDto.ContainerNo);
            Assert.Equal("GATE", statusDto.Source);
            Assert.Equal("A-1-A-G", statusDto.Destination);
            Assert.Equal("OP-88", statusDto.OperatorId);
            Assert.Equal("Operator 88", statusDto.OperatorName);
            Assert.Equal("RS-07", statusDto.EquipmentId);
            Assert.Null(statusDto.CompletedAt);

            // Different site should not expose this task
            await Assert.ThrowsAsync<CFS.YardOps.Application.Common.NotFoundException>(() =>
                svc.GetTaskStatusAsync(spot.ClientId, Guid.NewGuid(), taskId, CancellationToken.None));

            // Unknown task ID should throw NotFoundException
            await Assert.ThrowsAsync<CFS.YardOps.Application.Common.NotFoundException>(() =>
                svc.GetTaskStatusAsync(spot.ClientId, spot.SiteId, "TST-MISSING-000", CancellationToken.None));

            // Blank task ID should throw BadRequestException
            await Assert.ThrowsAsync<CFS.YardOps.Application.Common.BadRequestException>(() =>
                svc.GetTaskStatusAsync(spot.ClientId, spot.SiteId, "   ", CancellationToken.None));
        }
        finally
        {
            db.ChangeTracker.Clear();
            var tasks = await db.Tasks.Where(x => x.Id == taskId).ToListAsync();
            db.Tasks.RemoveRange(tasks);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task SignalRTaskRealtimeDispatcher_RoutesToSiteTaskAndOperatorGroups()
    {
        var fakeHubClients = new FakeHubClients();
        var fakeHubContext = new FakeHubContext(fakeHubClients);
        var dispatcher = new SignalRTaskRealtimeDispatcher(fakeHubContext);

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var notification = new TaskStatusNotificationDto(
            TaskId: "TSK-000123",
            ClientId: clientId,
            SiteId: siteId,
            ContainerNo: "MSCU1234567",
            Type: "DROP",
            Status: "COMPLETED",
            PreviousStatus: "IN_PROGRESS",
            Source: "GATE",
            Destination: "A-1-A-G",
            PreviousDestination: "B-2-B-1",
            EquipmentId: "RS-01",
            OperatorId: "op-42",
            OperatorName: "Operator 42",
            CompletedAt: DateTimeOffset.UtcNow,
            UpdatedAt: DateTimeOffset.UtcNow,
            ChangedBy: "hardware:EDGE-01",
            Trigger: "HARDWARE_DROP");

        await dispatcher.DispatchTaskStatusChangedAsync(notification);

        Assert.Equal(SignalRTaskRealtimeDispatcher.ClientMethodName, fakeHubClients.LastMethod);
        Assert.Same(notification, fakeHubClients.LastArg);
        Assert.Contains($"site:{clientId:D}:{siteId:D}", fakeHubClients.LastGroups);
        Assert.Contains($"task:{clientId:D}:{siteId:D}:TSK-000123", fakeHubClients.LastGroups);
        Assert.Contains($"operator:{clientId:D}:{siteId:D}:OP-42", fakeHubClients.LastGroups);
    }

    [Fact]
    public async Task PostgresTaskNotification_ListenNotify_RoundTripsAcrossListenerAndNotifier()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:YardOps"] = ConnectionString
            })
            .Build();

        var capturingDispatcher = new CapturingRealtimeDispatcher();
        using var listener = new PostgresTaskNotificationListener(
            config,
            capturingDispatcher,
            NullLogger<PostgresTaskNotificationListener>.Instance);
        await using var notifier = new PostgresTaskEventNotifier(
            config,
            NullTaskRealtimeDispatcher.Instance,
            NullLogger<PostgresTaskEventNotifier>.Instance);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await listener.StartAsync(cts.Token);

        var expectedTaskId = $"TST-PG-{Random.Shared.Next(100000, 999999)}";
        var dto = new TaskStatusNotificationDto(
            TaskId: expectedTaskId,
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid(),
            ContainerNo: "MSCU7654321",
            Type: "DROP",
            Status: "COMPLETED",
            PreviousStatus: "IN_PROGRESS",
            Source: "GATE",
            Destination: "A-1-A-1",
            PreviousDestination: "B-1-B-G",
            EquipmentId: "RS-01",
            OperatorId: "OP-77",
            OperatorName: "Op 77",
            CompletedAt: DateTimeOffset.UtcNow,
            UpdatedAt: DateTimeOffset.UtcNow,
            ChangedBy: "hardware:EDGE-01",
            Trigger: "HARDWARE_DROP");

        // Retry send briefly until listener's LISTEN command has completed
        TaskStatusNotificationDto? received = null;
        for (var attempt = 0; attempt < 20 && received is null; attempt++)
        {
            if (attempt == 0 || attempt % 5 == 0)
            {
                await notifier.NotifyTaskStatusChangedAsync(dto, cts.Token);
            }

            received = capturingDispatcher.Received.FirstOrDefault(x => x.TaskId == expectedTaskId);
            if (received is null)
            {
                await Task.Delay(250, cts.Token);
            }
        }

        await listener.StopAsync(CancellationToken.None);

        Assert.NotNull(received);
        Assert.Equal("COMPLETED", received!.Status);
        Assert.Equal("A-1-A-1", received.Destination);
        Assert.Equal("HARDWARE_DROP", received.Trigger);
    }

    private sealed class CapturingRealtimeDispatcher : ITaskRealtimeDispatcher
    {
        public System.Collections.Concurrent.ConcurrentQueue<TaskStatusNotificationDto> Received { get; } = new();

        public Task DispatchTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default)
        {
            Received.Enqueue(notification);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturingTaskEventNotifier : ITaskEventNotifier
    {
        public List<TaskStatusNotificationDto> Notifications { get; } = [];
        public List<YardEventCreatedNotificationDto> YardEvents { get; } = [];

        public Task NotifyTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default)
        {
            Notifications.Add(notification);
            return Task.CompletedTask;
        }

        public Task NotifyYardEventCreatedAsync(YardEventCreatedNotificationDto notification, CancellationToken ct = default)
        {
            YardEvents.Add(notification);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId, Guid userId) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext() => new(userId, clientId, siteId);
    }

    private sealed class FakeImageStorage : IImageStorage
    {
        public Task<StoredImage> UploadAsync(ImageUpload request, CancellationToken ct)
            => Task.FromResult(new StoredImage("test/key.jpg", "https://storage.local/test.jpg", "image/jpeg", 1024));
        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeHubContext(FakeHubClients clients) : IHubContext<TaskUpdatesHub>
    {
        public IHubClients Clients => clients;
        public IGroupManager Groups => throw new NotSupportedException();
    }

    private sealed class FakeHubClients : IHubClients, IClientProxy
    {
        public IReadOnlyList<string> LastGroups { get; private set; } = [];
        public string? LastMethod { get; private set; }
        public object? LastArg { get; private set; }

        public IClientProxy All => this;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => this;
        public IClientProxy Client(string connectionId) => this;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => this;
        public IClientProxy Group(string groupName) { LastGroups = [groupName]; return this; }
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) { LastGroups = [groupName]; return this; }
        public IClientProxy Groups(IReadOnlyList<string> groupNames) { LastGroups = groupNames; return this; }
        public IClientProxy User(string userId) => this;
        public IClientProxy Users(IReadOnlyList<string> userIds) => this;

        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            LastMethod = method;
            LastArg = args.Length > 0 ? args[0] : null;
            return Task.CompletedTask;
        }
    }
}
