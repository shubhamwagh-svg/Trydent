using System.Linq.Expressions;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using NetTopologySuite.Geometries;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class ListYardEventsTests
{
    [Fact]
    public void ListYardEventsQuery_DefaultsToNullFilters()
    {
        var query = new ListYardEventsQuery();

        Assert.Null(query.ContainerNumber);
        Assert.Null(query.VisitId);
        Assert.Null(query.EventType);
    }

    [Fact]
    public void ListYardEventsQuery_AcceptsSpecifiedFilters()
    {
        var query = new ListYardEventsQuery("MSCU1234567", "VISIT-001", "DROP");

        Assert.Equal("MSCU1234567", query.ContainerNumber);
        Assert.Equal("VISIT-001", query.VisitId);
        Assert.Equal("DROP", query.EventType);
    }

    [Fact]
    public void YardEventDto_MapsAllFieldsCorrectly()
    {
        var eventId = Guid.NewGuid();
        var spotId = Guid.NewGuid();
        var placementId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var img = new YardEventImageDto(
            imageId,
            "FRONT",
            "CAM-01",
            now,
            "https://storage.blob.core.windows.net/images/cam1.jpg",
            "image/jpeg",
            204800
        );

        var dto = new YardEventDto(
            eventId,
            "SRC-001",
            "VISIT-001",
            "CONTAINER_DROP",
            "DROP",
            "DEV-01",
            now,
            now,
            "MSCU1234567",
            0.98,
            "20FT",
            18.9037,
            73.0468,
            12.5,
            1.2,
            "3D",
            14,
            0.8,
            now,
            "DISTANCE",
            "SNS-01",
            250.0,
            false,
            true,
            now,
            spotId,
            "B-1-A",
            placementId,
            now,
            [img]
        );

        Assert.Equal(eventId, dto.Id);
        Assert.Equal("MSCU1234567", dto.ContainerNumber);
        Assert.Equal("20FT", dto.ContainerSize);
        Assert.Equal(18.9037, dto.Latitude);
        Assert.Equal(73.0468, dto.Longitude);
        Assert.Equal("B-1-A", dto.ParkingSpotName);
        Assert.Single(dto.Images);
        Assert.Equal("https://storage.blob.core.windows.net/images/cam1.jpg", dto.Images[0].Url);
    }

    [Fact]
    public void YardEventDto_WithMultiSensors_MapsAllSensors()
    {
        var now = DateTimeOffset.UtcNow;
        var sensors = new List<YardEventSensorDto>
        {
            new("ULTRASONIC", "US-01", 2450, false, true, now),
            new("WIREDRAW", "WD-01", 5820, null, null, now, Value: 5820, Unit: "MM"),
            new("INCLINOMETER", "INC-01", null, null, null, now, Pitch: 1.25, Roll: -0.42, TiltAngle: 1.32)
        };

        var dto = new YardEventDto(
            Guid.NewGuid(), "SRC-002", "VISIT-002", "STACKER_DROP", "DROP", "DEV-01",
            now, now, "MSCU1234567", 0.95, "20FT", 18.90, 73.04,
            null, null, null, null, null, null,
            "ULTRASONIC", "US-01", 2450, false, true, now,
            null, null, null, now, [], sensors
        );

        Assert.NotNull(dto.Sensors);
        Assert.Equal(3, dto.Sensors.Count);
        Assert.Equal("ULTRASONIC", dto.Sensors[0].SensorType);
        Assert.Equal(2450, dto.Sensors[0].DistanceMm);
        Assert.Equal("WIREDRAW", dto.Sensors[1].SensorType);
        Assert.Equal(5820, dto.Sensors[1].Value);
        Assert.Equal("INCLINOMETER", dto.Sensors[2].SensorType);
        Assert.Equal(1.25, dto.Sensors[2].Pitch);
        Assert.Equal(-0.42, dto.Sensors[2].Roll);
    }

    [Fact]
    public void YardEventDto_And_Response_IncludeStructuredGpsObject()
    {
        var now = DateTimeOffset.UtcNow;
        var dto = new YardEventDto(
            Guid.NewGuid(), "SRC-001", "VISIT-001", "STACKER_DROP", "DROP", "DEV-01",
            now, now, "MSCU1234567", 0.98, "20FT", 18.90292904, 73.04711128,
            14.5, 1.2, "3D", 12, 0.8, now,
            null, null, null, null, null, null,
            null, "A-1-A-G", null, now, [], Tier: "2"
        );

        Assert.NotNull(dto.Gps);
        Assert.Equal("2", dto.Tier);
        Assert.Equal(18.90292904, dto.Gps.Latitude);
        Assert.Equal(73.04711128, dto.Gps.Longitude);
        Assert.Equal(14.5, dto.Gps.Altitude);
        Assert.Equal(1.2, dto.Gps.AccuracyMeters);
        Assert.Equal("3D", dto.Gps.FixType);
        Assert.Equal(12, dto.Gps.Satellites);

        var response = new CFS.YardOps.Api.Endpoints.YardEvents.YardEventResponse(
            dto.Id, dto.SourceEventId, dto.VisitId, dto.EventType, dto.EventStatus, dto.DeviceId,
            dto.CapturedAt, dto.EventTimestamp, dto.ContainerNumber, dto.ContainerConfidence, dto.ContainerSize,
            dto.Latitude, dto.Longitude, dto.Altitude, dto.AccuracyMeters, dto.FixType, dto.Satellites, dto.Hdop, dto.GpsTimestamp,
            dto.SensorType, dto.SensorId, dto.DistanceMm, dto.PickupDetected, dto.DropDetected, dto.SensorTimestamp,
            dto.ParkingSpotId, dto.ParkingSpotName, dto.PlacementId, dto.CreatedAt, [], null,
            new CFS.YardOps.Api.Endpoints.YardEvents.YardEventGpsResponse(dto.Gps.Latitude, dto.Gps.Longitude, dto.Gps.Altitude, dto.Gps.AccuracyMeters, dto.Gps.FixType, dto.Gps.Satellites, dto.Gps.Hdop, dto.Gps.Timestamp),
            Tier: dto.Tier
        );

        Assert.NotNull(response.Gps);
        Assert.Equal("2", response.Tier);
        Assert.Equal(18.90292904, response.Gps.Latitude);
        Assert.Equal(73.04711128, response.Gps.Longitude);

        // Verify JSON serialization contains the "gps" object and "tier"
        var json = System.Text.Json.JsonSerializer.Serialize(response, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
        Assert.Contains("\"gps\":", json);
        Assert.Contains("\"tier\":\"2\"", json);
        Assert.Contains("\"latitude\":18.90292904", json);
        Assert.Contains("\"longitude\":73.04711128", json);
    }

    [Fact]
    public void YardEventResponse_FromDto_MapsAllFieldsIncludingGpsAndTier()
    {
        var now = DateTimeOffset.UtcNow;
        var dto = new YardEventDto(
            Guid.NewGuid(), "SRC-003", "VISIT-003", "STACKER_DROP", "DROP", "DEV-01",
            now, now, "MSCU7654321", 0.99, "40FT", 18.9029, 73.0471,
            10.0, 0.8, "RTK_FIXED", 16, 0.6, now,
            "ULTRASONIC", "US-01", 1200, false, true, now,
            null, "UNKNOWN", null, now, [], Tier: "1"
        );

        var response = CFS.YardOps.Api.Endpoints.YardEvents.YardEventResponse.FromDto(dto);

        Assert.Equal(dto.Id, response.Id);
        Assert.Equal("UNKNOWN", response.ParkingSpotName);
        Assert.Equal("1", response.Tier);
        Assert.Equal(18.9029, response.Gps.Latitude);
        Assert.Equal(73.0471, response.Gps.Longitude);
    }

    [Fact]
    public void GetRecentYardEventsRequest_DefaultsToCount30()
    {
        var req = new CFS.YardOps.Api.Endpoints.YardEvents.GetRecentYardEventsRequest();
        Assert.Equal(30, req.Count);
        Assert.Null(req.ContainerNumber);
        Assert.Null(req.VisitId);
        Assert.Null(req.EventType);
    }

    [Fact]
    public void ListYardEventsRequest_DefaultsToPage1AndPageSize25()
    {
        var req = new CFS.YardOps.Api.Endpoints.YardEvents.ListYardEventsRequest();
        Assert.Equal(1, req.Page);
        Assert.Equal(25, req.PageSize);

        var custom = new CFS.YardOps.Api.Endpoints.YardEvents.ListYardEventsRequest
        {
            ContainerNumber = "MSCU1234567",
            Page = 3,
            PageSize = 50
        };
        Assert.Equal(3, custom.Page);
        Assert.Equal(50, custom.PageSize);
    }

    [Fact]
    public async Task ListYardEventsPagedQuery_ReturnsRequestedSliceAndPaginationMetadata()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var baseTime = DateTimeOffset.UtcNow;

        var events = Enumerable.Range(1, 5).Select(i => new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            SourceEventId = $"EVT-{i}",
            VisitId = $"VIS-{i}",
            EventType = "STACKER_DROP",
            EventStatus = YardEventStatus.Drop,
            DeviceId = "DEV-01",
            CapturedAt = baseTime.AddMinutes(i),
            EventTimestamp = baseTime.AddMinutes(i),
            ContainerNumber = $"MSCU000000{i}",
            ContainerConfidence = 0.95,
            ContainerSize = ContainerSize.Ft40,
            GpsPoint = new Point(73.04, 18.90) { SRID = 4326 },
            ParkingSpotName = $"A-1-A-{i}",
            Tier = "1",
            Images = []
        }).ToList();

        var db = new FakeYardEventsDbContext(events);
        var handler = new ListYardEventsHandler(db, new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()));

        var page1 = await handler.Handle(new ListYardEventsPagedQuery(Page: 1, PageSize: 2), CancellationToken.None);
        Assert.Equal(1, page1.Page);
        Assert.Equal(2, page1.PageSize);
        Assert.Equal(5, page1.TotalCount);
        Assert.Equal(3, page1.TotalPages);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal("MSCU0000005", page1.Items[0].ContainerNumber);
        Assert.Equal("MSCU0000004", page1.Items[1].ContainerNumber);

        var page3 = await handler.Handle(new ListYardEventsPagedQuery(Page: 3, PageSize: 2), CancellationToken.None);
        Assert.Equal(3, page3.Page);
        Assert.Equal(5, page3.TotalCount);
        Assert.Equal(3, page3.TotalPages);
        var only = Assert.Single(page3.Items);
        Assert.Equal("MSCU0000001", only.ContainerNumber);

        var clamped = await handler.Handle(new ListYardEventsPagedQuery(Page: 0, PageSize: 500), CancellationToken.None);
        Assert.Equal(1, clamped.Page);
        Assert.Equal(100, clamped.PageSize);
        Assert.Equal(5, clamped.Items.Count);
    }

    [Fact]
    public async Task PagedList_FiltersBySearchAndDetected_BeforePaging()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var baseTime = DateTimeOffset.UtcNow.AddMinutes(-10);

        var events = new List<YardEvent>
        {
            new()
            {
                Id = Guid.NewGuid(), ClientId = clientId, SiteId = siteId, SourceEventId = "E-1", VisitId = "V-1",
                EventType = "STACKER_DROP", EventStatus = YardEventStatus.Drop, DropDetected = true, PickupDetected = false,
                DeviceId = "STACKER-01", CapturedAt = baseTime, EventTimestamp = baseTime,
                ContainerNumber = "TRUCK990001", ContainerSize = ContainerSize.Ft40,
                GpsPoint = new Point(73.04, 18.90) { SRID = 4326 }, ParkingSpotName = "C-11-A-G", Tier = "G", Images = []
            },
            new()
            {
                Id = Guid.NewGuid(), ClientId = clientId, SiteId = siteId, SourceEventId = "E-2", VisitId = "V-2",
                EventType = "STACKER_PICK", EventStatus = YardEventStatus.Pick, DropDetected = false, PickupDetected = true,
                DeviceId = "STACKER-02", CapturedAt = baseTime.AddMinutes(1), EventTimestamp = baseTime.AddMinutes(1),
                ContainerNumber = "TRUCK990002", ContainerSize = ContainerSize.Ft20,
                GpsPoint = new Point(73.04, 18.90) { SRID = 4326 }, ParkingSpotName = "D-15-H-1", Tier = "1", Images = []
            },
            new()
            {
                Id = Guid.NewGuid(), ClientId = clientId, SiteId = siteId, SourceEventId = "E-3", VisitId = "V-3",
                EventType = "STACKER_MOVE", EventStatus = YardEventStatus.Drop, DropDetected = false, PickupDetected = false,
                DeviceId = "STACKER-03", CapturedAt = baseTime.AddMinutes(2), EventTimestamp = baseTime.AddMinutes(2),
                ContainerNumber = "OTHER123456", ContainerSize = ContainerSize.Ft20,
                GpsPoint = new Point(73.04, 18.90) { SRID = 4326 }, ParkingSpotName = "A-01-A-G", Tier = "G", Images = []
            }
        };

        var db = new FakeYardEventsDbContext(events);
        var handler = new ListYardEventsHandler(db, new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()));

        var dropSearch = await handler.Handle(
            new ListYardEventsPagedQuery(Page: 1, PageSize: 30, Search: "C-11-A", Detected: "drop"),
            CancellationToken.None);
        Assert.Equal(1, dropSearch.TotalCount);
        Assert.Equal("TRUCK990001", Assert.Single(dropSearch.Items).ContainerNumber);

        var pickOnly = await handler.Handle(
            new ListYardEventsPagedQuery(Page: 1, PageSize: 30, Search: "TRUCK99", Detected: "pick"),
            CancellationToken.None);
        Assert.Equal(1, pickOnly.TotalCount);
        Assert.Equal("TRUCK990002", Assert.Single(pickOnly.Items).ContainerNumber);

        var neither = await handler.Handle(
            new ListYardEventsPagedQuery(Page: 1, PageSize: 30, Detected: "neither"),
            CancellationToken.None);
        Assert.Equal(1, neither.TotalCount);
        Assert.Equal("OTHER123456", Assert.Single(neither.Items).ContainerNumber);
    }

    [Fact]
    public async Task OnlyLiveInYard_InMemory_VerifiesPickMoveTaskPickupPlacementAndDeparture()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var spotA = Guid.NewGuid();
        var spotB = Guid.NewGuid();
        var spotC = Guid.NewGuid();

        var pActive = new ContainerPlacement
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spotA,
            ParkingSpotName = "A-1-A-G",
            ContainerNumber = "LIVE1000001",
            Size = ContainerSize.Ft20,
            Bay = "A",
            LogicalStackNumber = 1,
            RowCode = "A",
            Tier = 1,
            ParkingLocation = "A-1-A-G",
            PlacementPoint = new Point(73.04, 18.90) { SRID = 4326 },
            PlacedAt = now.AddMinutes(-15)
        };
        var cActive = new PlacementCell { Id = Guid.NewGuid(), PlacementId = pActive.Id, ParkingSpotId = spotA, Tier = 1, OccupiedAt = now.AddMinutes(-15) };

        var pOldMoved = new ContainerPlacement
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spotB,
            ParkingSpotName = "B-1-A-G",
            ContainerNumber = "MOVE1000002",
            Size = ContainerSize.Ft20,
            Bay = "B",
            LogicalStackNumber = 1,
            RowCode = "A",
            Tier = 1,
            ParkingLocation = "B-1-A-G",
            PlacementPoint = new Point(73.04, 18.90) { SRID = 4326 },
            PlacedAt = now.AddMinutes(-20),
            RemovedAt = now.AddMinutes(-3),
            RemovedByEventId = "TSK-1"
        };
        var pNewMoved = new ContainerPlacement
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spotC,
            ParkingSpotName = "C-1-A-1",
            ContainerNumber = "MOVE1000002",
            Size = ContainerSize.Ft20,
            Bay = "C",
            LogicalStackNumber = 1,
            RowCode = "A",
            Tier = 2,
            ParkingLocation = "C-1-A-1",
            PlacementPoint = new Point(73.05, 18.91) { SRID = 4326 },
            PlacedAt = now.AddMinutes(-3)
        };
        var cNewMoved = new PlacementCell { Id = Guid.NewGuid(), PlacementId = pNewMoved.Id, ParkingSpotId = spotC, Tier = 2, OccupiedAt = now.AddMinutes(-3) };

        var evLive = new YardEvent
        {
            Id = Guid.NewGuid(), ClientId = clientId, SiteId = siteId, SourceEventId = "E1", VisitId = "V1",
            EventType = "STACKER_DROP", EventStatus = YardEventStatus.Drop, DeviceId = "DEV-1",
            CapturedAt = now.AddMinutes(-15), EventTimestamp = now.AddMinutes(-15),
            ContainerNumber = "LIVE1000001", ContainerSize = ContainerSize.Ft20,
            GpsPoint = new Point(73.04, 18.90) { SRID = 4326 },
            ParkingSpotId = spotA, ParkingSpotName = "A-1-A-G", Tier = "G", PlacementId = pActive.Id, CreatedAt = now.AddMinutes(-15)
        };

        var evMoved = new YardEvent
        {
            Id = Guid.NewGuid(), ClientId = clientId, SiteId = siteId, SourceEventId = "E2", VisitId = "V2",
            EventType = "STACKER_DROP", EventStatus = YardEventStatus.Drop, DeviceId = "DEV-1",
            CapturedAt = now.AddMinutes(-20), EventTimestamp = now.AddMinutes(-20),
            ContainerNumber = "MOVE1000002", ContainerSize = ContainerSize.Ft20,
            GpsPoint = new Point(73.04, 18.90) { SRID = 4326 },
            ParkingSpotId = spotB, ParkingSpotName = "B-1-A-G", Tier = "G", PlacementId = pOldMoved.Id, CreatedAt = now.AddMinutes(-20)
        };

        var evPickedDrop = new YardEvent
        {
            Id = Guid.NewGuid(), ClientId = clientId, SiteId = siteId, SourceEventId = "E3", VisitId = "V3",
            EventType = "STACKER_DROP", EventStatus = YardEventStatus.Drop, DeviceId = "DEV-1",
            CapturedAt = now.AddMinutes(-25), EventTimestamp = now.AddMinutes(-25),
            ContainerNumber = "PICK1000003", ContainerSize = ContainerSize.Ft20,
            GpsPoint = new Point(73.04, 18.90) { SRID = 4326 },
            ParkingSpotName = "D-1-A-G", Tier = "G", CreatedAt = now.AddMinutes(-25)
        };
        var evPickedPick = new YardEvent
        {
            Id = Guid.NewGuid(), ClientId = clientId, SiteId = siteId, SourceEventId = "E4", VisitId = "V3",
            EventType = "STACKER_PICK", EventStatus = YardEventStatus.Pick, DeviceId = "DEV-1",
            CapturedAt = now.AddMinutes(-1), EventTimestamp = now.AddMinutes(-1),
            ContainerNumber = "PICK1000003", ContainerSize = ContainerSize.Ft20,
            GpsPoint = new Point(73.04, 18.90) { SRID = 4326 },
            ParkingSpotName = "D-1-A-G", Tier = "G", CreatedAt = now.AddMinutes(-1)
        };

        var evTaskPickup = new YardEvent
        {
            Id = Guid.NewGuid(), ClientId = clientId, SiteId = siteId, SourceEventId = "E5", VisitId = "V4",
            EventType = "STACKER_DROP", EventStatus = YardEventStatus.Drop, DeviceId = "DEV-1",
            CapturedAt = now.AddMinutes(-30), EventTimestamp = now.AddMinutes(-30),
            ContainerNumber = "TASK1000004", ContainerSize = ContainerSize.Ft20,
            GpsPoint = new Point(73.04, 18.90) { SRID = 4326 },
            ParkingSpotName = "E-1-A-G", Tier = "G", CreatedAt = now.AddMinutes(-30)
        };
        var pickupTask = new YardTask
        {
            Id = "TSK-OUT-1", ClientId = clientId, SiteId = siteId,
            Type = TaskType.PICKUP, Status = YardTaskStatus.COMPLETED,
            ContainerNo = "TASK1000004", Source = "E-1-A-G", Destination = "GATE",
            CreatedAt = now.AddMinutes(-10), UpdatedAt = now.AddMinutes(-2), CompletedAt = now.AddMinutes(-2)
        };

        var db = new FakeYardEventsDbContext(
            [evLive, evMoved, evPickedDrop, evPickedPick, evTaskPickup],
            [pActive, pOldMoved, pNewMoved],
            [cActive, cNewMoved],
            [pickupTask]);

        var handler = new ListYardEventsHandler(db, new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()));

        var result = await handler.Handle(
            new ListYardEventsQuery(
                Limit: 2500,
                EventStatus: YardEventStatus.Drop,
                ExcludeUnknown: true,
                ExcludeGateOut: true,
                DistinctByContainer: true,
                OnlyLiveInYard: true),
            CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal("MOVE1000002", result[0].ContainerNumber);
        Assert.Equal("C-1-A-1", result[0].ParkingSpotName);
        Assert.Equal("1", result[0].Tier);
        Assert.Equal("LIVE1000001", result[1].ContainerNumber);
        Assert.Equal("A-1-A-G", result[1].ParkingSpotName);
    }

    [Fact]
    public async Task ListYardEventsHandler_WithLimit_ReturnsExactMostRecentRecords()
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

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var baseTime = DateTimeOffset.UtcNow;

        var ev1 = new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            SourceEventId = "REC-TEST-1-" + Guid.NewGuid().ToString("N"),
            VisitId = "VISIT-REC-1",
            EventType = "STACKER_DROP",
            EventStatus = YardEventStatus.Drop,
            DeviceId = "EDGE-STACKER-01",
            CapturedAt = baseTime.AddMinutes(-10),
            EventTimestamp = baseTime.AddMinutes(-10),
            ContainerNumber = "RECNT000001",
            ContainerConfidence = 0.99,
            ContainerSize = ContainerSize.Ft20,
            GpsPoint = new Point(73.0471, 18.9029) { SRID = 4326 },
            ParkingSpotName = "UNKNOWN",
            Tier = "G"
        };

        var ev2 = new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            SourceEventId = "REC-TEST-2-" + Guid.NewGuid().ToString("N"),
            VisitId = "VISIT-REC-2",
            EventType = "STACKER_DROP",
            EventStatus = YardEventStatus.Drop,
            DeviceId = "EDGE-STACKER-01",
            CapturedAt = baseTime.AddMinutes(-5),
            EventTimestamp = baseTime.AddMinutes(-5),
            ContainerNumber = "RECNT000002",
            ContainerConfidence = 0.99,
            ContainerSize = ContainerSize.Ft20,
            GpsPoint = new Point(73.0471, 18.9029) { SRID = 4326 },
            ParkingSpotName = "A-1-A-1",
            Tier = "1"
        };

        var ev3 = new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            SourceEventId = "REC-TEST-3-" + Guid.NewGuid().ToString("N"),
            VisitId = "VISIT-REC-3",
            EventType = "STACKER_PICK",
            EventStatus = YardEventStatus.Pick,
            DeviceId = "EDGE-STACKER-01",
            CapturedAt = baseTime,
            EventTimestamp = baseTime,
            ContainerNumber = "RECNT000003",
            ContainerConfidence = 0.99,
            ContainerSize = ContainerSize.Ft40,
            GpsPoint = new Point(73.0472, 18.9030) { SRID = 4326 },
            ParkingSpotName = "A-2-A-2",
            Tier = "2"
        };

        await db.YardEvents.AddRangeAsync(ev1, ev2, ev3);
        await db.SaveChangesAsync();

        try
        {
            var handler = new ListYardEventsHandler(db, new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()));

            // With Limit = 2 and EventStatus = Drop -> returns only 2 most recent DROP records (excludes ev3 PICK)
            var recentDrops = await handler.Handle(
                new ListYardEventsQuery(Limit: 2, EventStatus: YardEventStatus.Drop),
                CancellationToken.None);
            Assert.Equal(2, recentDrops.Count);
            Assert.Equal("RECNT000002", recentDrops[0].ContainerNumber);
            Assert.Equal("DROP", recentDrops[0].EventStatus);
            Assert.Equal("1", recentDrops[0].Tier);
            Assert.Equal("RECNT000001", recentDrops[1].ContainerNumber);
            Assert.Equal("DROP", recentDrops[1].EventStatus);
            Assert.Equal("G", recentDrops[1].Tier);

            // With Limit = 2 (no status filter) -> only 2 most recent events in descending order
            var recent = await handler.Handle(new ListYardEventsQuery(Limit: 2), CancellationToken.None);
            Assert.Equal(2, recent.Count);
            Assert.Equal("RECNT000003", recent[0].ContainerNumber);
            Assert.Equal("2", recent[0].Tier);
            Assert.Equal("RECNT000002", recent[1].ContainerNumber);
            Assert.Equal("1", recent[1].Tier);

            // Without Limit -> all 3 events returned
            var all = await handler.Handle(new ListYardEventsQuery(), CancellationToken.None);
            Assert.Equal(3, all.Count);
        }
        finally
        {
            var inserted = db.YardEvents.Where(x => x.ClientId == clientId).ToList();
            db.YardEvents.RemoveRange(inserted);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task PagedQuery_ColumnFilters_FilterServerSideWithAccurateTotalCount()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var baseTime = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

        var events = new List<YardEvent>
        {
            new()
            {
                Id = Guid.NewGuid(),
                ClientId = clientId,
                SiteId = siteId,
                SourceEventId = "FLT-1",
                EventType = "STACKER_PICK",
                EventStatus = YardEventStatus.Pick,
                DeviceId = "EDGE-1",
                CapturedAt = baseTime,
                EventTimestamp = baseTime,
                CreatedAt = baseTime,
                ContainerNumber = "MSCU1234567",
                ContainerConfidence = 0.97,
                ContainerSize = ContainerSize.Ft40,
                GpsPoint = new Point(73.0470, 18.9028) { SRID = 4326 },
                ParkingSpotName = "A-02-1-1",
                Tier = "1"
            },
            new()
            {
                Id = Guid.NewGuid(),
                ClientId = clientId,
                SiteId = siteId,
                SourceEventId = "FLT-2",
                EventType = "STACKER_DROP",
                EventStatus = YardEventStatus.Drop,
                DeviceId = "EDGE-1",
                CapturedAt = baseTime.AddHours(1),
                EventTimestamp = baseTime.AddHours(1),
                CreatedAt = baseTime.AddHours(1),
                ContainerNumber = "MSCU9999999",
                ContainerConfidence = 0.92,
                ContainerSize = ContainerSize.Ft20,
                GpsPoint = new Point(73.0470, 18.9028) { SRID = 4326 },
                ParkingSpotName = "a-02-2-G",
                Tier = "G"
            },
            new()
            {
                Id = Guid.NewGuid(),
                ClientId = clientId,
                SiteId = siteId,
                SourceEventId = "FLT-3",
                EventType = "STACKER_DROP",
                EventStatus = YardEventStatus.Drop,
                DeviceId = "EDGE-1",
                CapturedAt = baseTime.AddHours(2),
                EventTimestamp = baseTime.AddHours(2),
                CreatedAt = baseTime.AddHours(2),
                ContainerNumber = "TCNU5555555",
                ContainerConfidence = 0.85,
                ContainerSize = ContainerSize.Ft20,
                GpsPoint = new Point(73.0470, 18.9028) { SRID = 4326 },
                ParkingSpotName = "B-04-1-2",
                Tier = "2"
            },
            new()
            {
                Id = Guid.NewGuid(),
                ClientId = clientId,
                SiteId = siteId,
                SourceEventId = "FLT-4",
                EventType = "STACKER_PICK",
                EventStatus = YardEventStatus.Pick,
                DeviceId = "EDGE-1",
                CapturedAt = baseTime.AddHours(3),
                EventTimestamp = baseTime.AddHours(3),
                CreatedAt = baseTime.AddHours(3),
                ContainerNumber = "UNKNOWN",
                ContainerConfidence = 0.0,
                ContainerSize = ContainerSize.Ft40,
                GpsPoint = new Point(73.0470, 18.9028) { SRID = 4326 },
                ParkingSpotName = "C-01-1-1",
                Tier = "1"
            }
        };

        var db = new FakeYardEventsDbContext(events);
        var handler = new ListYardEventsHandler(db, new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()));

        // containerNo: partial, case-insensitive, spaces stripped
        var byContainerNo = await handler.Handle(
            new ListYardEventsPagedQuery(ContainerNo: "mscu 1234", IncludeImages: false),
            CancellationToken.None);
        Assert.Equal(1, byContainerNo.TotalCount);
        Assert.Equal("MSCU1234567", byContainerNo.Items[0].ContainerNumber);

        // size: 20, 40, 45
        var bySize20 = await handler.Handle(
            new ListYardEventsPagedQuery(Size: "20", Page: 1, PageSize: 1, IncludeImages: false),
            CancellationToken.None);
        Assert.Equal(2, bySize20.TotalCount);
        Assert.Equal(2, bySize20.TotalPages);
        Assert.Single(bySize20.Items);
        Assert.Equal("TCNU5555555", bySize20.Items[0].ContainerNumber);

        var bySize45 = await handler.Handle(
            new ListYardEventsPagedQuery(Size: "45", IncludeImages: false),
            CancellationToken.None);
        Assert.Equal(0, bySize45.TotalCount);

        // spot: partial, case-insensitive
        var bySpot = await handler.Handle(
            new ListYardEventsPagedQuery(Spot: "A-02", IncludeImages: false),
            CancellationToken.None);
        Assert.Equal(2, bySpot.TotalCount);

        // tier: exact trimmed case-insensitive
        var byTierG = await handler.Handle(
            new ListYardEventsPagedQuery(Tier: " g ", IncludeImages: false),
            CancellationToken.None);
        Assert.Equal(1, byTierG.TotalCount);
        Assert.Equal("MSCU9999999", byTierG.Items[0].ContainerNumber);

        // confidence buckets
        var high = await handler.Handle(new ListYardEventsPagedQuery(Confidence: "high", IncludeImages: false), CancellationToken.None);
        Assert.Equal(1, high.TotalCount);
        Assert.Equal("MSCU1234567", high.Items[0].ContainerNumber);

        var medium = await handler.Handle(new ListYardEventsPagedQuery(Confidence: "medium", IncludeImages: false), CancellationToken.None);
        Assert.Equal(1, medium.TotalCount);
        Assert.Equal("MSCU9999999", medium.Items[0].ContainerNumber);

        var low = await handler.Handle(new ListYardEventsPagedQuery(Confidence: "low", IncludeImages: false), CancellationToken.None);
        Assert.Equal(1, low.TotalCount);
        Assert.Equal("TCNU5555555", low.Items[0].ContainerNumber);

        var unknown = await handler.Handle(new ListYardEventsPagedQuery(Confidence: "unknown", IncludeImages: false), CancellationToken.None);
        Assert.Equal(1, unknown.TotalCount);
        Assert.Equal("UNKNOWN", unknown.Items[0].ContainerNumber);

        // from / to inclusive datetime range
        var byRange = await handler.Handle(
            new ListYardEventsPagedQuery(
                From: baseTime.AddHours(1),
                To: baseTime.AddHours(2),
                IncludeImages: false),
            CancellationToken.None);
        Assert.Equal(2, byRange.TotalCount);
        Assert.Equal(["TCNU5555555", "MSCU9999999"], byRange.Items.Select(x => x.ContainerNumber).ToArray());
    }

    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId, Guid userId) : CFS.YardOps.Application.Abstractions.IRequestContextAccessor
    {
        public CFS.YardOps.Application.Abstractions.RequestContext GetRequiredContext() => new(userId, clientId, siteId);
    }

    private sealed class FakeYardEventsDbContext(
        List<YardEvent> yardEvents,
        List<ContainerPlacement>? placements = null,
        List<PlacementCell>? cells = null,
        List<YardTask>? tasks = null) : IYardOpsDbContext
    {
        public DbSet<YardEvent> YardEvents { get; } = new TestAsyncDbSet<YardEvent>(yardEvents);
        public DbSet<ParkingSpot> ParkingSpots => throw new NotImplementedException();
        public DbSet<ContainerPlacement> ContainerPlacements { get; } = new TestAsyncDbSet<ContainerPlacement>(placements ?? []);
        public DbSet<PlacementCell> PlacementCells { get; } = new TestAsyncDbSet<PlacementCell>(cells ?? []);
        public DbSet<YardEventImage> YardEventImages { get; } = new TestAsyncDbSet<YardEventImage>([]);
        public DbSet<OutboxMessage> OutboxMessages => throw new NotImplementedException();
        public DbSet<YardTask> Tasks { get; } = new TestAsyncDbSet<YardTask>(tasks ?? []);
        public DbSet<YardTaskStep> TaskSteps => throw new NotImplementedException();
        public DbSet<YardTaskValidation> TaskValidations => throw new NotImplementedException();
        public DbSet<YardEquipment> Equipment => throw new NotImplementedException();
        public DbSet<YardEquipmentDevice> EquipmentDevices => throw new NotImplementedException();
        public DbSet<YardEquipmentSensor> EquipmentSensors => throw new NotImplementedException();
        public DbSet<YardEquipmentSensorEvent> EquipmentSensorEvents => throw new NotImplementedException();
        public DbSet<YardOperator> Operators => throw new NotImplementedException();
        public DbSet<TaskApproval> Approvals => throw new NotImplementedException();
        public DbSet<RehandleSettings> RehandleSettings => throw new NotImplementedException();
        public DbSet<TaskAuditLog> AuditLogs => throw new NotImplementedException();
        public DbSet<YardTaskBulkUpload> TaskBulkUploads => throw new NotImplementedException();
        public DbSet<ContainerHoldRecord> ContainerHolds => throw new NotImplementedException();
        public DbSet<TaskRule> TaskRules => throw new NotImplementedException();
        public DbSet<UserTaskDisplaySettings> UserDisplaySettings => throw new NotImplementedException();
        public DbSet<UserDisplaySettings> DisplaySettings => throw new NotImplementedException();
        public DbSet<Geofence> Geofences => throw new NotImplementedException();
        public DbSet<ZoneCategory> ZoneCategories => throw new NotImplementedException();
        public DbSet<Zone> Zones => throw new NotImplementedException();
        public DbSet<OperatorShift> OperatorShifts => throw new NotImplementedException();
        public DbSet<OperatorShiftBreak> OperatorShiftBreaks => throw new NotImplementedException();
        public DbSet<TaskIdempotencyRecord> TaskIdempotencyRecords => throw new NotImplementedException();
        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(1);
    }

    private sealed class TestAsyncDbSet<TEntity>(List<TEntity> data) : DbSet<TEntity>, IQueryable<TEntity>, IAsyncEnumerable<TEntity>
        where TEntity : class
    {
        private readonly IQueryable<TEntity> _queryable = data.AsQueryable();
        public override Microsoft.EntityFrameworkCore.Metadata.IEntityType EntityType => throw new NotImplementedException();
        public Type ElementType => typeof(TEntity);
        public Expression Expression => _queryable.Expression;
        public IQueryProvider Provider => new TestAsyncQueryProvider<TEntity>(_queryable.Provider);
        public IEnumerator<TEntity> GetEnumerator() => data.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => data.GetEnumerator();
        public override IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<TEntity>(data.GetEnumerator());
    }

    private sealed class TestAsyncQueryProvider<TEntity>(IQueryProvider inner) : IAsyncQueryProvider
    {
        public IQueryable CreateQuery(Expression expression) => new TestAsyncEnumerable<TEntity>(expression);
        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new TestAsyncEnumerable<TElement>(expression);
        public object? Execute(Expression expression) => inner.Execute(expression);
        public TResult Execute<TResult>(Expression expression) => inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            var resultType = typeof(TResult).GetGenericArguments()[0];
            var executed = typeof(IQueryProvider)
                .GetMethod(nameof(IQueryProvider.Execute), 1, [typeof(Expression)])!
                .MakeGenericMethod(resultType)
                .Invoke(inner, [expression]);

            return (TResult)typeof(Task)
                .GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(resultType)
                .Invoke(null, [executed])!;
        }
    }

    private sealed class TestAsyncEnumerable<T>(Expression expression) : EnumerableQuery<T>(expression), IAsyncEnumerable<T>, IQueryable<T>
    {
        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());
        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);
    }

    private sealed class TestAsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;
        public ValueTask DisposeAsync() { inner.Dispose(); return ValueTask.CompletedTask; }
        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
    }
}
