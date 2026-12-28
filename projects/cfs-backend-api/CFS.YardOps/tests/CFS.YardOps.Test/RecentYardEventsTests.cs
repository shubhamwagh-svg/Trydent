using CFS.YardOps.Api.Endpoints.YardEvents;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Data;
using CFS.YardOps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class RecentYardEventsTests
{
    private const string ConnectionString = "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    private static YardOpsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        var db = new YardOpsDbContext(options);
        db.Database.ExecuteSqlRaw(@"
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS is_gate_out BOOLEAN NOT NULL DEFAULT FALSE;
            CREATE INDEX IF NOT EXISTS ix_yard_events_recent_active_drops
                ON public.yard_events(client_id, site_id, event_timestamp DESC, created_at DESC)
                WHERE event_status = 2 AND is_gate_out = FALSE;
        ");
        return db;
    }

    private static YardEvent BuildYardEvent(
        Guid clientId,
        Guid siteId,
        string sourceId,
        YardEventStatus status,
        string containerNumber,
        string? parkingSpotName,
        string visitId,
        DateTimeOffset timestamp)
    {
        return new YardEvent
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            SourceEventId = sourceId,
            VisitId = visitId,
            EventType = status == YardEventStatus.Drop ? "STACKER_DROP" : "STACKER_PICK",
            EventStatus = status,
            DeviceId = "DEV-RECENT-TEST",
            CapturedAt = timestamp,
            EventTimestamp = timestamp,
            ContainerNumber = containerNumber,
            ContainerConfidence = 0.99,
            ContainerSize = ContainerSize.Ft20,
            GpsPoint = new Point(73.0468, 18.9037) { SRID = 4326 },
            ParkingSpotName = parkingSpotName,
            CreatedAt = timestamp
        };
    }

    [Fact]
    public async Task GetRecentDropEvents_ExcludesUnknownContainerOrParkingSpot_WhileDefaultQueryRetainsThem()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var evValidNewer = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU1000001", "A-01-A", "VISIT-1", now.AddSeconds(-10));
        var evUnknownContainer = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "UNKNOWN", "A-01-B", "VISIT-2", now.AddSeconds(-20));
        var evEmptyContainer = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "   ", "A-01-C", "VISIT-3", now.AddSeconds(-30));
        var evUnknownSpot = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU1000002", "UNKNOWN", "VISIT-4", now.AddSeconds(-40));
        var evUnknownSpotPrefixed = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU1000003", "unknown-1", "VISIT-5", now.AddSeconds(-50));
        var evNullSpot = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU1000004", null, "VISIT-6", now.AddSeconds(-60));
        var evEmptySpot = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU1000005", "", "VISIT-7", now.AddSeconds(-70));
        var evPick = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Pick, "MSCU1000006", "A-01-D", "VISIT-8", now.AddSeconds(-5));
        var evValidOlder = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU1000007", "B-02-A", "VISIT-9", now.AddSeconds(-80));

        YardEvent[] allEvents =
        [
            evValidNewer,
            evUnknownContainer,
            evEmptyContainer,
            evUnknownSpot,
            evUnknownSpotPrefixed,
            evNullSpot,
            evEmptySpot,
            evPick,
            evValidOlder
        ];

        await db.YardEvents.AddRangeAsync(allEvents);
        await db.SaveChangesAsync();

        try
        {
            var handler = new ListYardEventsHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()),
                NullGateOutStatusReader.Instance);

            var recentDrops = await handler.Handle(
                new ListYardEventsQuery(
                    Limit: 10,
                    EventStatus: YardEventStatus.Drop,
                    ExcludeUnknown: true,
                    ExcludeGateOut: true),
                CancellationToken.None);

            Assert.Equal(2, recentDrops.Count);
            Assert.Equal(evValidNewer.Id, recentDrops[0].Id);
            Assert.Equal(evValidOlder.Id, recentDrops[1].Id);

            // Default GET /api/yard-events behavior remains unchanged
            var unfilteredDrops = await handler.Handle(
                new ListYardEventsQuery(EventStatus: YardEventStatus.Drop),
                CancellationToken.None);
            Assert.Equal(8, unfilteredDrops.Count);
        }
        finally
        {
            db.YardEvents.RemoveRange(allEvents);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task GetRecentDropEvents_ExcludesGateOutDone_PreservesCount_AndAllowsReentryAfterOlderGateOut()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var evReentry = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU2000001", "A-1-A", "VISIT-RE-2", now.AddSeconds(-10));
        var evGatedOutByVisit = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU2000002", "A-1-B", "VISIT-OUT-1", now.AddSeconds(-20));
        var evGatedOutByContainer = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU2000003", "A-1-C", "", now.AddSeconds(-30));
        var evActive1 = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU2000004", "A-1-D", "VISIT-ACT-1", now.AddSeconds(-40));
        var evActive2 = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU2000005", "A-1-E", "VISIT-ACT-2", now.AddSeconds(-50));

        YardEvent[] allEvents = [evReentry, evGatedOutByVisit, evGatedOutByContainer, evActive1, evActive2];
        await db.YardEvents.AddRangeAsync(allEvents);
        await db.SaveChangesAsync();

        var fakeGateOutReader = new FakeGateOutStatusReader(
            new GateOutStatusResult(
                new HashSet<string>(["VISIT-OUT-1"], StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase)
                {
                    // Earlier Gate-Out (t - 100s) precedes evReentry (t - 10s), so re-entry must stay visible
                    ["MSCU2000001"] = now.AddSeconds(-100),
                    // Later Gate-Out (t - 5s) followed evGatedOutByContainer (t - 30s), so it must be excluded
                    ["MSCU2000003"] = now.AddSeconds(-5)
                }));

        try
        {
            var handler = new ListYardEventsHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()),
                fakeGateOutReader);

            var result = await handler.Handle(
                new ListYardEventsQuery(
                    Limit: 3,
                    EventStatus: YardEventStatus.Drop,
                    ExcludeUnknown: true,
                    ExcludeGateOut: true),
                CancellationToken.None);

            // Should still return the full requested Count = 3 after removing the 2 Gate-Out records
            Assert.Equal(3, result.Count);
            Assert.Equal(evReentry.Id, result[0].Id);
            Assert.Equal(evActive1.Id, result[1].Id);
            Assert.Equal(evActive2.Id, result[2].Id);
        }
        finally
        {
            db.YardEvents.RemoveRange(allEvents);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task GateOutStatusReader_ReadsGateDatabaseSchemaWithoutSqlErrors()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:YardOps"] = ConnectionString
            })
            .Build();

        var spyLogger = new SpyLogger<GateOutStatusReader>();
        await using var reader = new GateOutStatusReader(config, spyLogger);

        var result = await reader.GetGateOutStatusAsync(
            Guid.Empty,
            Guid.Empty,
            ["NOOP9999999"],
            ["NOOP-VISIT-999"],
            CancellationToken.None);

        Assert.Empty(result.DepartedVisitIds);
        Assert.Empty(result.LatestGateOutByContainer);
        Assert.False(spyLogger.HasWarningsOrErrors);
    }

    [Fact]
    public async Task GetRecentDropEvents_FiltersPersistedIsGateOutInSql_AndMapsIsGateOutOnResponse()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var evGatedOutFlagged = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU3000001", "A-2-A", "VISIT-FL-1", now.AddSeconds(-10));
        evGatedOutFlagged.IsGateOut = true;
        var evActiveFlagged = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU3000002", "A-2-B", "VISIT-FL-2", now.AddSeconds(-20));
        evActiveFlagged.IsGateOut = false;

        YardEvent[] allEvents = [evGatedOutFlagged, evActiveFlagged];
        await db.YardEvents.AddRangeAsync(allEvents);
        await db.SaveChangesAsync();

        try
        {
            var handler = new ListYardEventsHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()),
                NullGateOutStatusReader.Instance);

            var recent = await handler.Handle(
                new ListYardEventsQuery(
                    Limit: 10,
                    EventStatus: YardEventStatus.Drop,
                    ExcludeUnknown: true,
                    ExcludeGateOut: true),
                CancellationToken.None);

            var recentItem = Assert.Single(recent);
            Assert.Equal(evActiveFlagged.Id, recentItem.Id);
            Assert.False(recentItem.IsGateOut);

            // Default GET /api/yard-events returns both with accurate isGateOut flag
            var all = await handler.Handle(
                new ListYardEventsQuery(EventStatus: YardEventStatus.Drop),
                CancellationToken.None);

            Assert.Equal(2, all.Count);
            var mappedGatedOut = YardEventResponse.FromDto(all.Single(x => x.Id == evGatedOutFlagged.Id));
            var mappedActive = YardEventResponse.FromDto(all.Single(x => x.Id == evActiveFlagged.Id));
            Assert.True(mappedGatedOut.IsGateOut);
            Assert.False(mappedActive.IsGateOut);
        }
        finally
        {
            db.YardEvents.RemoveRange(allEvents);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task IsGateOut_BackfillAndSelfHeal_UpdateMissedHistoricalRowsWithoutAffectingReentry()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var evHistoricalGatedOut = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU4000001", "A-3-A", "VISIT-BH-1", now.AddSeconds(-120));
        var evActiveReentry = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU4000001", "A-3-B", "VISIT-BH-2", now.AddSeconds(-10));
        var evMissedSelfHeal = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU4000002", "A-3-C", "VISIT-BH-OUT", now.AddSeconds(-20));

        YardEvent[] allEvents = [evHistoricalGatedOut, evActiveReentry, evMissedSelfHeal];
        await db.YardEvents.AddRangeAsync(allEvents);
        await db.SaveChangesAsync();

        try
        {
            var backfillReader = new FakeGateOutStatusReader(
                new GateOutStatusResult(
                    new HashSet<string>(["VISIT-BH-1"], StringComparer.OrdinalIgnoreCase),
                    new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["MSCU4000001"] = now.AddSeconds(-60)
                    }));

            await YardEventGateOutHelper.BackfillExistingYardEventsAsync(db, backfillReader);

            var historicalDb = await db.YardEvents.AsNoTracking().SingleAsync(x => x.Id == evHistoricalGatedOut.Id);
            var reentryDb = await db.YardEvents.AsNoTracking().SingleAsync(x => x.Id == evActiveReentry.Id);
            Assert.True(historicalDb.IsGateOut);
            Assert.False(reentryDb.IsGateOut);

            // Now simulate a Gate-Out whose cross-DB update was missed; recent query self-heals is_gate_out = true
            var selfHealReader = new FakeGateOutStatusReader(
                new GateOutStatusResult(
                    new HashSet<string>(["VISIT-BH-OUT"], StringComparer.OrdinalIgnoreCase),
                    new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase)));

            var handler = new ListYardEventsHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()),
                selfHealReader);

            var recent = await handler.Handle(
                new ListYardEventsQuery(
                    Limit: 10,
                    EventStatus: YardEventStatus.Drop,
                    ExcludeUnknown: true,
                    ExcludeGateOut: true),
                CancellationToken.None);

            var remaining = Assert.Single(recent);
            Assert.Equal(evActiveReentry.Id, remaining.Id);

            var healedDb = await db.YardEvents.AsNoTracking().SingleAsync(x => x.Id == evMissedSelfHeal.Id);
            Assert.True(healedDb.IsGateOut);
        }
        finally
        {
            db.YardEvents.RemoveRange(allEvents);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task GetRecentDropEvents_DistinctByContainer_ReturnsOnlyLatestPerUniqueContainer_AndHonorsLimit()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        // Container A has 3 drops (oldest -> middle -> latest); should return only A3
        var evA1 = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU3000001", "A-1-A", "VISIT-A1", now.AddSeconds(-60));
        var evA2 = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU3000001", "A-2-A", "VISIT-A2", now.AddSeconds(-40));
        var evA3 = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU3000001", "B-3-B", "VISIT-A3", now.AddSeconds(-10));

        // Container B has 2 drops (differing in whitespace/casing); should return only B2
        var evB1 = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU3000002", "C-1-A", "VISIT-B1", now.AddSeconds(-50));
        var evB2 = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, " mscu3000002 ", "C-2-A", "VISIT-B2", now.AddSeconds(-20));

        // Container C has 1 drop older than A1/B1; should still be returned when Limit = 3 unique containers
        var evC1 = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MSCU3000003", "D-1-A", "VISIT-C1", now.AddSeconds(-70));

        YardEvent[] allEvents = [evA1, evA2, evA3, evB1, evB2, evC1];
        await db.YardEvents.AddRangeAsync(allEvents);
        await db.SaveChangesAsync();

        try
        {
            var handler = new ListYardEventsHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()),
                NullGateOutStatusReader.Instance);

            var uniqueRecent = await handler.Handle(
                new ListYardEventsQuery(
                    Limit: 3,
                    EventStatus: YardEventStatus.Drop,
                    ExcludeUnknown: true,
                    ExcludeGateOut: true,
                    DistinctByContainer: true),
                CancellationToken.None);

            Assert.Equal(3, uniqueRecent.Count);
            Assert.Equal(evA3.Id, uniqueRecent[0].Id);
            Assert.Equal("B-3-B", uniqueRecent[0].ParkingSpotName);
            Assert.Equal(evB2.Id, uniqueRecent[1].Id);
            Assert.Equal("C-2-A", uniqueRecent[1].ParkingSpotName);
            Assert.Equal(evC1.Id, uniqueRecent[2].Id);

            // Without DistinctByContainer, all 6 records remain returned when unlimited
            var nonDistinct = await handler.Handle(
                new ListYardEventsQuery(
                    EventStatus: YardEventStatus.Drop,
                    ExcludeUnknown: true,
                    ExcludeGateOut: true,
                    DistinctByContainer: false),
                CancellationToken.None);

            Assert.Equal(6, nonDistinct.Count);
        }
        finally
        {
            db.YardEvents.RemoveRange(allEvents);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task OnlyLiveInYard_ExcludesPickedMovedToUnknownClosedPlacementTaskPickupAndWhitespaceGatedOut_AndProjectsTaskMove()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        static Polygon MakeSpotPolygon(double lon, double lat)
        {
            const double d = 0.00002;
            return new Polygon(new LinearRing(
            [
                new Coordinate(lon, lat),
                new Coordinate(lon + d, lat),
                new Coordinate(lon + d, lat + d),
                new Coordinate(lon, lat + d),
                new Coordinate(lon, lat)
            ])) { SRID = 4326 };
        }

        var spotLive = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 1,
            Name = "A-1-A",
            Bay = "A",
            StackNumber = 1,
            RowCode = "A",
            Boundary = MakeSpotPolygon(73.0468, 18.9037),
            Center = new Point(73.04681, 18.90371) { SRID = 4326 },
            IsActive = true
        };
        var spotOld = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 3,
            Name = "B-1-A",
            Bay = "B",
            StackNumber = 1,
            RowCode = "A",
            Boundary = MakeSpotPolygon(73.0470, 18.9038),
            Center = new Point(73.04701, 18.90381) { SRID = 4326 },
            IsActive = true
        };
        var spotNewTarget = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 5,
            Name = "C-3-B",
            Bay = "C",
            StackNumber = 3,
            RowCode = "B",
            Boundary = MakeSpotPolygon(73.0472, 18.9039),
            Center = new Point(73.04721, 18.90391) { SRID = 4326 },
            IsActive = true
        };
        var spotLegacyOverwritten = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 7,
            Name = "D-1-A",
            Bay = "D",
            StackNumber = 1,
            RowCode = "A",
            Boundary = MakeSpotPolygon(73.0474, 18.9040),
            Center = new Point(73.04741, 18.90401) { SRID = 4326 },
            IsActive = true
        };
        await db.ParkingSpots.AddRangeAsync(spotLive, spotOld, spotNewTarget, spotLegacyOverwritten);

        // 1. Live container at A-1-A-G with active placement
        var pLive = new ContainerPlacement
        {
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spotLive.Id,
            ParkingSpotName = "A-1-A-G",
            ContainerNumber = "LIVE0000001",
            Size = ContainerSize.Ft20,
            Bay = "A",
            LogicalStackNumber = 1,
            RowCode = "A",
            Tier = 1,
            ParkingLocation = "A-1-A-G",
            Position = "1",
            PlacementPoint = spotLive.Center!,
            PlacedAt = now.AddMinutes(-20)
        };
        pLive.Cells.Add(new PlacementCell { ParkingSpotId = spotLive.Id, Tier = 1, OccupiedAt = now.AddMinutes(-20) });

        // 2. Container dropped at B-1-A-G via YardEvent, then moved via Task to C-3-B-1 (old placement closed, new placement active)
        var pMovedOld = new ContainerPlacement
        {
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spotOld.Id,
            ParkingSpotName = "B-1-A-G",
            ContainerNumber = "MOVE0000002",
            Size = ContainerSize.Ft20,
            Bay = "B",
            LogicalStackNumber = 1,
            RowCode = "A",
            Tier = 1,
            ParkingLocation = "B-1-A-G",
            Position = "1",
            PlacementPoint = spotOld.Center!,
            PlacedAt = now.AddMinutes(-30),
            RemovedAt = now.AddMinutes(-5),
            RemovedByEventId = "TSK-MOVE"
        };
        pMovedOld.Cells.Add(new PlacementCell { ParkingSpotId = spotOld.Id, Tier = 1, OccupiedAt = now.AddMinutes(-30), ReleasedAt = now.AddMinutes(-5) });

        var pMovedNew = new ContainerPlacement
        {
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spotNewTarget.Id,
            ParkingSpotName = "C-3-B-1",
            ContainerNumber = "MOVE0000002",
            Size = ContainerSize.Ft20,
            Bay = "C",
            LogicalStackNumber = 3,
            RowCode = "B",
            Tier = 2,
            ParkingLocation = "C-3-B-1",
            Position = "3",
            PlacementPoint = spotNewTarget.Center!,
            PlacedAt = now.AddMinutes(-5)
        };
        pMovedNew.Cells.Add(new PlacementCell { ParkingSpotId = spotNewTarget.Id, Tier = 2, OccupiedAt = now.AddMinutes(-5) });

        // 3. Container whose placement was closed by a Pick / Pickup
        var pClosed = new ContainerPlacement
        {
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spotOld.Id,
            ParkingSpotName = "B-1-A-1",
            ContainerNumber = "CLSD0000003",
            Size = ContainerSize.Ft20,
            Bay = "B",
            LogicalStackNumber = 1,
            RowCode = "A",
            Tier = 2,
            ParkingLocation = "B-1-A-1",
            Position = "1",
            PlacementPoint = spotOld.Center!,
            PlacedAt = now.AddMinutes(-25),
            RemovedAt = now.AddMinutes(-3),
            RemovedByEventId = "PICK-1"
        };

        // 4. Newer container now occupies D-1-A-G, displacing an unlinked legacy drop
        var pOccupant = new ContainerPlacement
        {
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spotLegacyOverwritten.Id,
            ParkingSpotName = "D-1-A-G",
            ContainerNumber = "LIVE0000007",
            Size = ContainerSize.Ft20,
            Bay = "D",
            LogicalStackNumber = 1,
            RowCode = "A",
            Tier = 1,
            ParkingLocation = "D-1-A-G",
            Position = "1",
            PlacementPoint = spotLegacyOverwritten.Center!,
            PlacedAt = now.AddMinutes(-4)
        };
        pOccupant.Cells.Add(new PlacementCell { ParkingSpotId = spotLegacyOverwritten.Id, Tier = 1, OccupiedAt = now.AddMinutes(-4) });

        await db.ContainerPlacements.AddRangeAsync(pLive, pMovedOld, pMovedNew, pClosed, pOccupant);

        var evLive = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "LIVE0000001", "A-1-A-G", "VIS-1", now.AddMinutes(-20));
        evLive.ParkingSpotId = spotLive.Id;
        evLive.Tier = "G";
        evLive.PlacementId = pLive.Id;

        var evMoved = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "MOVE0000002", "B-1-A-G", "VIS-2", now.AddMinutes(-30));
        evMoved.ParkingSpotId = spotOld.Id;
        evMoved.Tier = "G";
        evMoved.PlacementId = pMovedOld.Id;

        var evClosedPlacement = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "CLSD0000003", "B-1-A-1", "VIS-3", now.AddMinutes(-25));
        evClosedPlacement.ParkingSpotId = spotOld.Id;
        evClosedPlacement.Tier = "1";
        evClosedPlacement.PlacementId = pClosed.Id;

        // 5. Picked up container (unlinked drop followed by PICK event)
        var evPickedDrop = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "PICK0000004", "E-1-A-G", "VIS-4", now.AddMinutes(-40));
        var evPickedPick = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Pick, "PICK0000004", "E-1-A-G", "VIS-4", now.AddMinutes(-2));

        // 6. Drop followed by DROP at UNKNOWN
        var evUnknownMovedDrop = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "UNKN0000005", "E-2-A-G", "VIS-5", now.AddMinutes(-35));
        var evUnknownMovedLatest = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "UNKN0000005", "UNKNOWN", "VIS-5", now.AddMinutes(-1));

        // 7. Gated out container with space in Gate container number
        var evGateOut = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "GOUT0000006", "E-3-A-G", "VIS-6", now.AddMinutes(-15));

        // 8. Legacy unlinked drop displaced by pOccupant, plus occupant's own drop event
        var evDisplaced = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "DISP0000008", "D-1-A-G", "VIS-8", now.AddMinutes(-50));
        evDisplaced.ParkingSpotId = spotLegacyOverwritten.Id;
        evDisplaced.Tier = "G";
        var evOccupant = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "LIVE0000007", "D-1-A-G", "VIS-7", now.AddMinutes(-4));
        evOccupant.ParkingSpotId = spotLegacyOverwritten.Id;
        evOccupant.Tier = "G";
        evOccupant.PlacementId = pOccupant.Id;

        // 9. Unlinked drop removed by a completed PICKUP task
        var evTaskPickup = BuildYardEvent(clientId, siteId, $"SRC-{Guid.NewGuid():N}"[..16], YardEventStatus.Drop, "TPICK000009", "F-1-A-G", "VIS-9", now.AddMinutes(-45));
        var completedPickupTask = new YardTask
        {
            Id = $"TSK-P-{Guid.NewGuid():N}"[..16],
            ClientId = clientId,
            SiteId = siteId,
            Type = TaskType.PICKUP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.COMPLETED,
            Sla = SlaState.ON_TRACK,
            ContainerNo = "TPICK000009",
            Source = "F-1-A-G",
            Destination = "GATE",
            CreatedBy = "test",
            CreatedAt = now.AddMinutes(-10),
            UpdatedAt = now.AddMinutes(-2),
            CompletedAt = now.AddMinutes(-2)
        };
        await db.Tasks.AddAsync(completedPickupTask);

        YardEvent[] allEvents =
        [
            evLive, evMoved, evClosedPlacement,
            evPickedDrop, evPickedPick,
            evUnknownMovedDrop, evUnknownMovedLatest,
            evGateOut, evDisplaced, evOccupant, evTaskPickup
        ];
        await db.YardEvents.AddRangeAsync(allEvents);
        await db.SaveChangesAsync();

        var gateOutReader = new FakeGateOutStatusReader(new GateOutStatusResult(
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase)
            {
                ["GOUT 0000006"] = now.AddMinutes(-1)
            }));

        try
        {
            var handler = new ListYardEventsHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()),
                gateOutReader);

            var live = await handler.Handle(
                new ListYardEventsQuery(
                    Limit: 2500,
                    EventStatus: YardEventStatus.Drop,
                    ExcludeUnknown: true,
                    ExcludeGateOut: true,
                    DistinctByContainer: true,
                    OnlyLiveInYard: true),
                CancellationToken.None);

            Assert.Equal(3, live.Count);

            // 1. LIVE0000007 (t - 4m) at D-1-A-G
            Assert.Equal("LIVE0000007", live[0].ContainerNumber);
            Assert.Equal("D-1-A-G", live[0].ParkingSpotName);

            // 2. MOVE0000002 moved from B-1-A-G to C-3-B-1 (t - 5m) via active placement
            Assert.Equal("MOVE0000002", live[1].ContainerNumber);
            Assert.Equal("C-3-B-1", live[1].ParkingSpotName);
            Assert.Equal("1", live[1].Tier);
            Assert.Equal(spotNewTarget.Id, live[1].ParkingSpotId);
            Assert.Equal(pMovedNew.Id, live[1].PlacementId);

            // 3. LIVE0000001 (t - 20m) at A-1-A-G
            Assert.Equal("LIVE0000001", live[2].ContainerNumber);
            Assert.Equal("A-1-A-G", live[2].ParkingSpotName);

            // Gated-out container with whitespace difference was also self-healed
            var healedGateOut = await db.YardEvents.AsNoTracking().SingleAsync(x => x.Id == evGateOut.Id);
            Assert.True(healedGateOut.IsGateOut);
        }
        finally
        {
            db.ChangeTracker.Clear();
            db.Tasks.Remove(completedPickupTask);
            db.YardEvents.RemoveRange(allEvents);
            var placements = await db.ContainerPlacements.Include(x => x.Cells)
                .Where(x => x.ClientId == clientId && x.SiteId == siteId).ToListAsync();
            db.ContainerPlacements.RemoveRange(placements);
            var spots = await db.ParkingSpots
                .Where(x => x.ClientId == clientId && x.SiteId == siteId).ToListAsync();
            db.ParkingSpots.RemoveRange(spots);
            await db.SaveChangesAsync();
        }
    }

    private sealed class FakeGateOutStatusReader(GateOutStatusResult result) : IGateOutStatusReader
    {
        public Task<GateOutStatusResult> GetGateOutStatusAsync(
            Guid clientId,
            Guid siteId,
            IReadOnlyCollection<string> containerNumbers,
            IReadOnlyCollection<string> visitIds,
            CancellationToken ct = default)
            => Task.FromResult(result);
    }

    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId, Guid userId) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext() => new(userId, clientId, siteId);
    }

    private sealed class SpyLogger<T> : ILogger<T>
    {
        public bool HasWarningsOrErrors { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
            {
                HasWarningsOrErrors = true;
            }
        }
    }
}
