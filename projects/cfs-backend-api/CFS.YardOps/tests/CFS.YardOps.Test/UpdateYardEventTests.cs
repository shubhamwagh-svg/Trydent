using CFS.YardOps.Api.Endpoints.YardEvents;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class UpdateYardEventTests
{
    private readonly UpdateYardEventValidator _validator = new();

    [Fact]
    public void Validator_WhenIdProvided_IsValid()
    {
        var command = new UpdateYardEventCommand(
            Id: Guid.NewGuid(),
            SourceEventId: null,
            VisitId: "VISIT-001",
            EventType: "CONTAINER_DROP",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Container: new ContainerInput("MSCU1234567", 0.95, "20FT"),
            Event: new EventInput("DROP", DateTimeOffset.UtcNow),
            Gps: new GpsInput(18.9037, 73.0468, null, null, null, null, null, null),
            Sensor: null,
            Images: null
        );

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validator_WhenSourceEventIdProvided_IsValid()
    {
        var command = new UpdateYardEventCommand(
            Id: null,
            SourceEventId: "AUTO-123456",
            VisitId: "VISIT-001",
            EventType: null,
            DeviceId: null,
            CapturedAt: null,
            Container: null,
            Event: null,
            Gps: null,
            Sensor: null,
            Images: null
        );

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validator_WhenNaturalKeysProvided_IsValid()
    {
        var command = new UpdateYardEventCommand(
            Id: null,
            SourceEventId: null,
            VisitId: "VISIT-001",
            EventType: "CONTAINER_DROP",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Container: new ContainerInput("MSCU1234567", 0.95, "20FT"),
            Event: new EventInput("DROP", DateTimeOffset.UtcNow),
            Gps: null,
            Sensor: null,
            Images: null
        );

        var result = _validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validator_WhenNoIdentifierProvided_HasValidationError()
    {
        var command = new UpdateYardEventCommand(
            Id: null,
            SourceEventId: null,
            VisitId: null,
            EventType: null,
            DeviceId: null,
            CapturedAt: null,
            Container: null,
            Event: null,
            Gps: null,
            Sensor: null,
            Images: null
        );

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x);
    }

    [Fact]
    public void Validator_WhenInvalidContainerNumber_HasValidationError()
    {
        var command = new UpdateYardEventCommand(
            Id: Guid.NewGuid(),
            SourceEventId: null,
            VisitId: null,
            EventType: null,
            DeviceId: null,
            CapturedAt: null,
            Container: new ContainerInput("INVALID_NO", 0.9, "20FT"),
            Event: null,
            Gps: null,
            Sensor: null,
            Images: null
        );

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Container!.ContainerNumber);
    }

    [Fact]
    public void Validator_WhenInvalidContainerSize_HasValidationError()
    {
        var command = new UpdateYardEventCommand(
            Id: Guid.NewGuid(),
            SourceEventId: null,
            VisitId: null,
            EventType: null,
            DeviceId: null,
            CapturedAt: null,
            Container: new ContainerInput("MSCU1234567", 0.9, "50FT"),
            Event: null,
            Gps: null,
            Sensor: null,
            Images: null
        );

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Container!.Size);
    }

    [Fact]
    public void Validator_WhenInvalidEventStatus_HasValidationError()
    {
        var command = new UpdateYardEventCommand(
            Id: Guid.NewGuid(),
            SourceEventId: null,
            VisitId: null,
            EventType: null,
            DeviceId: null,
            CapturedAt: null,
            Container: null,
            Event: new EventInput("INVALID_STATUS", DateTimeOffset.UtcNow),
            Gps: null,
            Sensor: null,
            Images: null
        );

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Event!.EventStatus);
    }

    [Fact]
    public void Validator_WhenInvalidCoordinates_HasValidationError()
    {
        var command = new UpdateYardEventCommand(
            Id: Guid.NewGuid(),
            SourceEventId: null,
            VisitId: null,
            EventType: null,
            DeviceId: null,
            CapturedAt: null,
            Container: null,
            Event: null,
            Gps: new GpsInput(100.0, -200.0, null, null, null, null, null, null),
            Sensor: null,
            Images: null
        );

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Gps!.Latitude);
        result.ShouldHaveValidationErrorFor(x => x.Gps!.Longitude);
    }

    [Fact]
    public void Validator_WhenMoreThan10Images_HasValidationError()
    {
        var images = Enumerable.Range(1, 11)
            .Select(i => new ImageInput($"TYPE_{i}", $"CAM_{i}", DateTimeOffset.UtcNow, "base64"))
            .ToList();

        var command = new UpdateYardEventCommand(
            Id: Guid.NewGuid(),
            SourceEventId: null,
            VisitId: null,
            EventType: null,
            DeviceId: null,
            CapturedAt: null,
            Container: null,
            Event: null,
            Gps: null,
            Sensor: null,
            Images: images
        );

        var result = _validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Images);
    }

    [Fact]
    public void UpdateYardEventRequest_And_Response_MapCorrectly()
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var request = new UpdateYardEventRequest
        {
            Id = id,
            SourceEventId = "AUTO-123",
            VisitId = "VISIT-001",
            EventType = "CONTAINER_DROP",
            DeviceId = "DEV-01",
            CapturedAt = now,
            Container = new ContainerReq
            {
                ContainerNumber = "MSCU1234567",
                ContainerNumberConfidence = 0.99,
                Size = "40FT"
            },
            Event = new EventReq
            {
                EventStatus = "DROP",
                EventTimestamp = now
            },
            Gps = new GpsReq
            {
                Latitude = 18.9037,
                Longitude = 73.0468
            }
        };

        Assert.Equal(id, request.Id);
        Assert.Equal("AUTO-123", request.SourceEventId);
        Assert.Equal("MSCU1234567", request.Container.ContainerNumber);

        var response = new UpdateYardEventResponse(
            id,
            "AUTO-123",
            "MSCU1234567",
            "DROP",
            "B-2-A-1",
            "G",
            "2",
            "Updated",
            now
        );

        Assert.Equal(id, response.EventId);
        Assert.Equal("Updated", response.Status);
        Assert.Equal("B-2-A-1", response.ParkingSpot);
    }

    [Fact]
    public async Task Handler_WhenEventNotFound_ThrowsNotFoundException()
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql("Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require", o => o.UseNetTopologySuite())
            .Options;
        await using var db = new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS sensors_json text;");

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var context = new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid());
        var storage = new FakeImageStorage();
        var handler = new UpdateYardEventHandler(db, context, storage);

        var command = new UpdateYardEventCommand(
            Id: Guid.NewGuid(),
            SourceEventId: null,
            VisitId: "NON_EXISTENT",
            EventType: null,
            DeviceId: null,
            CapturedAt: null,
            Container: null,
            Event: null,
            Gps: null,
            Sensor: null,
            Images: null
        );

        await Assert.ThrowsAsync<CFS.YardOps.Application.Common.NotFoundException>(() => handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public async Task Handler_WhenEventExists_UpdatesMetadataSuccessfully()
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql("Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require", o => o.UseNetTopologySuite())
            .Options;
        await using var db = new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);
        try
        {
            if (!await db.Database.CanConnectAsync()) return;
        }
        catch
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS sensors_json text;");

        var testEvent = new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = Guid.NewGuid(),
            SiteId = Guid.NewGuid(),
            SourceEventId = "TEST-" + Guid.NewGuid().ToString("N"),
            VisitId = "VISIT-" + Guid.NewGuid().ToString("N")[..6],
            EventType = "DROP",
            EventStatus = YardEventStatus.Drop,
            DeviceId = "DEV-TEST-01",
            CapturedAt = DateTimeOffset.UtcNow,
            EventTimestamp = DateTimeOffset.UtcNow,
            ContainerNumber = "TEST" + Random.Shared.Next(1000000, 9999999),
            ContainerConfidence = 0.95,
            ContainerSize = ContainerSize.Ft20,
            GpsPoint = new NetTopologySuite.Geometries.Point(73.0468, 18.9037) { SRID = 4326 }
        };
        await db.YardEvents.AddAsync(testEvent);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        try
        {
            var context = new FakeRequestContextAccessor(testEvent.ClientId, testEvent.SiteId, Guid.NewGuid());
            var storage = new FakeImageStorage();
            var handler = new UpdateYardEventHandler(db, context, storage);

            var updatedVisitId = "UPD-" + Guid.NewGuid().ToString("N")[..6];

            var command = new UpdateYardEventCommand(
                Id: testEvent.Id,
                SourceEventId: null,
                VisitId: updatedVisitId,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: null,
                Gps: null,
                Sensor: null,
                Images: null
            );

            var result = await handler.Handle(command, CancellationToken.None);
            Assert.Equal(testEvent.Id, result.EventId);
            Assert.Equal("Updated", result.Status);

            // Verify in DB using a fresh query
            var reloaded = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(db.YardEvents).FirstAsync(x => x.Id == testEvent.Id);
            Assert.Equal(updatedVisitId, reloaded.VisitId);
        }
        finally
        {
            var toDelete = await db.YardEvents.FirstOrDefaultAsync(x => x.Id == testEvent.Id);
            if (toDelete != null)
            {
                db.YardEvents.Remove(toDelete);
                await db.SaveChangesAsync();
            }
        }
    }

    [Fact]
    public async Task Handler_WhenUpdatingMultiSensors_UpdatesSensorsJsonSuccessfully()
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql("Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require", o => o.UseNetTopologySuite())
            .Options;
        await using var db = new CFS.YardOps.Infrastructure.Data.YardOpsDbContext(options);
        try
        {
            if (!await db.Database.CanConnectAsync()) return;
        }
        catch
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync("ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS sensors_json text;");

        var testEvent = new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = Guid.NewGuid(),
            SiteId = Guid.NewGuid(),
            SourceEventId = "TEST-" + Guid.NewGuid().ToString("N"),
            VisitId = "VISIT-" + Guid.NewGuid().ToString("N")[..6],
            EventType = "DROP",
            EventStatus = YardEventStatus.Drop,
            DeviceId = "DEV-TEST-02",
            CapturedAt = DateTimeOffset.UtcNow,
            EventTimestamp = DateTimeOffset.UtcNow,
            ContainerNumber = "TEST" + Random.Shared.Next(1000000, 9999999),
            ContainerConfidence = 0.95,
            ContainerSize = ContainerSize.Ft20,
            GpsPoint = new NetTopologySuite.Geometries.Point(73.0468, 18.9037) { SRID = 4326 }
        };
        await db.YardEvents.AddAsync(testEvent);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        try
        {
            var context = new FakeRequestContextAccessor(testEvent.ClientId, testEvent.SiteId, Guid.NewGuid());
            var storage = new FakeImageStorage();
            var handler = new UpdateYardEventHandler(db, context, storage);

            var now = DateTimeOffset.UtcNow;
            var updateSensors = new List<SensorInput>
            {
                new("WIREDRAW", "WD-02", 4500, null, null, now, Value: 4500, Unit: "MM"),
                new("INCLINOMETER", "INC-02", null, null, null, now, Pitch: 0.85, Roll: -0.15)
            };

            var command = new UpdateYardEventCommand(
                Id: testEvent.Id,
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
                Sensors: updateSensors
            );

            var result = await handler.Handle(command, CancellationToken.None);
            Assert.NotNull(result);

            var reloaded = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(db.YardEvents).FirstAsync(x => x.Id == testEvent.Id);
            Assert.NotNull(reloaded.SensorsJson);
            Assert.Contains("WIREDRAW", reloaded.SensorsJson);
            Assert.Contains("INCLINOMETER", reloaded.SensorsJson);
        }
        finally
        {
            var toDelete = await db.YardEvents.FirstOrDefaultAsync(x => x.Id == testEvent.Id);
            if (toDelete != null)
            {
                db.YardEvents.Remove(toDelete);
                await db.SaveChangesAsync();
            }
        }
    }

    [Theory]
    [InlineData("{\"Tier\": \"G\"}", "G")]
    [InlineData("{\"Tier\": \"1\"}", "1")]
    [InlineData("{\"Tier\": 2}", "2")]
    [InlineData("{\"Tier\": \"3\"}", "3")]
    public void CreateAndUpdateYardEventRequest_FlexibleTierDeserialization(string json, string expectedTier)
    {
        var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var createReq = System.Text.Json.JsonSerializer.Deserialize<CFS.YardOps.Api.Endpoints.YardEvents.CreateYardEventRequest>(json, options);
        Assert.NotNull(createReq);
        Assert.Equal(expectedTier, createReq.Tier);

        var updateReq = System.Text.Json.JsonSerializer.Deserialize<CFS.YardOps.Api.Endpoints.YardEvents.UpdateYardEventRequest>(json, options);
        Assert.NotNull(updateReq);
        Assert.Equal(expectedTier, updateReq.Tier);
    }

    [Fact]
    public void CreateAndUpdateYardEventRequest_SensorsArrayDeserialization_Succeeds()
    {
        var json = """
        {
            "Tier": "G",
            "Sensors": [
                {
                    "SensorType": "ULTRASONIC",
                    "SensorId": "US-01",
                    "DistanceMm": 2450.5,
                    "PickupDetected": false,
                    "DropDetected": true,
                    "Pitch": 1.25,
                    "Roll": -0.42,
                    "TiltAngle": 1.32,
                    "Value": 2450.5,
                    "Unit": "MM"
                }
            ]
        }
        """;

        var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var createReq = System.Text.Json.JsonSerializer.Deserialize<CFS.YardOps.Api.Endpoints.YardEvents.CreateYardEventRequest>(json, options);
        Assert.NotNull(createReq);
        Assert.NotNull(createReq.Sensors);
        Assert.Single(createReq.Sensors);
        Assert.Equal("ULTRASONIC", createReq.Sensors[0].SensorType);
        Assert.Equal("US-01", createReq.Sensors[0].SensorId);
        Assert.True(createReq.Sensors[0].DropDetected);

        var updateReq = System.Text.Json.JsonSerializer.Deserialize<CFS.YardOps.Api.Endpoints.YardEvents.UpdateYardEventRequest>(json, options);
        Assert.NotNull(updateReq);
        Assert.NotNull(updateReq.Sensors);
        Assert.Single(updateReq.Sensors);
        Assert.Equal("ULTRASONIC", updateReq.Sensors[0].SensorType);
    }

    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId, Guid userId) : CFS.YardOps.Application.Abstractions.IRequestContextAccessor
    {
        public CFS.YardOps.Application.Abstractions.RequestContext GetRequiredContext() => new(userId, clientId, siteId);
    }

    private sealed class FakeImageStorage : CFS.YardOps.Application.Abstractions.IImageStorage
    {
        public List<CFS.YardOps.Application.Abstractions.ImageUpload> Uploads { get; } = [];
        public Task<CFS.YardOps.Application.Abstractions.StoredImage> UploadAsync(CFS.YardOps.Application.Abstractions.ImageUpload request, CancellationToken ct)
        {
            Uploads.Add(request);
            return Task.FromResult(new CFS.YardOps.Application.Abstractions.StoredImage("test/key.jpg", "https://storage.local/test.jpg", "image/jpeg", 1024));
        }
        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    }
}
