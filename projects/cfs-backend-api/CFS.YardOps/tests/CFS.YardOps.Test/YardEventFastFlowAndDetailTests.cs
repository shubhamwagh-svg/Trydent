using System.Collections.Concurrent;
using System.Security.Claims;
using Azure.Messaging.ServiceBus;
using CFS.YardOps.Api.Authorization;
using CFS.YardOps.Api.Endpoints.YardEvents;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure;
using CFS.YardOps.Infrastructure.Data;
using CFS.YardOps.Infrastructure.Messaging;
using CFS.YardOps.Infrastructure.YardEvents;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class YardEventFastFlowAndDetailTests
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

    private static async Task<bool> CanConnectAsync(YardOpsDbContext db)
    {
        try
        {
            return await db.Database.CanConnectAsync();
        }
        catch
        {
            return false;
        }
    }

    [Fact]
    public async Task TwoStep_PostWithoutImages_ThenPutParallelImages_AndLookupByEventOrTaskId_LiveDb()
    {
        await using var db = CreateDbContext();
        if (!await CanConnectAsync(db)) return;

        // Pick a free odd parking spot in an isolated synthetic test client/site by copying coordinates from a real spot,
        // or creating a dedicated test parking spot in a synthetic client/site so existing yard data is untouched.
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var operatorName = "Operator Ramesh";
        var containerNo = "FAST" + Random.Shared.Next(1000000, 9999999);
        var taskId = "TST-FAST-" + Random.Shared.Next(100000, 999999);
        var deviceSerial = "EDGE-SN-" + Random.Shared.Next(1000, 9999);
        var machineCode = "RS-99";
        var testStart = DateTimeOffset.UtcNow.AddSeconds(-5);
        var spotId = Guid.NewGuid();
        var equipmentId = Guid.NewGuid();

        // Create synthetic bay parking spot + equipment + active task under our isolated ClientId/SiteId
        var spotCenterLon = 73.0470;
        var spotCenterLat = 18.9040;
        var delta = 0.00005;
        var polygon = new Polygon(new LinearRing(
        [
            new Coordinate(spotCenterLon - delta, spotCenterLat - delta),
            new Coordinate(spotCenterLon + delta, spotCenterLat - delta),
            new Coordinate(spotCenterLon + delta, spotCenterLat + delta),
            new Coordinate(spotCenterLon - delta, spotCenterLat + delta),
            new Coordinate(spotCenterLon - delta, spotCenterLat - delta)
        ])) { SRID = 4326 };

        db.ParkingSpots.Add(new ParkingSpot
        {
            Id = spotId,
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 1,
            Name = "Z-9-A",
            Bay = "Z",
            StackNumber = 9,
            RowCode = "A",
            MaxTier = 4,
            Boundary = polygon,
            Center = new Point(spotCenterLon, spotCenterLat) { SRID = 4326 },
            IsActive = true
        });

        db.Equipment.Add(new YardEquipment
        {
            Id = equipmentId,
            ClientId = clientId,
            SiteId = siteId,
            EquipmentId = machineCode,
            Type = "Reach Stacker",
            MakeModel = "Konecranes SMV",
            Status = "Active",
            SerialNumber = deviceSerial,
            AssignedOperator = operatorName
        });

        var task = new YardTask
        {
            Id = taskId,
            ClientId = clientId,
            SiteId = siteId,
            Type = TaskType.REHANDLE,
            Priority = TaskPriority.HIGH,
            Status = YardTaskStatus.IN_PROGRESS,
            ContainerNo = containerNo,
            ContainerSize = "20FT",
            Source = "Z-7-A-G",
            Destination = "PENDING",
            EquipmentId = null,
            OperatorId = null,
            OperatorName = null,
            CreatedAt = testStart,
            UpdatedAt = testStart,
            CreatedBy = "planner",
            Steps =
            [
                new YardTaskStep { TaskId = taskId, No = 1, Label = "Pick container", State = StepState.PENDING },
                new YardTaskStep { TaskId = taskId, No = 2, Label = "Drop container", State = StepState.PENDING }
            ]
        };
        db.Tasks.Add(task);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        try
        {
            var contextAccessor = new FakeRequestContextAccessor(clientId, siteId, userId, operatorName);
            var parallelStorage = new ConcurrentTrackingImageStorage(delayMs: 30);
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["YardEvents:HardwareTestingMode"] = "true" })
                .Build();
            var notifier = new CapturingTaskNotifier();
            var gateOutReader = NullGateOutStatusReader.Instance;

            var createHandler = new CreateYardEventHandler(
                db, contextAccessor, parallelStorage, config,
                NullLogger<CreateYardEventHandler>.Instance, notifier, gateOutReader: gateOutReader);
            var updateHandler = new UpdateYardEventHandler(
                db, contextAccessor, parallelStorage, config,
                NullLogger<UpdateYardEventHandler>.Instance, notifier, gateOutReader: gateOutReader);
            var detailHandler = new GetYardEventDetailHandler(db, contextAccessor);

            var pickTime = DateTimeOffset.UtcNow;

            // Step 1a: Fast POST PICK with NO images (links task & attributes user + machine, preserves IN_PROGRESS!)
            var pickCreateRes = await createHandler.Handle(new CreateYardEventCommand(
                VisitId: "VST-FAST-01",
                EventType: "CONTAINER_PICK",
                DeviceId: deviceSerial,
                CapturedAt: pickTime,
                Container: new ContainerInput(containerNo, 0.99, "20FT"),
                Event: new EventInput("PICK", pickTime),
                Gps: new GpsInput(spotCenterLat, spotCenterLon, null, 1.2, "RTK", 14, 0.7, pickTime),
                Sensor: new SensorInput("ULTRASONIC", "US-1", 1200, true, false, pickTime),
                Images: [],
                Tier: "G"
            ), CancellationToken.None);

            Assert.Equal("Confirmed", pickCreateRes.Status);
            Assert.Equal(machineCode, pickCreateRes.MachineId);
            Assert.Equal(userId, pickCreateRes.CreatedByUserId);
            Assert.Equal(operatorName, pickCreateRes.CreatedBy);
            Assert.Equal(taskId, pickCreateRes.TaskId);
            Assert.Empty(parallelStorage.ActiveUploads);
            Assert.Empty(notifier.StatusNotifications); // PICK must never mutate or broadcast task completion

            var taskAfterPick = await db.Tasks.AsNoTracking().FirstAsync(t => t.Id == taskId);
            Assert.Equal(YardTaskStatus.IN_PROGRESS, taskAfterPick.Status);
            Assert.Equal(machineCode, taskAfterPick.EquipmentId);
            Assert.Equal(operatorName, taskAfterPick.OperatorName);

            // Step 1b: Attach 4 PICK images concurrently via PUT /api/yard-events/{id}
            var pickPutRes = await updateHandler.Handle(new UpdateYardEventCommand(
                Id: pickCreateRes.EventId,
                SourceEventId: null,
                VisitId: null,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: null,
                Gps: null,
                Sensor: null,
                Images:
                [
                    new ImageInput("FRONT", "CAM-1", pickTime, "ZmFrZQ=="),
                    new ImageInput("REAR", "CAM-2", pickTime, "ZmFrZQ=="),
                    new ImageInput("LEFT", "CAM-3", pickTime, "ZmFrZQ=="),
                    new ImageInput("TOP", "CAM-4", pickTime, "ZmFrZQ==")
                ]
            ), CancellationToken.None);

            Assert.Equal("Updated", pickPutRes.Status);
            Assert.True(parallelStorage.MaxObservedConcurrency >= 2,
                $"Expected parallel image uploads for PICK PUT, observed max concurrency {parallelStorage.MaxObservedConcurrency}.");
            Assert.Equal(userId, pickPutRes.UpdatedByUserId);
            Assert.Equal(operatorName, pickPutRes.UpdatedBy);

            // Verify retry idempotency: updating FRONT/CAM-1 again replaces existing row instead of duplicating
            parallelStorage.ResetConcurrencyCounter();
            await updateHandler.Handle(new UpdateYardEventCommand(
                Id: pickCreateRes.EventId,
                SourceEventId: null,
                VisitId: null,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: null,
                Gps: null,
                Sensor: null,
                Images: [new ImageInput("FRONT", "CAM-1", pickTime.AddSeconds(1), "ZmFrZQ==")]
            ), CancellationToken.None);

            var pickImagesInDb = await db.YardEventImages.AsNoTracking()
                .Where(x => x.YardEventId == pickCreateRes.EventId)
                .ToListAsync();
            Assert.Equal(4, pickImagesInDb.Count);
            Assert.Single(parallelStorage.DeletedKeys); // Previous FRONT/CAM-1 key cleaned up

            // Step 2a: Fast POST DROP with NO images -> completes task, maps CompletedBy & EquipmentId
            var dropTime = pickTime.AddSeconds(15);
            var dropCreateRes = await createHandler.Handle(new CreateYardEventCommand(
                VisitId: "VST-FAST-01",
                EventType: "CONTAINER_DROP",
                DeviceId: deviceSerial,
                CapturedAt: dropTime,
                Container: new ContainerInput(containerNo, 0.99, "20FT"),
                Event: new EventInput("DROP", dropTime),
                Gps: new GpsInput(spotCenterLat, spotCenterLon, null, 1.1, "RTK", 15, 0.6, dropTime),
                Sensor: new SensorInput("ULTRASONIC", "US-1", 2100, false, true, dropTime),
                Images: [],
                Tier: "G",
                MachineId: machineCode
            ), CancellationToken.None);

            Assert.Equal("Confirmed", dropCreateRes.Status);
            Assert.Equal("Z-9-A-G", dropCreateRes.ParkingSpot);
            Assert.Equal(taskId, dropCreateRes.TaskId);
            Assert.Equal(machineCode, dropCreateRes.MachineId);
            Assert.Equal(operatorName, dropCreateRes.CompletedBy);
            Assert.Contains(notifier.StatusNotifications, n => n.TaskId == taskId && n.Status == "COMPLETED");

            var completedTask = await db.Tasks.AsNoTracking().FirstAsync(t => t.Id == taskId);
            Assert.Equal(YardTaskStatus.COMPLETED, completedTask.Status);
            Assert.Equal("Z-9-A-G", completedTask.Destination);
            Assert.Equal(machineCode, completedTask.EquipmentId);

            // Step 2b: Attach 4 DROP images concurrently via PUT /api/yard-events/{id}
            parallelStorage.ResetConcurrencyCounter();
            var dropPutRes = await updateHandler.Handle(new UpdateYardEventCommand(
                Id: dropCreateRes.EventId,
                SourceEventId: null,
                VisitId: null,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: null,
                Gps: null,
                Sensor: null,
                Images:
                [
                    new ImageInput("FRONT", "CAM-1", dropTime, "ZmFrZQ=="),
                    new ImageInput("REAR", "CAM-2", dropTime, "ZmFrZQ=="),
                    new ImageInput("LEFT", "CAM-3", dropTime, "ZmFrZQ=="),
                    new ImageInput("TOP", "CAM-4", dropTime, "ZmFrZQ==")
                ]
            ), CancellationToken.None);

            Assert.Equal("Updated", dropPutRes.Status);
            Assert.True(parallelStorage.MaxObservedConcurrency >= 2,
                $"Expected parallel image uploads for DROP PUT, observed max concurrency {parallelStorage.MaxObservedConcurrency}.");

            // Step 3a: Unified GET lookup by generated TaskId returns Task + both PICK & DROP events + all 8 images!
            var byTask = await detailHandler.Handle(new GetYardEventDetailQuery(taskId), CancellationToken.None);
            Assert.Equal("TASK_ID", byTask.MatchedBy);
            Assert.NotNull(byTask.Task);
            Assert.Equal(taskId, byTask.Task!.Id);
            Assert.Equal("COMPLETED", byTask.Task.Status);
            Assert.Equal(machineCode, byTask.Task.EquipmentId);
            Assert.Equal(operatorName, byTask.Task.OperatorName);
            Assert.NotNull(byTask.Event);
            Assert.Equal(dropCreateRes.EventId, byTask.Event!.Id);
            Assert.Equal(operatorName, byTask.Event.CompletedBy);
            Assert.NotNull(byTask.Placement);
            Assert.Equal("Z-9-A-G", byTask.Placement!.ParkingLocation);
            Assert.Equal(2, byTask.Events.Count);
            Assert.Equal("PICK", byTask.Events[0].EventStatus);
            Assert.Equal("DROP", byTask.Events[1].EventStatus);
            Assert.Equal(8, byTask.Images.Count);

            // Step 3b: Unified GET lookup by EventId (GUID) also resolves linked task, placement, sibling events, and images
            var byEventId = await detailHandler.Handle(new GetYardEventDetailQuery(pickCreateRes.EventId.ToString("D")), CancellationToken.None);
            Assert.Equal("EVENT_ID", byEventId.MatchedBy);
            Assert.Equal(pickCreateRes.EventId, byEventId.Event!.Id);
            Assert.Equal(taskId, byEventId.Task!.Id);
            Assert.Equal(2, byEventId.Events.Count);
            Assert.Equal(8, byEventId.Images.Count);

            // Step 3c: Unified GET lookup by SourceEventId
            var bySourceId = await detailHandler.Handle(new GetYardEventDetailQuery(dropCreateRes.SourceEventId), CancellationToken.None);
            Assert.Equal("SOURCE_EVENT_ID", bySourceId.MatchedBy);
            Assert.Equal(dropCreateRes.EventId, bySourceId.Event!.Id);
            Assert.Equal(8, bySourceId.Images.Count);

            // Step 3d: Response projection maps cleanly
            var apiResponse = YardEventDetailResponse.FromDto(byTask);
            Assert.Equal("TASK_ID", apiResponse.MatchedBy);
            Assert.Equal(8, apiResponse.Images.Count);
            Assert.Equal(operatorName, apiResponse.Event!.CompletedBy);
            Assert.Equal(machineCode, apiResponse.Event.MachineId);
        }
        finally
        {
            db.ChangeTracker.Clear();

            await db.PlacementCells
                .Where(x => x.ParkingSpotId == spotId)
                .ExecuteDeleteAsync();

            await db.YardEvents
                .Where(x => x.ClientId == clientId && x.SiteId == siteId)
                .ExecuteDeleteAsync();

            await db.ContainerPlacements
                .Where(x => x.ClientId == clientId && x.SiteId == siteId)
                .ExecuteDeleteAsync();

            await db.AuditLogs
                .Where(x => x.ClientId == clientId && x.SiteId == siteId)
                .ExecuteDeleteAsync();

            await db.Tasks
                .Where(x => x.ClientId == clientId && x.SiteId == siteId)
                .ExecuteDeleteAsync();

            await db.Equipment
                .Where(x => x.ClientId == clientId && x.SiteId == siteId)
                .ExecuteDeleteAsync();

            await db.ParkingSpots
                .Where(x => x.Id == spotId)
                .ExecuteDeleteAsync();

            await db.OutboxMessages
                .Where(x => x.OccurredAt >= testStart && x.Payload.Contains(containerNo))
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task GetYardEventDetail_TaskWithoutEventsYet_And_MissingIdentifierBehavior()
    {
        await using var db = CreateDbContext();
        if (!await CanConnectAsync(db)) return;

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var taskId = "TST-EMPTY-" + Random.Shared.Next(100000, 999999);

        db.Tasks.Add(new YardTask
        {
            Id = taskId,
            ClientId = clientId,
            SiteId = siteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.ASSIGNED,
            ContainerNo = "EMPT" + Random.Shared.Next(1000000, 9999999),
            Source = "GATE",
            Destination = "A-1-A-G",
            EquipmentId = "RS-02",
            OperatorName = "Operator Two",
            CreatedBy = "planner"
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        try
        {
            var handler = new GetYardEventDetailHandler(db, new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid(), "Viewer"));
            var result = await handler.Handle(new GetYardEventDetailQuery(taskId), CancellationToken.None);

            Assert.Equal("TASK_ID", result.MatchedBy);
            Assert.NotNull(result.Task);
            Assert.Equal(taskId, result.Task!.Id);
            Assert.Null(result.Event);
            Assert.Empty(result.Events);
            Assert.Empty(result.Images);

            await Assert.ThrowsAsync<BadRequestException>(() => handler.Handle(new GetYardEventDetailQuery("   "), CancellationToken.None));
            await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(new GetYardEventDetailQuery(Guid.NewGuid().ToString("D")), CancellationToken.None));
            await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(new GetYardEventDetailQuery("TSK-DOES-NOT-EXIST"), CancellationToken.None));
        }
        finally
        {
            var createdTask = await db.Tasks.FirstOrDefaultAsync(x => x.Id == taskId);
            if (createdTask is not null)
            {
                db.Tasks.Remove(createdTask);
                await db.SaveChangesAsync();
            }
        }
    }

    [Fact]
    public async Task UploadFailure_WhenConcurrentGateOutFails_CleansUpUploadedBlobs()
    {
        await using var db = CreateDbContext();
        if (!await CanConnectAsync(db)) return;

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var spotId = Guid.NewGuid();
        var eventTime = DateTimeOffset.UtcNow;

        db.ParkingSpots.Add(new ParkingSpot
        {
            Id = spotId,
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 1,
            Name = "Y-1-A",
            Bay = "Y",
            StackNumber = 1,
            RowCode = "A",
            MaxTier = 4,
            Boundary = new Polygon(new LinearRing(
            [
                new Coordinate(73.04695, 18.90395),
                new Coordinate(73.04705, 18.90395),
                new Coordinate(73.04705, 18.90405),
                new Coordinate(73.04695, 18.90405),
                new Coordinate(73.04695, 18.90395)
            ])) { SRID = 4326 },
            Center = new Point(73.0470, 18.9040) { SRID = 4326 },
            IsActive = true
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        try
        {
            var storage = new ConcurrentTrackingImageStorage(delayMs: 5);
            var failingGateOut = new FailingGateOutReader();
            var handler = new CreateYardEventHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid(), "Tester"),
                storage,
                gateOutReader: failingGateOut);

            await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(new CreateYardEventCommand(
                VisitId: "VST-FAIL-01",
                EventType: "CONTAINER_DROP",
                DeviceId: "DEV-FAIL-01",
                CapturedAt: eventTime,
                Container: new ContainerInput("FAIL1234567", 0.99, "20FT"),
                Event: new EventInput("DROP", eventTime),
                Gps: new GpsInput(18.9040, 73.0470, null, 1.0, "RTK", 12, 0.8, eventTime),
                Sensor: null,
                Images: [new ImageInput("FRONT", "CAM-1", eventTime, "ZmFrZQ==")],
                Tier: "G"
            ), CancellationToken.None));

            // Because Stage 1 verifies GateOut before image uploads run, failing GateOut never leaks blobs or saves an event.
            Assert.Empty(storage.ActiveUploads);
            Assert.Empty(storage.DeletedKeys);

            // Next verify Stage 2 partial image failure isolates the failed image and persists the succeeded image
            // while keeping the committed Stage 1 event intact.
            var flakyStorage = new PartialFailImageStorage(failOnCallNumber: 2);
            var okHandler = new CreateYardEventHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid(), "Tester"),
                flakyStorage,
                gateOutReader: NullGateOutStatusReader.Instance);

            var partialResult = await okHandler.Handle(new CreateYardEventCommand(
                VisitId: "VST-FAIL-02",
                EventType: "CONTAINER_DROP",
                DeviceId: "DEV-FAIL-01",
                CapturedAt: eventTime,
                Container: new ContainerInput("FAIL1234568", 0.99, "20FT"),
                Event: new EventInput("DROP", eventTime),
                Gps: new GpsInput(18.9040, 73.0470, null, 1.0, "RTK", 12, 0.8, eventTime),
                Sensor: null,
                Images:
                [
                    new ImageInput("FRONT", "CAM-1", eventTime, "ZmFrZQ=="),
                    new ImageInput("REAR", "CAM-2", eventTime, "ZmFrZQ==")
                ],
                Tier: "G"
            ), CancellationToken.None);

            Assert.Empty(flakyStorage.DeletedKeys);
            Assert.NotNull(partialResult);
            var persistedEvent = await db.YardEvents.AsNoTracking()
                .Include(x => x.Images)
                .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.VisitId == "VST-FAIL-02");
            Assert.NotNull(persistedEvent);
            Assert.Single(persistedEvent.Images);

            // When ALL non-empty images fail, the error still propagates so callers/retry can recover.
            var totalFailStorage = new PartialFailImageStorage(failOnCallNumber: 1);
            var totalFailHandler = new CreateYardEventHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid(), "Tester"),
                totalFailStorage,
                gateOutReader: NullGateOutStatusReader.Instance);

            await Assert.ThrowsAsync<InvalidOperationException>(() => totalFailHandler.Handle(new CreateYardEventCommand(
                VisitId: "VST-FAIL-03",
                EventType: "CONTAINER_DROP",
                DeviceId: "DEV-FAIL-01",
                CapturedAt: eventTime,
                Container: new ContainerInput("FAIL1234569", 0.99, "20FT"),
                Event: new EventInput("DROP", eventTime),
                Gps: new GpsInput(18.9040, 73.0470, null, 1.0, "RTK", 12, 0.8, eventTime),
                Sensor: null,
                Images:
                [
                    new ImageInput("FRONT", "CAM-1", eventTime, "ZmFrZQ==")
                ],
                Tier: "G"
            ), CancellationToken.None));

            Assert.Empty(totalFailStorage.DeletedKeys);
        }
        finally
        {
            db.ChangeTracker.Clear();

            await db.PlacementCells
                .Where(x => x.ParkingSpotId == spotId)
                .ExecuteDeleteAsync();

            await db.YardEvents
                .Where(x => x.ClientId == clientId && x.SiteId == siteId)
                .ExecuteDeleteAsync();

            await db.ContainerPlacements
                .Where(x => x.ClientId == clientId && x.SiteId == siteId)
                .ExecuteDeleteAsync();

            await db.ParkingSpots
                .Where(x => x.Id == spotId)
                .ExecuteDeleteAsync();

            await db.OutboxMessages
                .Where(x => x.OccurredAt >= eventTime.AddSeconds(-5) &&
                            (x.Payload.Contains("FAIL1234567") || x.Payload.Contains("FAIL1234568") || x.Payload.Contains("FAIL1234569")))
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task SinglePost_WithImagesInBody_CommitsEventFirst_ThenBackgroundWorkerRunsPutImageLogic_LiveDb()
    {
        await using var db = CreateDbContext();
        if (!await CanConnectAsync(db)) return;

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var actorName = "Stacker Operator One";
        var containerNo = "SPOST" + Random.Shared.Next(100000, 999999);
        var taskId = "TST-SP-" + Random.Shared.Next(100000, 999999);
        var spotId = Guid.NewGuid();
        var testStart = DateTimeOffset.UtcNow.AddSeconds(-5);

        db.ParkingSpots.Add(new ParkingSpot
        {
            Id = spotId,
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 1,
            Name = "S-5-A",
            Bay = "S",
            StackNumber = 5,
            RowCode = "A",
            MaxTier = 4,
            Boundary = new Polygon(new LinearRing(
            [
                new Coordinate(73.04695, 18.90395),
                new Coordinate(73.04705, 18.90395),
                new Coordinate(73.04705, 18.90405),
                new Coordinate(73.04695, 18.90405),
                new Coordinate(73.04695, 18.90395)
            ])) { SRID = 4326 },
            Center = new Point(73.0470, 18.9040) { SRID = 4326 },
            IsActive = true
        });

        db.Equipment.Add(new YardEquipment
        {
            ClientId = clientId,
            SiteId = siteId,
            EquipmentId = "RS-05",
            Type = "Reach Stacker",
            MakeModel = "Konecranes",
            Status = "Active",
            SerialNumber = "SN-SP-05",
            AssignedOperator = actorName
        });

        db.Tasks.Add(new YardTask
        {
            Id = taskId,
            ClientId = clientId,
            SiteId = siteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.HIGH,
            Status = YardTaskStatus.IN_PROGRESS,
            ContainerNo = containerNo,
            ContainerSize = "20FT",
            Source = "GATE",
            Destination = "PENDING",
            CreatedAt = testStart,
            UpdatedAt = testStart,
            CreatedBy = "planner",
            Steps =
            [
                new YardTaskStep { TaskId = taskId, No = 1, Label = "Pick from gate", State = StepState.PENDING },
                new YardTaskStep { TaskId = taskId, No = 2, Label = "Drop in yard", State = StepState.PENDING }
            ]
        });

        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var slowStorage = new ConcurrentTrackingImageStorage(delayMs: 120);
        var notifier = new CapturingTaskNotifier();
        var workerServices = new ServiceCollection();
        workerServices.AddLogging();
        workerServices.AddDbContext<YardOpsDbContext>(o => o.UseNpgsql(ConnectionString, n => n.UseNetTopologySuite()));
        workerServices.AddScoped<IYardOpsDbContext>(sp => sp.GetRequiredService<YardOpsDbContext>());
        workerServices.AddSingleton<IImageStorage>(slowStorage);
        workerServices.AddSingleton<ITaskEventNotifier>(notifier);
        workerServices.AddScoped<IYardEventImageAttachmentService, YardEventImageAttachmentService>();
        workerServices.AddSingleton<YardEventImageBackgroundService>();
        await using var sp = workerServices.BuildServiceProvider();

        var worker = sp.GetRequiredService<YardEventImageBackgroundService>();
        await worker.StartAsync(CancellationToken.None);

        try
        {
            var eventTime = DateTimeOffset.UtcNow;
            var contextAccessor = new FakeRequestContextAccessor(clientId, siteId, userId, actorName);
            var createHandler = new CreateYardEventHandler(
                db,
                contextAccessor,
                slowStorage,
                taskNotifier: notifier,
                gateOutReader: NullGateOutStatusReader.Instance,
                imageQueue: worker);

            var sensors = new List<SensorInput>
            {
                new("WIREDRAW", "WD-05", 3200, false, true, eventTime, Value: 3200, Unit: "MM"),
                new("INCLINOMETER", "INC-05", null, null, null, eventTime, Pitch: 1.1, Roll: -0.3)
            };

            var images = new List<ImageInput>
            {
                new("FRONT", "CAM-1", eventTime, "ZmFrZQ=="),
                new("REAR", "CAM-2", eventTime, "ZmFrZQ=="),
                new("LEFT", "CAM-3", eventTime, "ZmFrZQ=="),
                new("TOP", "CAM-4", eventTime, "ZmFrZQ==")
            };

            // Single POST call carrying event details + sensors + 4 images
            var cmd = new CreateYardEventCommand(
                VisitId: "VST-SP-01",
                EventType: "CONTAINER_DROP",
                DeviceId: "SN-SP-05",
                CapturedAt: eventTime,
                Container: new ContainerInput(containerNo, 0.99, "20FT"),
                Event: new EventInput("DROP", eventTime),
                Gps: new GpsInput(18.9040, 73.0470, null, 1.0, "RTK", 12, 0.8, eventTime),
                Sensor: sensors[0],
                Images: images,
                Sensors: sensors,
                Tier: "G"
            );

            var postResult = await createHandler.Handle(cmd, CancellationToken.None);
            Assert.Equal("Confirmed", postResult.Status);
            Assert.Equal("S-5-A-G", postResult.ParkingSpot);
            Assert.Equal(taskId, postResult.TaskId);
            Assert.Equal("RS-05", postResult.MachineId);
            Assert.Equal(actorName, postResult.CompletedBy);

            // Event + completed task must already be visible in PostgreSQL immediately without waiting for slow blob uploads!
            await using (var verifyImmediateDb = CreateDbContext())
            {
                var immediateEv = await verifyImmediateDb.YardEvents.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == postResult.EventId);
                var immediateTask = await verifyImmediateDb.Tasks.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == taskId);
                Assert.NotNull(immediateEv);
                Assert.NotNull(immediateTask);
                Assert.Equal(YardTaskStatus.COMPLETED, immediateTask!.Status);
            }

            // Sending the exact duplicate POST retry with updated images also queues image upsert without duplicating images.
            var retryRes = await createHandler.Handle(cmd with
            {
                Images = [new ImageInput("FRONT", "CAM-1", eventTime.AddSeconds(2), "ZmFrZTI=")]
            }, CancellationToken.None);
            Assert.Equal("AlreadyProcessed", retryRes.Status);
            Assert.Equal(postResult.EventId, retryRes.EventId);

            // Drain background worker so Stage 2 PUT-image attachment completes cleanly
            await worker.StopAsync(CancellationToken.None);

            Assert.True(slowStorage.MaxObservedConcurrency >= 2);
            Assert.Single(slowStorage.DeletedKeys); // Overwritten FRONT/CAM-1 key cleaned up

            // Unified GET by TaskId must return all sensors, event attribution, and all 4 upserted images!
            await using var finalDb = CreateDbContext();
            var detailHandler = new GetYardEventDetailHandler(finalDb, contextAccessor);
            var detail = await detailHandler.Handle(new GetYardEventDetailQuery(taskId), CancellationToken.None);

            Assert.Equal("TASK_ID", detail.MatchedBy);
            Assert.NotNull(detail.Event);
            Assert.Equal(postResult.EventId, detail.Event!.Id);
            Assert.NotNull(detail.Event.Sensors);
            Assert.Equal(2, detail.Event.Sensors!.Count);
            Assert.Equal(4, detail.Event.Images.Count);
            Assert.Equal(4, detail.Images.Count);
            Assert.NotNull(detail.Event.UpdatedAt);
        }
        finally
        {
            await using var cleanupDb = CreateDbContext();
            await cleanupDb.PlacementCells.Where(x => x.ParkingSpotId == spotId).ExecuteDeleteAsync();
            await cleanupDb.YardEvents.Where(x => x.ClientId == clientId && x.SiteId == siteId).ExecuteDeleteAsync();
            await cleanupDb.ContainerPlacements.Where(x => x.ClientId == clientId && x.SiteId == siteId).ExecuteDeleteAsync();
            await cleanupDb.AuditLogs.Where(x => x.ClientId == clientId && x.SiteId == siteId).ExecuteDeleteAsync();
            await cleanupDb.Tasks.Where(x => x.ClientId == clientId && x.SiteId == siteId).ExecuteDeleteAsync();
            await cleanupDb.Equipment.Where(x => x.ClientId == clientId && x.SiteId == siteId).ExecuteDeleteAsync();
            await cleanupDb.ParkingSpots.Where(x => x.Id == spotId).ExecuteDeleteAsync();
            await cleanupDb.OutboxMessages
                .Where(x => x.OccurredAt >= testStart && (x.Payload.Contains(containerNo) || x.Payload.Contains(taskId)))
                .ExecuteDeleteAsync();
        }
    }

    [Fact]
    public void HttpRequestContextAccessor_ResolvesUserNameFromClaimsAndHeaders()
    {
        var accessor = new HttpContextAccessor();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        // Authenticated JWT claim case
        var claimsIdentity = new ClaimsIdentity(
        [
            new Claim("sub", userId.ToString("D")),
            new Claim("client_id", clientId.ToString("D")),
            new Claim("site_id", siteId.ToString("D")),
            new Claim("unique_name", "Ramesh Patil")
        ], "TestAuth");
        var httpCtx1 = new DefaultHttpContext { User = new ClaimsPrincipal(claimsIdentity) };
        accessor.HttpContext = httpCtx1;

        var ctxAccessor = new HttpRequestContextAccessor(accessor);
        var resolvedAuth = ctxAccessor.GetRequiredContext();
        Assert.Equal(userId, resolvedAuth.UserId);
        Assert.Equal("Ramesh Patil", resolvedAuth.UserName);

        // Unauthenticated fallback with scope & user headers
        var httpCtx2 = new DefaultHttpContext();
        httpCtx2.Request.Headers["X-Client-Id"] = clientId.ToString("D");
        httpCtx2.Request.Headers["X-Site-Id"] = siteId.ToString("D");
        httpCtx2.Request.Headers["X-User-Id"] = userId.ToString("D");
        httpCtx2.Request.Headers["X-Operator-Name"] = "Desktop Operator";
        accessor.HttpContext = httpCtx2;

        var resolvedHeader = ctxAccessor.GetRequiredContext();
        Assert.Equal(userId, resolvedHeader.UserId);
        Assert.Equal("Desktop Operator", resolvedHeader.UserName);
    }

    [Fact]
    public async Task ServiceBusOptions_And_OutboxPublisherService_AreIdleWhenPlaceholderOrBlank()
    {
        Assert.False(ServiceBusOptions.IsConfigured(null));
        Assert.False(ServiceBusOptions.IsConfigured("   "));
        Assert.False(ServiceBusOptions.IsConfigured("Endpoint=sb://REPLACE.servicebus.windows.net/;SharedAccessKeyName=Root;SharedAccessKey=REPLACE"));
        Assert.True(ServiceBusOptions.IsConfigured("Endpoint=sb://my-yardops.servicebus.windows.net/;SharedAccessKeyName=Send;SharedAccessKey=YWJjZGVm"));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:YardOps"] = ConnectionString,
                ["ServiceBus:ConnectionString"] = "Endpoint=sb://REPLACE.servicebus.windows.net/;SharedAccessKeyName=Root;SharedAccessKey=REPLACE",
                ["BlobStorage:ConnectionString"] = "UseDevelopmentStorage=true",
                ["GateDatabase:ConnectionString"] = ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);
        await using var sp = services.BuildServiceProvider();

        // When ServiceBus uses REPLACE placeholder, OutboxPublisherService and ServiceBusClient are not registered
        Assert.DoesNotContain(sp.GetServices<IHostedService>(), s => s is OutboxPublisherService);

        // Even when constructed directly with REPLACE, ExecuteAsync exits immediately without polling or failing DNS
        var dummyBus = new ServiceBusClient("Endpoint=sb://dummy.servicebus.windows.net/;SharedAccessKeyName=Send;SharedAccessKey=AQIDBAUGBwgJCgsMDQ4PEA==");
        await using var _ = dummyBus;
        var directServices = new ServiceCollection();
        directServices.AddLogging();
        directServices.AddSingleton(dummyBus);
        directServices.AddSingleton(Options.Create(new ServiceBusOptions
        {
            ConnectionString = "Endpoint=sb://REPLACE.servicebus.windows.net/;SharedAccessKeyName=Send;SharedAccessKey=REPLACE",
            EntityName = "yardops-events"
        }));
        directServices.AddSingleton<OutboxPublisherService>();
        await using var directSp = directServices.BuildServiceProvider();

        var publisher = directSp.GetRequiredService<OutboxPublisherService>();
        await publisher.StartAsync(CancellationToken.None);
        await Task.Delay(50);
        Assert.True(publisher.ExecuteTask is { IsCompletedSuccessfully: true });
        await publisher.StopAsync(CancellationToken.None);
    }

    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId, Guid userId, string? userName = null) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext() => new(userId, clientId, siteId, userName);
    }

    private sealed class ConcurrentTrackingImageStorage(int delayMs) : IImageStorage
    {
        private int _inFlight;
        private int _maxObserved;
        private long _seq;

        public ConcurrentBag<string> ActiveUploads { get; } = [];
        public ConcurrentBag<string> DeletedKeys { get; } = [];
        public int MaxObservedConcurrency => Volatile.Read(ref _maxObserved);

        public void ResetConcurrencyCounter()
        {
            Volatile.Write(ref _inFlight, 0);
            Volatile.Write(ref _maxObserved, 0);
        }

        public async Task<StoredImage> UploadAsync(ImageUpload request, CancellationToken ct)
        {
            var current = Interlocked.Increment(ref _inFlight);
            UpdateMax(current);
            try
            {
                await Task.Delay(delayMs, ct);
                var seq = Interlocked.Increment(ref _seq);
                var key = $"{request.EventId:N}/{request.ImageType}/{request.CameraId}-{seq}.jpg";
                ActiveUploads.Add(key);
                return new StoredImage(key, $"https://blob.local/{key}", "image/jpeg", 2048);
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }

        public Task DeleteAsync(string key, CancellationToken ct)
        {
            DeletedKeys.Add(key);
            return Task.CompletedTask;
        }

        private void UpdateMax(int current)
        {
            while (true)
            {
                var prev = Volatile.Read(ref _maxObserved);
                if (current <= prev) return;
                if (Interlocked.CompareExchange(ref _maxObserved, current, prev) == prev) return;
            }
        }
    }

    private sealed class CapturingTaskNotifier : ITaskEventNotifier
    {
        public List<TaskStatusNotificationDto> StatusNotifications { get; } = [];

        public Task NotifyTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default)
        {
            StatusNotifications.Add(notification);
            return Task.CompletedTask;
        }

        public Task NotifyYardEventCreatedAsync(YardEventCreatedNotificationDto notification, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class PartialFailImageStorage(int failOnCallNumber) : IImageStorage
    {
        private int _calls;
        public ConcurrentBag<string> DeletedKeys { get; } = [];

        public async Task<StoredImage> UploadAsync(ImageUpload request, CancellationToken ct)
        {
            var call = Interlocked.Increment(ref _calls);
            if (call == failOnCallNumber)
            {
                await Task.Delay(25, ct);
                throw new InvalidOperationException("Simulated Stage 2 blob failure");
            }

            var key = $"{request.EventId:N}/{request.ImageType}/{request.CameraId}.jpg";
            return new StoredImage(key, $"https://blob.local/{key}", "image/jpeg", 1024);
        }

        public Task DeleteAsync(string key, CancellationToken ct)
        {
            DeletedKeys.Add(key);
            return Task.CompletedTask;
        }
    }

    private sealed class FailingGateOutReader : IGateOutStatusReader
    {
        public Task<GateOutStatusResult> GetGateOutStatusAsync(
            Guid clientId,
            Guid siteId,
            IReadOnlyCollection<string> containerNumbers,
            IReadOnlyCollection<string> visitIds,
            CancellationToken ct = default)
            => throw new InvalidOperationException("Simulated GateDB failure");
    }
}
