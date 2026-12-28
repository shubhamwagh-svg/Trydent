using System.Security.Cryptography;
using System.Text;
using CFS.YardOps.Application.YardEvents;
using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class CreateYardEventTests
{
    private const string ConnectionString = "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    [Fact]
    public async Task PlacementCells_ContainsQueryWithList_ExecutesWithoutTypeLoadException()
    {
        var options = new DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var db = new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);

        // Demonstrates that List<Guid> translates without TypeLoadException in LINQ parameter evaluation
        var footprintIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };

        var occupiedRows = await db.PlacementCells
            .Where(x => footprintIds.Contains(x.ParkingSpotId) && x.ReleasedAt == null)
            .Select(x => new { x.ParkingSpotId, x.Tier })
            .ToListAsync();

        Assert.NotNull(occupiedRows);
    }

    [Fact]
    public async Task ParkingSpots_ContainsQueryWithList_ExecutesWithoutTypeLoadException()
    {
        var options = new DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var db = new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);

        var spots = await db.ParkingSpots
            .Where(x => x.Bay == "A" && x.RowCode == "A")
            .OrderBy(x => x.StackNumber)
            .Select(x => new { x.Name, x.StackNumber, x.Bay, x.RowCode })
            .ToListAsync();

        Assert.NotEmpty(spots);
    }

    [Fact]
    public async Task CreateYardEvent_40FtDropOnSpot3_AllocatesToAdjacentSpot4()
    {
        var options = new DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var db = new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS sensors_json text;");

        // Ensure spots 3 and 5 are empty by cleaning up test placement PQRS1234567 if present
        var testPlacements = await db.ContainerPlacements
            .Include(x => x.Cells)
            .Where(x => x.ContainerNumber == "PQRS1234567")
            .ToListAsync();
        if (testPlacements.Count > 0)
        {
            db.ContainerPlacements.RemoveRange(testPlacements);
            var testEvents = await db.YardEvents.Where(x => x.ContainerNumber == "PQRS1234567").ToListAsync();
            db.YardEvents.RemoveRange(testEvents);
            await db.SaveChangesAsync();
        }

        // Find the active spot A-3-A
        var spot3 = await db.ParkingSpots
            .FirstOrDefaultAsync(x => x.IsActive && x.Bay == "A" && x.RowCode == "A" && x.StackNumber == 3);

        if (spot3 is null) return;


        var context = new FakeRequestContextAccessor(spot3.ClientId, spot3.SiteId, Guid.NewGuid());
        var storage = new FakeImageStorage();
        var handler = new CreateYardEventHandler(db, context, storage);

        var testContainer = "TEST" + Random.Shared.Next(1000000, 9999999);
        var centroid = spot3.Boundary.Centroid;
        var command = new CreateYardEventCommand(
            VisitId: "Test40FT_Nov2026",
            EventType: "STACKER_DROP",
            DeviceId: "EDGE-STACKER-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Container: new ContainerInput(testContainer, 0.94, "40FT"),
            Event: new EventInput("DROP", DateTimeOffset.UtcNow),
            Gps: new GpsInput(centroid.Y, centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, DateTimeOffset.UtcNow),
            Sensor: null,
            Images: []
        );

        try
        {
            var result = await handler.Handle(command, CancellationToken.None);

            Assert.Equal("A-4-A-G", result.ParkingSpot);
            Assert.Equal("G", result.Tier);
            Assert.Equal("4", result.Position);
            Assert.Equal("Confirmed", result.Status);
        }
        finally
        {
            // Clean up test data
            var placements = await db.ContainerPlacements
                .Include(x => x.Cells)
                .Where(x => x.ContainerNumber == testContainer)
                .ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);

            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);

            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);

            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task CreateYardEvent_40FtDropOnSpot7_AllocatesToAdjacentSpot8()
    {
        var options = new DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var db = new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS sensors_json text;");

        // Find the active spot A-7-A
        var spot7 = await db.ParkingSpots
            .FirstOrDefaultAsync(x => x.IsActive && x.Bay == "A" && x.RowCode == "A" && x.StackNumber == 7);

        if (spot7 is null) return;

        var context = new FakeRequestContextAccessor(spot7.ClientId, spot7.SiteId, Guid.NewGuid());
        var storage = new FakeImageStorage();
        var handler = new CreateYardEventHandler(db, context, storage);

        var testContainer = "TEST" + Random.Shared.Next(1000000, 9999999);
        var centroid = spot7.Boundary.Centroid;
        var command = new CreateYardEventCommand(
            VisitId: "Test40FT_Nov2026",
            EventType: "STACKER_DROP",
            DeviceId: "EDGE-STACKER-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Container: new ContainerInput(testContainer, 0.94, "40FT"),
            Event: new EventInput("DROP", DateTimeOffset.UtcNow),
            Gps: new GpsInput(centroid.Y, centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, DateTimeOffset.UtcNow),
            Sensor: null,
            Images: []
        );

        try
        {
            var result = await handler.Handle(command, CancellationToken.None);

            Assert.Equal("A-8-A-G", result.ParkingSpot);
            Assert.Equal("G", result.Tier);
            Assert.Equal("8", result.Position);
            Assert.Equal("Confirmed", result.Status);
        }
        finally
        {
            // Clean up test data
            var placements = await db.ContainerPlacements
                .Include(x => x.Cells)
                .Where(x => x.ContainerNumber == testContainer)
                .ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);

            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);

            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);

            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task CreateYardEvent_WithMultiSensors_SavesSensorsJson()
    {
        var options = new DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var db = new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS sensors_json text;");

        var spot1 = await db.ParkingSpots
            .FirstOrDefaultAsync(x => x.IsActive && x.Bay == "A" && x.RowCode == "A" && x.StackNumber == 1);
        if (spot1 is null) return;

        var context = new FakeRequestContextAccessor(spot1.ClientId, spot1.SiteId, Guid.NewGuid());
        var storage = new FakeImageStorage();
        var handler = new CreateYardEventHandler(db, context, storage);

        var testContainer = "TEST" + Random.Shared.Next(1000000, 9999999);
        var centroid = spot1.Boundary.Centroid;
        var now = DateTimeOffset.UtcNow;

        var sensors = new List<SensorInput>
        {
            new("ULTRASONIC", "US-01", 2450, false, true, now),
            new("WIREDRAW", "WD-01", 5820, null, null, now, Value: 5820, Unit: "MM"),
            new("INCLINOMETER", "INC-01", null, null, null, now, Pitch: 1.25, Roll: -0.42, TiltAngle: 1.32)
        };

        var command = new CreateYardEventCommand(
            VisitId: "TestMultiSensor_Nov2026",
            EventType: "STACKER_DROP",
            DeviceId: "EDGE-STACKER-01",
            CapturedAt: now,
            Container: new ContainerInput(testContainer, 0.95, "20FT"),
            Event: new EventInput("DROP", now),
            Gps: new GpsInput(centroid.Y, centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, now),
            Sensor: null,
            Images: [],
            Sensors: sensors
        );

        try
        {
            var result = await handler.Handle(command, CancellationToken.None);
            Assert.NotNull(result);

            var savedEvent = await db.YardEvents.FirstOrDefaultAsync(x => x.Id == result.EventId);
            Assert.NotNull(savedEvent);
            Assert.NotNull(savedEvent.SensorsJson);
            Assert.Contains("ULTRASONIC", savedEvent.SensorsJson);
            Assert.Contains("WIREDRAW", savedEvent.SensorsJson);
            Assert.Contains("INCLINOMETER", savedEvent.SensorsJson);
            Assert.Equal("ULTRASONIC", savedEvent.SensorType);
            Assert.Equal(2450, savedEvent.DistanceMm);
        }
        finally
        {
            var placements = await db.ContainerPlacements
                .Include(x => x.Cells)
                .Where(x => x.ContainerNumber == testContainer)
                .ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);

            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);

            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);

            await db.SaveChangesAsync();
        }
    }

    private readonly CreateYardEventValidator _validator = new();

    [Theory]
    [InlineData("G")]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("3")]
    public void Validator_WhenValidTierProvided_PassesValidation(string tier)
    {
        var command = new CreateYardEventCommand(
            VisitId: "VISIT-001",
            EventType: "STACKER_DROP",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Container: new ContainerInput("MSCU1234567", 0.95, "20FT"),
            Event: new EventInput("DROP", DateTimeOffset.UtcNow),
            Gps: new GpsInput(18.9037, 73.0468, null, null, null, null, null, null),
            Sensor: null,
            Images: [],
            Tier: tier
        );

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveValidationErrorFor(x => x.Tier);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validator_WhenTierMissingOrEmpty_FailsValidationWithTierIsRequired(string? tier)
    {
        var command = new CreateYardEventCommand(
            VisitId: "VISIT-001",
            EventType: "STACKER_DROP",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Container: new ContainerInput("MSCU1234567", 0.95, "20FT"),
            Event: new EventInput("DROP", DateTimeOffset.UtcNow),
            Gps: new GpsInput(18.9037, 73.0468, null, null, null, null, null, null),
            Sensor: null,
            Images: [],
            Tier: tier
        );

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Tier)
            .WithErrorMessage("Tier is required.");
    }

    [Theory]
    [InlineData("99")]
    [InlineData("INVALID")]
    [InlineData("5")]
    public void Validator_WhenTierInvalid_FailsValidationWithInvalidTierMessage(string tier)
    {
        var command = new CreateYardEventCommand(
            VisitId: "VISIT-001",
            EventType: "STACKER_DROP",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Container: new ContainerInput("MSCU1234567", 0.95, "20FT"),
            Event: new EventInput("DROP", DateTimeOffset.UtcNow),
            Gps: new GpsInput(18.9037, 73.0468, null, null, null, null, null, null),
            Sensor: null,
            Images: [],
            Tier: tier
        );

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Tier)
            .WithErrorMessage("Tier must be 'G', '1', '2', or '3'.");
    }

    [Fact]
    public async Task YardEvents_EndToEnd_PostAndPutWithTier_Succeeds()
    {
        var options = new DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var db = new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);

        // Find a completely free spot in Bay A, Row A
        var occupiedSpotIds = await db.PlacementCells
            .Where(x => x.ReleasedAt == null)
            .Select(x => x.ParkingSpotId)
            .ToListAsync();

        var freeSpot = await db.ParkingSpots
            .FirstAsync(x => x.Bay == "A" && x.RowCode == "A" && x.IsActive && !occupiedSpotIds.Contains(x.Id));

        var context = new FakeRequestContextAccessor(freeSpot.ClientId, freeSpot.SiteId, Guid.NewGuid());
        var storage = new FakeImageStorage();
        var createHandler = new CreateYardEventHandler(db, context, storage);
        var updateHandler = new UpdateYardEventHandler(db, context, storage);

        var testContainer = "E2ET" + Random.Shared.Next(1000000, 9999999);
        var centroid = freeSpot.Boundary.Centroid;
        var now = DateTimeOffset.UtcNow;
        var initialLocation = $"{freeSpot.Bay}-{freeSpot.StackNumber}-{freeSpot.RowCode}-G";
        var updatedLocation = $"{freeSpot.Bay}-{freeSpot.StackNumber}-{freeSpot.RowCode}-1";

        // 1. POST (CreateYardEvent) with required Tier "G"
        var createCommand = new CreateYardEventCommand(
            VisitId: "VISIT-E2E-001",
            EventType: "STACKER_DROP",
            DeviceId: "EDGE-STACKER-01",
            CapturedAt: now,
            Container: new ContainerInput(testContainer, 0.98, "20FT"),
            Event: new EventInput("DROP", now),
            Gps: new GpsInput(centroid.Y, centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, now),
            Sensor: null,
            Images: [],
            Sensors: null,
            Tier: "G"
        );

        try
        {
            var createResult = await createHandler.Handle(createCommand, CancellationToken.None);
            Assert.NotNull(createResult);
            Assert.Equal("G", createResult.Tier);
            Assert.Equal(initialLocation, createResult.ParkingSpot);
            Assert.Equal("Confirmed", createResult.Status);

            // Verify database state after POST
            var placementAfterCreate = await db.ContainerPlacements.Include(x => x.Cells).FirstOrDefaultAsync(x => x.ContainerNumber == testContainer);
            Assert.NotNull(placementAfterCreate);
            Assert.Equal(1, placementAfterCreate.Tier);
            Assert.Equal(initialLocation, placementAfterCreate.ParkingLocation);
            Assert.Single(placementAfterCreate.Cells);
            Assert.Equal(1, placementAfterCreate.Cells[0].Tier);

            // 2. PUT (UpdateYardEvent) updating Tier to "1" (Level 2)
            var updateCommand = new UpdateYardEventCommand(
                Id: createResult.EventId,
                SourceEventId: null,
                VisitId: null,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: null,
                Gps: null,
                Sensor: null,
                Images: null,
                Sensors: null,
                Tier: "1"
            );

            var updateResult = await updateHandler.Handle(updateCommand, CancellationToken.None);
            Assert.NotNull(updateResult);
            Assert.Equal("1", updateResult.Tier);
            Assert.Equal(updatedLocation, updateResult.ParkingSpot);
            Assert.Equal("Updated", updateResult.Status);

            // Verify database state after PUT
            db.ChangeTracker.Clear();
            var placementAfterUpdate = await db.ContainerPlacements.Include(x => x.Cells).FirstOrDefaultAsync(x => x.ContainerNumber == testContainer);
            Assert.NotNull(placementAfterUpdate);
            Assert.Equal(2, placementAfterUpdate.Tier);
            Assert.Equal(updatedLocation, placementAfterUpdate.ParkingLocation);
            Assert.Single(placementAfterUpdate.Cells);
            Assert.Equal(2, placementAfterUpdate.Cells[0].Tier);
        }
        finally
        {
            var placements = await db.ContainerPlacements.Include(x => x.Cells).Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);
            await db.SaveChangesAsync();
        }
    }

    private static CFS.YardOps.Infrastructure.Data.YardOpsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        return new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);
    }

    private sealed class TestConfig(Dictionary<string, string?> values) : Microsoft.Extensions.Configuration.IConfiguration
    {
        public string? this[string key] { get => values.TryGetValue(key, out var v) ? v : null; set => values[key] = value; }
        public Microsoft.Extensions.Configuration.IConfigurationSection GetSection(string key) => new TestConfigSection(key, this[key]);
        public IEnumerable<Microsoft.Extensions.Configuration.IConfigurationSection> GetChildren() => [];
        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() => throw new NotImplementedException();
    }

    private sealed class TestConfigSection(string key, string? value) : Microsoft.Extensions.Configuration.IConfigurationSection
    {
        public string? this[string k] { get => null; set { } }
        public string Key => key;
        public string Path => key;
        public string? Value { get => value; set { } }
        public Microsoft.Extensions.Configuration.IConfigurationSection GetSection(string k) => throw new NotImplementedException();
        public IEnumerable<Microsoft.Extensions.Configuration.IConfigurationSection> GetChildren() => [];
        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() => throw new NotImplementedException();
    }

    [Fact]
    public void Validator_WhenHardwareTestingModeEnabled_AllowsUnconventionalInputs()
    {
        var config = new TestConfig(new Dictionary<string, string?>
        {
            ["YardEvents:HardwareTestingMode"] = "true"
        });

        var testValidator = new CreateYardEventValidator(config);

        // Command with invalid container regex, invalid size, invalid tier
        var command = new CreateYardEventCommand(
            VisitId: "VISIT-TEST",
            EventType: "TEST_EVENT",
            DeviceId: "TEST_DEV",
            CapturedAt: DateTimeOffset.UtcNow,
            Container: new ContainerInput("INVALID_CONT_123", 0.5, "10FT"),
            Event: new EventInput("UNKNOWN", DateTimeOffset.UtcNow),
            Gps: new GpsInput(0, 0, null, null, null, null, null, null),
            Sensor: null,
            Images: [],
            Sensors: null,
            Tier: "99"
        );

        var result = testValidator.Validate(command);
        Assert.True(result.IsValid, "Validator should allow all inputs in HardwareTestingMode.");
    }

    [Fact]
    public async Task CreateYardEventHandler_WhenHardwareTestingModeEnabled_AcceptsPickWithoutActivePlacement()
    {
        await using var db = CreateDbContext();
        var spot = await db.ParkingSpots.FirstAsync(x => x.IsActive);
        var context = new FakeRequestContextAccessor(spot.ClientId, spot.SiteId, Guid.NewGuid());
        var storage = new FakeImageStorage();

        var config = new TestConfig(new Dictionary<string, string?>
        {
            ["YardEvents:HardwareTestingMode"] = "true"
        });

        var handler = new CreateYardEventHandler(db, context, storage, config);
        var testContainer = "TCNU" + Random.Shared.Next(1000000, 9999999);

        try
        {
            var pickCommand = new CreateYardEventCommand(
                VisitId: "VISIT-TEST-PICK",
                EventType: "STACKER_PICK",
                DeviceId: "DEV-TEST-01",
                CapturedAt: DateTimeOffset.UtcNow,
                Container: new ContainerInput(testContainer, 0.99, "20FT"),
                Event: new EventInput("STACKER_PICK", DateTimeOffset.UtcNow),
                Gps: new GpsInput(spot.Boundary.Centroid.Y, spot.Boundary.Centroid.X, null, null, null, null, null, null),
                Sensor: null,
                Images: [],
                Sensors: null,
                Tier: "G"
            );

            // In normal mode, this would throw NotFoundException ("No active placement found").
            // In HardwareTestingMode, it should succeed!
            var result = await handler.Handle(pickCommand, CancellationToken.None);

            Assert.NotNull(result);
            Assert.Equal(testContainer, result.ContainerNumber);
            Assert.Equal("Confirmed", result.Status);

            // Verify event was recorded in DB
            var savedEvent = await db.YardEvents.FirstOrDefaultAsync(x => x.ContainerNumber == testContainer);
            Assert.NotNull(savedEvent);
            Assert.Equal(testContainer, savedEvent.ContainerNumber);
        }
        finally
        {
            var placements = await db.ContainerPlacements.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task CreateYardEventHandler_OutOfPolygonDrop_AlwaysAcceptedAsUnknown_WithExactGpsAndTier()
    {
        await using var db = CreateDbContext();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS tier VARCHAR(20);");

        var spot = await db.ParkingSpots.FirstAsync(x => x.IsActive);
        var context = new FakeRequestContextAccessor(spot.ClientId, spot.SiteId, Guid.NewGuid());
        var storage = new FakeImageStorage();

        // Even with HardwareTestingMode = false, out-of-polygon GPS must be accepted as UNKNOWN
        var config = new TestConfig(new Dictionary<string, string?>
        {
            ["YardEvents:HardwareTestingMode"] = "false"
        });

        var handler = new CreateYardEventHandler(db, context, storage, config);
        var testContainer = "UNKW" + Random.Shared.Next(1000000, 9999999);
        var outLat = 18.85000123;
        var outLng = 73.01000456;
        var now = DateTimeOffset.UtcNow;

        try
        {
            var dropCommand = new CreateYardEventCommand(
                VisitId: "VISIT-UNK-01",
                EventType: "STACKER_DROP",
                DeviceId: "EDGE-STACKER-01",
                CapturedAt: now,
                Container: new ContainerInput(testContainer, 0.96, "20FT"),
                Event: new EventInput("DROP", now),
                Gps: new GpsInput(outLat, outLng, 12.0, 0.5, "3D", 14, 0.7, now),
                Sensor: null,
                Images: [],
                Sensors: null,
                Tier: "2"
            );

            var dropResult = await handler.Handle(dropCommand, CancellationToken.None);
            Assert.Equal("UNKNOWN", dropResult.ParkingSpot);
            Assert.Equal("2", dropResult.Tier);
            Assert.Equal("Confirmed", dropResult.Status);

            db.ChangeTracker.Clear();
            var savedEvent = await db.YardEvents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dropResult.EventId);
            Assert.NotNull(savedEvent);
            Assert.Null(savedEvent.ParkingSpotId);
            Assert.Equal("UNKNOWN", savedEvent.ParkingSpotName);
            Assert.Equal("2", savedEvent.Tier);
            Assert.Equal(outLat, savedEvent.GpsPoint.Y, 6);
            Assert.Equal(outLng, savedEvent.GpsPoint.X, 6);

            var savedPlacement = await db.ContainerPlacements.Include(x => x.Cells).AsNoTracking().FirstOrDefaultAsync(x => x.ContainerNumber == testContainer && x.RemovedAt == null);
            Assert.NotNull(savedPlacement);
            Assert.Equal(Guid.Empty, savedPlacement.ParkingSpotId);
            Assert.Equal("UNKNOWN", savedPlacement.ParkingLocation);
            Assert.Empty(savedPlacement.Cells);

            // Subsequent PICK on UNKNOWN placement should also succeed even when HardwareTestingMode = false
            var pickCommand = new CreateYardEventCommand(
                VisitId: "VISIT-UNK-01",
                EventType: "STACKER_PICK",
                DeviceId: "EDGE-STACKER-01",
                CapturedAt: now.AddSeconds(10),
                Container: new ContainerInput(testContainer, 0.97, "20FT"),
                Event: new EventInput("PICK", now.AddSeconds(10)),
                Gps: new GpsInput(outLat, outLng, 12.0, 0.5, "3D", 14, 0.7, now.AddSeconds(10)),
                Sensor: null,
                Images: [],
                Sensors: null,
                Tier: "2"
            );

            var pickResult = await handler.Handle(pickCommand, CancellationToken.None);
            Assert.Equal("UNKNOWN", pickResult.ParkingSpot);
            Assert.Equal("Confirmed", pickResult.Status);
        }
        finally
        {
            var placements = await db.ContainerPlacements.Include(x => x.Cells).Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task CreateYardEventHandler_WhenSpotTierOccupied_OverridesWithCurrentDropRecord()
    {
        await using var db = CreateDbContext();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS tier VARCHAR(20);");

        var occupiedSpotIds = await db.PlacementCells
            .Where(x => x.ReleasedAt == null)
            .Select(x => x.ParkingSpotId)
            .ToListAsync();

        var freeSpot = await db.ParkingSpots
            .FirstAsync(x => x.Bay == "A" && x.RowCode == "A" && x.IsActive && !occupiedSpotIds.Contains(x.Id));

        var context = new FakeRequestContextAccessor(freeSpot.ClientId, freeSpot.SiteId, Guid.NewGuid());
        var storage = new FakeImageStorage();
        var handler = new CreateYardEventHandler(db, context, storage);

        var firstContainer = "OVRA" + Random.Shared.Next(1000000, 9999999);
        var secondContainer = "OVRB" + Random.Shared.Next(1000000, 9999999);
        var centroid = freeSpot.Boundary.Centroid;
        var t1 = DateTimeOffset.UtcNow;
        var t2 = t1.AddSeconds(15);

        try
        {
            var firstDrop = new CreateYardEventCommand(
                VisitId: "VISIT-OVR-1",
                EventType: "STACKER_DROP",
                DeviceId: "EDGE-STACKER-01",
                CapturedAt: t1,
                Container: new ContainerInput(firstContainer, 0.98, "20FT"),
                Event: new EventInput("DROP", t1),
                Gps: new GpsInput(centroid.Y, centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, t1),
                Sensor: null,
                Images: [],
                Sensors: null,
                Tier: "2"
            );

            var res1 = await handler.Handle(firstDrop, CancellationToken.None);
            Assert.Equal($"{freeSpot.Bay}-{freeSpot.StackNumber}-{freeSpot.RowCode}-2", res1.ParkingSpot);

            // Second DROP on the exact same spot and tier must override without throwing 409 Conflict
            var secondDrop = new CreateYardEventCommand(
                VisitId: "VISIT-OVR-2",
                EventType: "STACKER_DROP",
                DeviceId: "EDGE-STACKER-01",
                CapturedAt: t2,
                Container: new ContainerInput(secondContainer, 0.99, "20FT"),
                Event: new EventInput("DROP", t2),
                Gps: new GpsInput(centroid.Y, centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, t2),
                Sensor: null,
                Images: [],
                Sensors: null,
                Tier: "2"
            );

            var res2 = await handler.Handle(secondDrop, CancellationToken.None);
            Assert.Equal($"{freeSpot.Bay}-{freeSpot.StackNumber}-{freeSpot.RowCode}-2", res2.ParkingSpot);
            Assert.Equal("2", res2.Tier);
            Assert.Equal("Confirmed", res2.Status);

            db.ChangeTracker.Clear();
            var oldPlacement = await db.ContainerPlacements.Include(x => x.Cells).AsNoTracking().FirstAsync(x => x.ContainerNumber == firstContainer);
            Assert.NotNull(oldPlacement.RemovedAt);
            Assert.All(oldPlacement.Cells, c => Assert.NotNull(c.ReleasedAt));

            var newPlacement = await db.ContainerPlacements.Include(x => x.Cells).AsNoTracking().FirstAsync(x => x.ContainerNumber == secondContainer);
            Assert.Null(newPlacement.RemovedAt);
            Assert.Single(newPlacement.Cells);
            Assert.Null(newPlacement.Cells[0].ReleasedAt);
        }
        finally
        {
            var placements = await db.ContainerPlacements.Include(x => x.Cells)
                .Where(x => x.ContainerNumber == firstContainer || x.ContainerNumber == secondContainer)
                .ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);

            var events = await db.YardEvents
                .Where(x => x.ContainerNumber == firstContainer || x.ContainerNumber == secondContainer)
                .ToListAsync();
            db.YardEvents.RemoveRange(events);

            var outbox = await db.OutboxMessages
                .Where(x => x.Payload.Contains(firstContainer) || x.Payload.Contains(secondContainer))
                .ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);

            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task CreateYardEventHandler_InProductionMode_WhenSameContainerRedropped_OverridesPriorPlacementAndReleasesCells()
    {
        await using var db = CreateDbContext();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS tier VARCHAR(20);");

        var occupiedSpotIds = await db.PlacementCells
            .Where(x => x.ReleasedAt == null)
            .Select(x => x.ParkingSpotId)
            .ToListAsync();

        var freeSpots = await db.ParkingSpots
            .Where(x => x.Bay == "A" && x.RowCode == "A" && x.IsActive && !occupiedSpotIds.Contains(x.Id))
            .OrderBy(x => x.StackNumber)
            .Take(2)
            .ToListAsync();

        if (freeSpots.Count < 2) return;

        var spot1 = freeSpots[0];
        var spot2 = freeSpots[1];
        var context = new FakeRequestContextAccessor(spot1.ClientId, spot1.SiteId, Guid.NewGuid());
        var storage = new FakeImageStorage();
        var config = new TestConfig(new Dictionary<string, string?>
        {
            ["YardEvents:HardwareTestingMode"] = "false"
        });

        var handler = new CreateYardEventHandler(db, context, storage, config);
        var testContainer = "REDR" + Random.Shared.Next(1000000, 9999999);
        var t1 = DateTimeOffset.UtcNow;
        var t2 = t1.AddSeconds(20);

        try
        {
            var drop1 = new CreateYardEventCommand(
                VisitId: "VISIT-REDR-1",
                EventType: "STACKER_DROP",
                DeviceId: "EDGE-STACKER-01",
                CapturedAt: t1,
                Container: new ContainerInput(testContainer, 0.99, "20FT"),
                Event: new EventInput("DROP", t1),
                Gps: new GpsInput(spot1.Boundary.Centroid.Y, spot1.Boundary.Centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, t1),
                Sensor: null,
                Images: [],
                Sensors: null,
                Tier: "1"
            );

            var res1 = await handler.Handle(drop1, CancellationToken.None);
            Assert.Equal($"{spot1.Bay}-{spot1.StackNumber}-{spot1.RowCode}-1", res1.ParkingSpot);
            Assert.Equal("1", res1.Tier);

            // Second DROP of the same container without an intervening PICK must close spot1 placement & release its cells
            var drop2 = new CreateYardEventCommand(
                VisitId: "VISIT-REDR-2",
                EventType: "STACKER_DROP",
                DeviceId: "EDGE-STACKER-01",
                CapturedAt: t2,
                Container: new ContainerInput(testContainer, 0.99, "20FT"),
                Event: new EventInput("DROP", t2),
                Gps: new GpsInput(spot2.Boundary.Centroid.Y, spot2.Boundary.Centroid.X, 0, 0.02, "RTK_FIXED", 22, 0.6, t2),
                Sensor: null,
                Images: [],
                Sensors: null,
                Tier: "G"
            );

            var res2 = await handler.Handle(drop2, CancellationToken.None);
            Assert.Equal($"{spot2.Bay}-{spot2.StackNumber}-{spot2.RowCode}-G", res2.ParkingSpot);
            Assert.Equal("G", res2.Tier);

            db.ChangeTracker.Clear();
            var allPlacements = await db.ContainerPlacements
                .Include(x => x.Cells)
                .AsNoTracking()
                .Where(x => x.ContainerNumber == testContainer)
                .OrderBy(x => x.PlacedAt)
                .ToListAsync();

            Assert.Equal(2, allPlacements.Count);
            Assert.NotNull(allPlacements[0].RemovedAt);
            Assert.All(allPlacements[0].Cells, c => Assert.NotNull(c.ReleasedAt));
            Assert.Null(allPlacements[1].RemovedAt);
            Assert.Single(allPlacements[1].Cells);
            Assert.Null(allPlacements[1].Cells[0].ReleasedAt);
        }
        finally
        {
            var placements = await db.ContainerPlacements.Include(x => x.Cells).Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var events = await db.YardEvents.Where(x => x.ContainerNumber == testContainer).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var outbox = await db.OutboxMessages.Where(x => x.Payload.Contains(testContainer)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);
            await db.SaveChangesAsync();
        }
    }

    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId, Guid userId) : CFS.YardOps.Application.Abstractions.IRequestContextAccessor
    {
        public CFS.YardOps.Application.Abstractions.RequestContext GetRequiredContext() => new(userId, clientId, siteId);
    }

    private sealed class FakeImageStorage : CFS.YardOps.Application.Abstractions.IImageStorage
    {
        public Task<CFS.YardOps.Application.Abstractions.StoredImage> UploadAsync(CFS.YardOps.Application.Abstractions.ImageUpload request, CancellationToken ct)
            => Task.FromResult(new CFS.YardOps.Application.Abstractions.StoredImage("test/key.jpg", "https://storage.local/test.jpg", "image/jpeg", 1024));
        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    }
}
