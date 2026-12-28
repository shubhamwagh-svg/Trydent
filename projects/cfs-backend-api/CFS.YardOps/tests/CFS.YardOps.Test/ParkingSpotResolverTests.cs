using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NetTopologySuite.Geometries;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class ParkingSpotResolverTests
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

    private static Polygon MakeSpotPolygon(double minLon, double minLat, double widthLon, double heightLat)
    {
        var coords = new[]
        {
            new Coordinate(minLon, minLat),
            new Coordinate(minLon + widthLon, minLat),
            new Coordinate(minLon + widthLon, minLat + heightLat),
            new Coordinate(minLon, minLat + heightLat),
            new Coordinate(minLon, minLat)
        };
        return new Polygon(new LinearRing(coords)) { SRID = 4326 };
    }

    [Fact]
    public async Task ResolveAsync_LiveDbCoordinatesNearBoundary_SnapWithin1MeterAndRejectWhenDisabled()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.Parse("01a0b4b8-9eea-76b2-9c67-b6351b71016f");
        var siteId = Guid.Parse("01a0b4b9-9c2b-7ac0-8426-b4410df8164c");

        var hasSpots = await db.ParkingSpots.AsNoTracking()
            .AnyAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.IsActive && (x.Name == "D-27-G" || x.Name == "C-33-G"));
        if (!hasSpots) return;

        // 4.2 mm outside D-27-G (TCLU1724396, 40FT)
        var pt1 = new Point(73.046481487, 18.902950078999996) { SRID = 4326 };
        var res1 = await ParkingSpotResolver.ResolveAsync(db, clientId, siteId, pt1, ContainerSize.Ft40, 2, 1.0, null, CancellationToken.None);
        Assert.NotNull(res1);
        Assert.True(res1!.IsNearestFallback);
        Assert.Equal("D-27-G", res1.Spot.Name);
        Assert.InRange(res1.DistanceMeters, 0.001, 0.02);

        // 2.1 cm outside C-33-G (AICU8000510, 40FT)
        var pt2 = new Point(73.04678113399999, 18.902587334) { SRID = 4326 };
        var res2 = await ParkingSpotResolver.ResolveAsync(db, clientId, siteId, pt2, ContainerSize.Ft40, 2, 1.0, null, CancellationToken.None);
        Assert.NotNull(res2);
        Assert.True(res2!.IsNearestFallback);
        Assert.Equal("C-33-G", res2.Spot.Name);
        Assert.InRange(res2.DistanceMeters, 0.01, 0.05);

        // Disabled fallback (0 m cap) still rejects out-of-polygon coordinates
        var disabled = await ParkingSpotResolver.ResolveAsync(db, clientId, siteId, pt1, ContainerSize.Ft40, 2, 0, null, CancellationToken.None);
        Assert.Null(disabled);
    }

    [Fact]
    public async Task CreateAndUpdateYardEvent_DropWithin1Meter_SnapsToNearestSpot_AndRejectsBeyond1Meter()
    {
        await using var db = CreateDbContext();

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        // ~2.44 m wide x 6.10 m long polygons at 18.90 N, separated by ~0.20 m gap
        const double wLon = 0.0000232; // ~2.44 m
        const double hLat = 0.0000548; // ~6.10 m
        const double gapLon = 0.0000019; // ~0.20 m

        var spot1 = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 1,
            Name = "Z-1-A",
            Bay = "Z",
            StackNumber = 1,
            RowCode = "A",
            Boundary = MakeSpotPolygon(73.050000, 18.905000, wLon, hLat),
            IsActive = true
        };
        var spot3 = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 2,
            Name = "Z-3-A",
            Bay = "Z",
            StackNumber = 3,
            RowCode = "A",
            Boundary = MakeSpotPolygon(73.050000 + wLon + gapLon, 18.905000, wLon, hLat),
            IsActive = true
        };
        await db.ParkingSpots.AddRangeAsync(spot1, spot3);
        await db.SaveChangesAsync();

        var containerGap = "SNAP" + Random.Shared.Next(1000000, 9999999);
        var containerFar = "FARX" + Random.Shared.Next(1000000, 9999999);

        try
        {
            var cfg = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["YardEvents:HardwareTestingMode"] = "false",
                    ["YardEvents:MaxSpotSnapDistanceMeters"] = "1.0"
                })
                .Build();
            var ctx = new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid());
            var storage = new FakeImageStorage();
            var createHandler = new CreateYardEventHandler(db, ctx, storage, cfg);
            var updateHandler = new UpdateYardEventHandler(db, ctx, storage, cfg);

            var now = DateTimeOffset.UtcNow;

            // Point 0.30 m south of Z-1-A edge -> within 1.0 m cap -> snaps to Z-1-A and allocates 40FT Z-2-A-G
            var nearLat = 18.905000 - (0.30 / 111_320.0);
            var nearLng = 73.050000 + (wLon / 2.0);
            var snapResult = await createHandler.Handle(new CreateYardEventCommand(
                VisitId: "VISIT-SNAP-1",
                EventType: "STACKER_DROP",
                DeviceId: "EDGE-SNAP-01",
                CapturedAt: now,
                Container: new ContainerInput(containerGap, 0.99, "40FT"),
                Event: new EventInput("DROP", now),
                Gps: new GpsInput(nearLat, nearLng, 0, 0.02, "RTK_FIXED", 20, 0.6, now),
                Sensor: null,
                Images: [],
                Tier: "G"), CancellationToken.None);

            Assert.Equal("Z-2-A-G", snapResult.ParkingSpot);
            Assert.Equal("Confirmed", snapResult.Status);

            // UpdateYardEventHandler GPS correction to 0.30 m north of Z-3-A edge -> snaps to Z-3-A
            var nearSpot3Lat = 18.905000 + hLat + (0.30 / 111_320.0);
            var nearSpot3Lng = 73.050000 + wLon + gapLon + (wLon / 2.0);
            var updResult = await updateHandler.Handle(new UpdateYardEventCommand(
                Id: snapResult.EventId,
                SourceEventId: null,
                VisitId: null,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: null,
                Gps: new GpsInput(nearSpot3Lat, nearSpot3Lng, 0, 0.02, "RTK_FIXED", 20, 0.6, now.AddSeconds(5)),
                Sensor: null,
                Images: null), CancellationToken.None);

            Assert.Equal("Updated", updResult.Status);
            db.ChangeTracker.Clear();
            var updatedEvent = await db.YardEvents.AsNoTracking().FirstAsync(x => x.Id == snapResult.EventId);
            Assert.Equal(spot3.Id, updatedEvent.ParkingSpotId);
            Assert.Equal("Z-3-A", updatedEvent.ParkingSpotName);

            // Point 1.50 m south of Z-1-A edge -> exceeds 1.0 m cap -> remains UNKNOWN
            var farLat = 18.905000 - (1.50 / 111_320.0);
            var farResult = await createHandler.Handle(new CreateYardEventCommand(
                VisitId: "VISIT-FAR-1",
                EventType: "STACKER_DROP",
                DeviceId: "EDGE-SNAP-01",
                CapturedAt: now.AddSeconds(10),
                Container: new ContainerInput(containerFar, 0.99, "20FT"),
                Event: new EventInput("DROP", now.AddSeconds(10)),
                Gps: new GpsInput(farLat, nearLng, 0, 0.02, "RTK_FIXED", 20, 0.6, now.AddSeconds(10)),
                Sensor: null,
                Images: [],
                Tier: "G"), CancellationToken.None);

            Assert.Equal("UNKNOWN", farResult.ParkingSpot);

            // Update that UNKNOWN event to within 0.30 m of Z-3-A -> snaps to Z-3-A
            await updateHandler.Handle(new UpdateYardEventCommand(
                Id: farResult.EventId,
                SourceEventId: null,
                VisitId: null,
                EventType: null,
                DeviceId: null,
                CapturedAt: null,
                Container: null,
                Event: null,
                Gps: new GpsInput(nearSpot3Lat, nearSpot3Lng, 0, 0.02, "RTK_FIXED", 20, 0.6, now.AddSeconds(15)),
                Sensor: null,
                Images: null), CancellationToken.None);

            db.ChangeTracker.Clear();
            var correctedUnknownEvent = await db.YardEvents.AsNoTracking().FirstAsync(x => x.Id == farResult.EventId);
            Assert.Equal(spot3.Id, correctedUnknownEvent.ParkingSpotId);
            Assert.Equal("Z-3-A", correctedUnknownEvent.ParkingSpotName);
        }
        finally
        {
            db.ChangeTracker.Clear();
            var placements = await db.ContainerPlacements.Include(x => x.Cells)
                .Where(x => x.ClientId == clientId && x.SiteId == siteId).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var events = await db.YardEvents
                .Where(x => x.ClientId == clientId && x.SiteId == siteId).ToListAsync();
            db.YardEvents.RemoveRange(events);
            var outbox = await db.OutboxMessages
                .Where(x => x.Payload.Contains(containerGap) || x.Payload.Contains(containerFar)).ToListAsync();
            db.OutboxMessages.RemoveRange(outbox);
            var spots = await db.ParkingSpots
                .Where(x => x.ClientId == clientId && x.SiteId == siteId).ToListAsync();
            db.ParkingSpots.RemoveRange(spots);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task ResolveAsync_EnforcesInvalidCoords_40FtPairRequirement_AndGapTieBreaker()
    {
        await using var db = CreateDbContext();

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        const double wLon = 0.0000232;
        const double hLat = 0.0000548;
        const double gapLon = 0.0000019; // ~0.20 m gap

        // Standalone spot Z-9-A (no Z-7-A or Z-11-A adjacent) next to spot Z-1-A + Z-3-A
        var spot9 = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 1,
            Name = "Z-9-A",
            Bay = "Z",
            StackNumber = 9,
            RowCode = "A",
            Boundary = MakeSpotPolygon(73.060000, 18.906000, wLon, hLat),
            IsActive = true
        };
        var spot1 = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 2,
            Name = "Z-1-A",
            Bay = "Z",
            StackNumber = 1,
            RowCode = "A",
            Boundary = MakeSpotPolygon(73.060000 + wLon + gapLon, 18.906000, wLon, hLat),
            IsActive = true
        };
        var spot3 = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 3,
            Name = "Z-3-A",
            Bay = "Z",
            StackNumber = 3,
            RowCode = "A",
            Boundary = MakeSpotPolygon(73.060000 + (2 * (wLon + gapLon)), 18.906000, wLon, hLat),
            IsActive = true
        };
        await db.ParkingSpots.AddRangeAsync(spot9, spot1, spot3);

        // Occupy Tier 1 (level 2) on spot9, leaving spot1 free on Tier 1
        var blockerPlacement = new ContainerPlacement
        {
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spot9.Id,
            ParkingSpotName = spot9.Name,
            ContainerNumber = "TIEB1234567",
            Size = ContainerSize.Ft20,
            Bay = "Z",
            LogicalStackNumber = 9,
            RowCode = "A",
            Tier = 2,
            ParkingLocation = "Z-9-A-1",
            Position = "9",
            PlacementPoint = spot9.Boundary.Centroid,
            PlacedAt = DateTimeOffset.UtcNow
        };
        blockerPlacement.Cells.Add(new PlacementCell
        {
            ParkingSpotId = spot9.Id,
            Tier = 2,
            OccupiedAt = DateTimeOffset.UtcNow
        });
        await db.ContainerPlacements.AddAsync(blockerPlacement);
        await db.SaveChangesAsync();

        try
        {
            // 1. Invalid zero coordinate must return null
            var invalidZero = new Point(0, 0) { SRID = 4326 };
            Assert.Null(await ParkingSpotResolver.ResolveAsync(db, clientId, siteId, invalidZero, ContainerSize.Ft20, 1, 1.0, null, CancellationToken.None));

            // 2. Point right in the middle of the ~0.20 m gap between Z-9-A and Z-1-A (~0.10 m from each)
            var midGapLon = 73.060000 + wLon + (gapLon / 2.0);
            var midGapLat = 18.906000 + (hLat / 2.0);
            var gapPoint = new Point(midGapLon, midGapLat) { SRID = 4326 };

            // For 40FT drop: Z-9-A has no pair, so resolver picks Z-1-A (which pairs with Z-3-A)
            var res40 = await ParkingSpotResolver.ResolveAsync(db, clientId, siteId, gapPoint, ContainerSize.Ft40, 1, 1.0, null, CancellationToken.None);
            Assert.NotNull(res40);
            Assert.Equal("Z-1-A", res40!.Spot.Name);

            // For 20FT drop at Tier 1 (level 2): Z-9-A is occupied at Tier 1 while Z-1-A is free -> tie-breaker picks Z-1-A
            var res20 = await ParkingSpotResolver.ResolveAsync(db, clientId, siteId, gapPoint, ContainerSize.Ft20, 2, 1.0, null, CancellationToken.None);
            Assert.NotNull(res20);
            Assert.Equal("Z-1-A", res20!.Spot.Name);
        }
        finally
        {
            db.ChangeTracker.Clear();
            var placements = await db.ContainerPlacements.Include(x => x.Cells)
                .Where(x => x.ClientId == clientId && x.SiteId == siteId).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var spots = await db.ParkingSpots
                .Where(x => x.ClientId == clientId && x.SiteId == siteId).ToListAsync();
            db.ParkingSpots.RemoveRange(spots);
            await db.SaveChangesAsync();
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
}
