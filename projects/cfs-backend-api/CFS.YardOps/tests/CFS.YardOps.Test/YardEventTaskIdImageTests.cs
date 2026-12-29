using System.Text;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class YardEventTaskIdImageTests
{
    private const string ConnectionString =
        "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    private static readonly string TinyPngBase64 = Convert.ToBase64String(
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D]);

    private static YardOpsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        return new YardOpsDbContext(options);
    }

    [Fact]
    public void Validator_AllowsMinimalImageUpdatePost_WhenTaskIdOrIdPresent()
    {
        var validator = new CreateYardEventValidator();

        var validByTaskId = new CreateYardEventCommand(
            VisitId: null,
            EventType: null,
            DeviceId: null,
            CapturedAt: null,
            Container: null,
            Event: null,
            Gps: null,
            Sensor: null,
            Images: [new ImageInput("FRONT", "CAM-01", DateTimeOffset.UtcNow, TinyPngBase64)],
            TaskId: "TSK-009999");

        Assert.True(validator.Validate(validByTaskId).IsValid);

        var invalidNoImages = validByTaskId with { Images = [] };
        Assert.False(validator.Validate(invalidNoImages).IsValid);

        var invalidNoTarget = validByTaskId with { TaskId = null };
        Assert.False(validator.Validate(invalidNoTarget).IsValid);
    }

    [Fact]
    public async Task PostYardEvent_MinimalTaskIdImages_UpdatesExistingTaskEventImages()
    {
        await using var db = CreateDbContext();
        try
        {
            if (!await db.Database.CanConnectAsync()) return;
        }
        catch
        {
            return;
        }

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var taskId = $"TSK-IMG-{Random.Shared.Next(100000, 999999)}";
        var containerNo = "TIKI" + Random.Shared.Next(1000000, 9999999);
        var visitId = "VIS-" + Guid.NewGuid().ToString("N")[..6];

        var task = new YardTask
        {
            Id = taskId,
            ClientId = clientId,
            SiteId = siteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.COMPLETED,
            ContainerNo = containerNo,
            ContainerSize = "40FT",
            Source = "GATE",
            Destination = "A-1-A-G",
            EquipmentId = "RS-01",
            OperatorId = userId.ToString("D"),
            OperatorName = "Op Img",
            CreatedAt = now.AddMinutes(-5),
            UpdatedAt = now.AddMinutes(-1),
            CompletedAt = now.AddMinutes(-1),
            CreatedBy = "test"
        };

        var dropEvent = new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            SourceEventId = $"SRC-{Guid.NewGuid():N}",
            VisitId = visitId,
            EventType = "STACKER_DROP",
            EventStatus = YardEventStatus.Drop,
            DeviceId = "DEV-IMG-01",
            CapturedAt = now.AddMinutes(-2),
            EventTimestamp = now.AddMinutes(-2),
            ContainerNumber = containerNo,
            ContainerConfidence = 0.99,
            ContainerSize = ContainerSize.Ft40,
            GpsPoint = new NetTopologySuite.Geometries.Point(73.0468, 18.9037) { SRID = 4326 },
            TaskId = taskId,
            MachineId = "RS-01",
            CreatedBy = "Op Img"
        };
        dropEvent.Images.Add(new YardEventImage
        {
            Id = Guid.NewGuid(),
            YardEventId = dropEvent.Id,
            ImageType = "FRONT",
            CameraId = "CAM-01",
            CapturedAt = now.AddMinutes(-2),
            StorageKey = "old/front.png",
            Url = "https://storage.local/old-front.png",
            ContentType = "image/png",
            SizeBytes = 123
        });

        await db.Tasks.AddAsync(task);
        await db.YardEvents.AddAsync(dropEvent);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        try
        {
            var storage = new CountingFakeImageStorage();
            var context = new FakeRequestContextAccessor(clientId, siteId, userId, "Img Updater");
            var handler = new CreateYardEventHandler(db, context, storage);

            var command = new CreateYardEventCommand(
                VisitId: null,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: new EventInput("DROP", now),
                Gps: null,
                Sensor: null,
                Images:
                [
                    new ImageInput("FRONT", "CAM-01", now, TinyPngBase64),
                    new ImageInput("LEFT", "CAM-02", now, TinyPngBase64),
                    new ImageInput("RIGHT", "CAM-03", now, TinyPngBase64)
                ],
                TaskId: taskId);

            var result = await handler.Handle(command, CancellationToken.None);

            Assert.Equal(dropEvent.Id, result.EventId);
            Assert.Equal("Updated", result.Status);
            Assert.Equal(3, storage.Uploads.Count);
            Assert.Contains("old/front.png", storage.DeletedKeys);

            var dbImages = await db.YardEventImages
                .AsNoTracking()
                .Where(x => x.YardEventId == dropEvent.Id)
                .OrderBy(x => x.ImageType)
                .ToListAsync();

            Assert.Equal(3, dbImages.Count);
            var updatedFront = dbImages.Single(x => x.ImageType == "FRONT" && x.CameraId == "CAM-01");
            Assert.NotEqual("https://storage.local/old-front.png", updatedFront.Url);
            Assert.Contains(dbImages, x => x.ImageType == "LEFT" && x.CameraId == "CAM-02");
            Assert.Contains(dbImages, x => x.ImageType == "RIGHT" && x.CameraId == "CAM-03");
        }
        finally
        {
            await CleanupAsync(db, [taskId], [dropEvent.Id]);
        }
    }

    [Fact]
    public async Task PostYardEvent_DropCompletion_AutoLinksPriorPickByVisitId_AndResolvesUnknownPickContainer()
    {
        await using var db = CreateDbContext();
        try
        {
            if (!await db.Database.CanConnectAsync()) return;
        }
        catch
        {
            return;
        }

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var taskId = $"TSK-PAIR-{Random.Shared.Next(100000, 999999)}";
        var containerNo = "PAIR" + Random.Shared.Next(1000000, 9999999);
        var visitId = "VIS-" + Guid.NewGuid().ToString("N")[..6];

        var task = new YardTask
        {
            Id = taskId,
            ClientId = clientId,
            SiteId = siteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.IN_PROGRESS,
            ContainerNo = containerNo,
            ContainerSize = "20FT",
            Source = "GATE",
            Destination = "A-1-A-G",
            EquipmentId = "RS-02",
            OperatorId = userId.ToString("D"),
            OperatorName = "Op Pair",
            CreatedAt = now.AddMinutes(-5),
            UpdatedAt = now.AddMinutes(-4),
            CreatedBy = "test"
        };

        var unknownPick = new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            SourceEventId = $"SRC-PICK-{Guid.NewGuid():N}",
            VisitId = visitId,
            EventType = "STACKER_PICK",
            EventStatus = YardEventStatus.Pick,
            DeviceId = "DEV-PAIR-01",
            CapturedAt = now.AddMinutes(-2),
            EventTimestamp = now.AddMinutes(-2),
            ContainerNumber = "UNKNOWN",
            ContainerConfidence = 0.0,
            ContainerSize = ContainerSize.Ft20,
            GpsPoint = new NetTopologySuite.Geometries.Point(73.0468, 18.9037) { SRID = 4326 },
            MachineId = "RS-03",
            TaskId = null
        };

        await db.Tasks.AddAsync(task);
        await db.YardEvents.AddAsync(unknownPick);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        Guid? createdDropId = null;
        try
        {
            var storage = new CountingFakeImageStorage();
            var context = new FakeRequestContextAccessor(clientId, siteId, userId, "Op Pair");
            var handler = new CreateYardEventHandler(db, context, storage);

            var dropCommand = new CreateYardEventCommand(
                VisitId: visitId,
                EventType: "STACKER_DROP",
                DeviceId: "DEV-PAIR-01",
                CapturedAt: now.AddMinutes(-1),
                Container: new ContainerInput(containerNo, 0.99, "20FT"),
                Event: new EventInput("DROP", now.AddMinutes(-1)),
                Gps: new GpsInput(18.9037, 73.0468, 0, 0.05, "RTK_FIXED", 20, 0.6, now.AddMinutes(-1)),
                Sensor: null,
                Images: [new ImageInput("FRONT", "CAM-01", now.AddMinutes(-1), TinyPngBase64)],
                TaskId: taskId);

            var dropResult = await handler.Handle(dropCommand, CancellationToken.None);
            createdDropId = dropResult.EventId;

            var reloadedTask = await db.Tasks.AsNoTracking().FirstAsync(x => x.Id == taskId);
            var reloadedDrop = await db.YardEvents.AsNoTracking().FirstAsync(x => x.Id == dropResult.EventId);
            var reloadedPick = await db.YardEvents.AsNoTracking().FirstAsync(x => x.Id == unknownPick.Id);

            Assert.Equal(YardTaskStatus.COMPLETED, reloadedTask.Status);
            Assert.Equal(taskId, reloadedDrop.TaskId);
            Assert.Equal(taskId, reloadedPick.TaskId);
            Assert.Equal(containerNo, reloadedPick.ContainerNumber);
        }
        finally
        {
            var eventIds = new List<Guid> { unknownPick.Id };
            if (createdDropId.HasValue) eventIds.Add(createdDropId.Value);
            await CleanupAsync(db, [taskId], eventIds);
        }
    }

    [Fact]
    public async Task PostYardEvent_SameBatchMultipleImagesWithSameTypeAndCamera_PreservesAllNewImages()
    {
        await using var db = CreateDbContext();
        try
        {
            if (!await db.Database.CanConnectAsync()) return;
        }
        catch
        {
            return;
        }

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var taskId = $"TSK-DUP-{Random.Shared.Next(100000, 999999)}";
        var containerNo = "DUPC" + Random.Shared.Next(1000000, 9999999);
        var visitId = "VIS-" + Guid.NewGuid().ToString("N")[..6];

        var task = new YardTask
        {
            Id = taskId,
            ClientId = clientId,
            SiteId = siteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.IN_PROGRESS,
            ContainerNo = containerNo,
            ContainerSize = "20FT",
            Source = "GATE",
            Destination = "A-1-A-G",
            EquipmentId = "RS-03",
            CreatedAt = now.AddMinutes(-5),
            UpdatedAt = now.AddMinutes(-3),
            CreatedBy = "test"
        };

        var pickEvent = new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            SourceEventId = $"SRC-DUP-{Guid.NewGuid():N}",
            VisitId = visitId,
            EventType = "STACKER_PICK",
            EventStatus = YardEventStatus.Pick,
            DeviceId = "DEV-DUP-01",
            CapturedAt = now.AddMinutes(-2),
            EventTimestamp = now.AddMinutes(-2),
            ContainerNumber = "UNKNOWN",
            ContainerConfidence = 0.0,
            ContainerSize = ContainerSize.Ft20,
            GpsPoint = new NetTopologySuite.Geometries.Point(73.0468, 18.9037) { SRID = 4326 },
            MachineId = "RS-03",
            TaskId = null
        };

        await db.Tasks.AddAsync(task);
        await db.YardEvents.AddAsync(pickEvent);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        try
        {
            var storage = new CountingFakeImageStorage();
            var context = new FakeRequestContextAccessor(clientId, siteId, userId, "Dup Updater");
            var handler = new CreateYardEventHandler(db, context, storage);

            var command = new CreateYardEventCommand(
                VisitId: null,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: new EventInput("PICK", now),
                Gps: null,
                Sensor: null,
                Images:
                [
                    new ImageInput("FRONT", "CAM-01", now, TinyPngBase64),
                    new ImageInput("FRONT", "CAM-01", now.AddSeconds(1), TinyPngBase64)
                ],
                TaskId: taskId);

            var result = await handler.Handle(command, CancellationToken.None);

            Assert.Equal(pickEvent.Id, result.EventId);
            Assert.Equal(taskId, result.TaskId);
            Assert.Equal(containerNo, result.ContainerNumber);

            var dbImages = await db.YardEventImages
                .AsNoTracking()
                .Where(x => x.YardEventId == pickEvent.Id)
                .ToListAsync();
            Assert.Equal(2, dbImages.Count);
        }
        finally
        {
            await CleanupAsync(db, [taskId], [pickEvent.Id]);
        }
    }

    private static async Task CleanupAsync(YardOpsDbContext db, string[] taskIds, IEnumerable<Guid> eventIds)
    {
        List<Guid> ids = [.. eventIds];
        List<string> tIds = [.. taskIds];
        if (ids.Count > 0)
        {
            var imgs = await db.YardEventImages.Where(x => ids.Contains(x.YardEventId)).ToListAsync();
            if (imgs.Count > 0) db.YardEventImages.RemoveRange(imgs);
            var events = await db.YardEvents.Where(x => ids.Contains(x.Id)).ToListAsync();
            if (events.Count > 0) db.YardEvents.RemoveRange(events);
        }

        var tasks = await db.Tasks.Where(x => tIds.Contains(x.Id)).ToListAsync();
        if (tasks.Count > 0) db.Tasks.RemoveRange(tasks);
        await db.SaveChangesAsync();
    }

    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId, Guid userId, string userName) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext() => new(userId, clientId, siteId, UserName: userName);
    }

    private sealed class CountingFakeImageStorage : IImageStorage
    {
        private int _seq;
        public List<ImageUpload> Uploads { get; } = [];
        public List<string> DeletedKeys { get; } = [];

        public Task<StoredImage> UploadAsync(ImageUpload request, CancellationToken ct)
        {
            var idx = Interlocked.Increment(ref _seq);
            Uploads.Add(request);
            var key = $"test/{request.EventId}/img-{idx}.png";
            return Task.FromResult(new StoredImage(key, $"https://storage.local/{key}", "image/png", 64));
        }

        public Task DeleteAsync(string key, CancellationToken ct)
        {
            DeletedKeys.Add(key);
            return Task.CompletedTask;
        }
    }
}
