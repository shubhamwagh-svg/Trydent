using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Data;
using CFS.YardOps.Infrastructure.Persistence;
using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class ContainerSizeResolutionTests
{
    private const string ConnectionString = "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    private static YardOpsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        return new YardOpsDbContext(options);
    }

    [Fact]
    public async Task ContainerSizeResolver_GateAlwaysWinsOverYardTaskAndPayload()
    {
        await using var db = CreateDbContext();
        var spot = await db.ParkingSpots.AsNoTracking().FirstOrDefaultAsync(x => x.IsActive);
        if (spot is null) return;

        var testContainer = "SZGT" + Random.Shared.Next(1000000, 9999999);
        var taskId = $"TST-SZ-{Random.Shared.Next(100000, 999999)}";
        var now = DateTimeOffset.UtcNow;

        await db.Tasks.AddAsync(new YardTask
        {
            Id = taskId,
            ClientId = spot.ClientId,
            SiteId = spot.SiteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.ASSIGNED,
            ContainerNo = testContainer,
            ContainerSize = "20FT",
            Source = "GATE",
            Destination = "A-1-A-G",
            Sla = SlaState.ON_TRACK,
            CreatedAt = now,
            CreatedBy = "test-user",
            UpdatedAt = now
        });
        await db.SaveChangesAsync();

        try
        {
            var fakeGateReader = new FakeGateContainerSizeReader(new GateContainerSizeResult("40", "GATE_PASS"));
            var resolver = new ContainerSizeResolver(db, fakeGateReader);

            // Incoming yard event sends wrong "20FT" and task also says "20FT", but GatePass says "40"
            var resolved = await resolver.ResolveForYardEventAsync(
                spot.ClientId, spot.SiteId, testContainer, "20FT", null, CancellationToken.None);

            Assert.Equal(ContainerSize.Ft40, resolved.Size);
            Assert.Equal("GATE_PASS", resolved.Source);
            Assert.True(resolved.OverrodePayloadSize);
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
    public async Task ContainerSizeResolver_WhenGateMissing_UsesYardTaskThenPlacementThenPayload()
    {
        await using var db = CreateDbContext();
        var spot = await db.ParkingSpots.AsNoTracking().FirstOrDefaultAsync(x => x.IsActive);
        if (spot is null) return;

        var testContainer = "SZTK" + Random.Shared.Next(1000000, 9999999);
        var taskId = $"TST-SZT-{Random.Shared.Next(100000, 999999)}";
        var now = DateTimeOffset.UtcNow;

        await db.Tasks.AddAsync(new YardTask
        {
            Id = taskId,
            ClientId = spot.ClientId,
            SiteId = spot.SiteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.ASSIGNED,
            ContainerNo = testContainer,
            ContainerSize = null,
            IsoCode = "45G1",
            Source = "GATE",
            Destination = "A-2-A-G",
            Sla = SlaState.ON_TRACK,
            CreatedAt = now,
            CreatedBy = "test-user",
            UpdatedAt = now
        });
        await db.SaveChangesAsync();

        try
        {
            var resolver = new ContainerSizeResolver(db, NullGateContainerSizeReader.Instance);

            var resolvedFromTask = await resolver.ResolveForYardEventAsync(
                spot.ClientId, spot.SiteId, testContainer, "20FT", null, CancellationToken.None);

            Assert.Equal(ContainerSize.Ft40, resolvedFromTask.Size);
            Assert.Equal("YARD_TASK", resolvedFromTask.Source);
            Assert.True(resolvedFromTask.OverrodePayloadSize);

            // Ad-hoc container with no Gate or Task falls back cleanly to payload
            var unknownContainer = "SZAD" + Random.Shared.Next(1000000, 9999999);
            var resolvedFallback = await resolver.ResolveForYardEventAsync(
                spot.ClientId, spot.SiteId, unknownContainer, "40FT", null, CancellationToken.None);

            Assert.Equal(ContainerSize.Ft40, resolvedFallback.Size);
            Assert.Equal("EVENT_PAYLOAD", resolvedFallback.Source);
            Assert.False(resolvedFallback.OverrodePayloadSize);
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
    public async Task CreateYardEventHandler_IgnoresIncorrectPayloadSize_UsesGate40FtForEvenStackPairing()
    {
        await using var db = CreateDbContext();

        // Pick an adjacent pair of active odd stacks (s, s+2) in same bay/row that are both free
        var spot3 = await db.ParkingSpots
            .FirstOrDefaultAsync(x => x.IsActive && x.Bay == "A" && x.RowCode == "A" && x.StackNumber == 3);
        var spot5 = await db.ParkingSpots
            .FirstOrDefaultAsync(x => x.IsActive && x.Bay == "A" && x.RowCode == "A" && x.StackNumber == 5);

        if (spot3 is null || spot5 is null) return;

        var testContainer = "SZCR" + Random.Shared.Next(1000000, 9999999);
        var resolver = new ContainerSizeResolver(
            db,
            new FakeGateContainerSizeReader(new GateContainerSizeResult("40", "VISIT_CONTAINER")));

        var handler = new CreateYardEventHandler(
            db,
            new FakeRequestContextAccessor(spot3.ClientId, spot3.SiteId, Guid.NewGuid()),
            new FakeImageStorage(),
            sizeResolver: resolver);

        var tDrop = DateTimeOffset.UtcNow;
        var command = new CreateYardEventCommand(
            VisitId: "VISIT-SZ-" + testContainer,
            EventType: "STACKER_DROP",
            DeviceId: "EDGE-STACKER-SZ",
            CapturedAt: tDrop,
            Container: new ContainerInput(testContainer, 0.96, "20FT"), // Deliberately wrong incoming size!
            Event: new EventInput("DROP", tDrop),
            Gps: new GpsInput(spot3.Boundary.Centroid.Y, spot3.Boundary.Centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, tDrop),
            Sensor: null,
            Images: [],
            Sensors: null,
            Tier: "G");

        try
        {
            var result = await handler.Handle(command, CancellationToken.None);

            // Because Gate says 40FT, must pair spot3+spot5 into even stack A-4-A-G instead of A-3-A-G
            Assert.Equal("A-4-A-G", result.ParkingSpot);
            Assert.Equal("4", result.Position);

            db.ChangeTracker.Clear();
            var savedEvent = await db.YardEvents.AsNoTracking().FirstAsync(x => x.Id == result.EventId);
            Assert.Equal(ContainerSize.Ft40, savedEvent.ContainerSize);

            var savedPlacement = await db.ContainerPlacements
                .Include(x => x.Cells)
                .AsNoTracking()
                .FirstAsync(x => x.Id == savedEvent.PlacementId);
            Assert.Equal(ContainerSize.Ft40, savedPlacement.Size);
            Assert.Equal(2, savedPlacement.Cells.Count);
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
            await db.SaveChangesAsync();
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("UNKNOWN")]
    [InlineData("45FT")]
    public void CreateYardEventValidator_AllowsBlankOrNonStandardContainerSize(string payloadSize)
    {
        var validator = new CreateYardEventValidator();
        var command = new CreateYardEventCommand(
            VisitId: "VISIT-VAL-01",
            EventType: "STACKER_DROP",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Container: new ContainerInput("MSCU1234567", 0.95, payloadSize),
            Event: new EventInput("DROP", DateTimeOffset.UtcNow),
            Gps: new GpsInput(18.9037, 73.0468, null, null, null, null, null, null),
            Sensor: null,
            Images: [],
            Tier: "G");

        var result = validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task GateContainerSizeReader_ReadsGateDatabaseWithoutErrors()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:YardOps"] = ConnectionString
            })
            .Build();

        await using var reader = new GateContainerSizeReader(config, NullLogger<GateContainerSizeReader>.Instance);

        // Should query cfs_gate cleanly and return null for an unknown container without throwing
        var missing = await reader.GetAuthoritativeSizeAsync(
            Guid.Empty, Guid.Empty, "NOOP9999999", CancellationToken.None);
        Assert.Null(missing);
    }

    private sealed class FakeGateContainerSizeReader(GateContainerSizeResult? result) : IGateContainerSizeReader
    {
        public Task<GateContainerSizeResult?> GetAuthoritativeSizeAsync(
            Guid clientId, Guid siteId, string containerNumber, CancellationToken ct = default)
            => Task.FromResult(result);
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
}
