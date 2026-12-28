using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Queries;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class GateOutLocationAndSelfHealTests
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

    private static Polygon MakeSpotPolygon(double lon, double lat)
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

    [Fact]
    public async Task LocationAndOccupancyHandlers_WhenGatedOut_SelfHealPlacementAndExcludeFromYard()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var containerNo = "YGOUT" + Random.Shared.Next(100000, 999999);

        var spot = new ParkingSpot
        {
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = 1,
            Name = "Z-1-A",
            Bay = "Z",
            StackNumber = 1,
            RowCode = "A",
            Boundary = MakeSpotPolygon(73.06, 18.91),
            IsActive = true
        };
        await db.ParkingSpots.AddAsync(spot);

        var placement = new ContainerPlacement
        {
            ClientId = clientId,
            SiteId = siteId,
            ParkingSpotId = spot.Id,
            ParkingSpotName = spot.Name,
            ContainerNumber = containerNo,
            Size = ContainerSize.Ft20,
            Bay = "Z",
            LogicalStackNumber = 1,
            RowCode = "A",
            Tier = 1,
            ParkingLocation = "Z-1-A-G",
            Position = "1",
            PlacementPoint = spot.Boundary.Centroid,
            PlacedAt = now.AddMinutes(-10)
        };
        placement.Cells.Add(new PlacementCell
        {
            ParkingSpotId = spot.Id,
            Tier = 1,
            OccupiedAt = now.AddMinutes(-10)
        });
        await db.ContainerPlacements.AddAsync(placement);
        await db.SaveChangesAsync();

        try
        {
            var gateOutAt = now.AddMinutes(-1);
            var gateOutReader = new FakeGateOutStatusReader(new GateOutStatusResult(
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase)
                {
                    [containerNo] = gateOutAt
                }));
            var ctx = new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid());

            var occupancyHandler = new GetOccupancyHandler(db, ctx, gateOutReader);
            var occupancy = await occupancyHandler.Handle(new GetOccupancyQuery(spot.Id), CancellationToken.None);
            Assert.Empty(occupancy.Containers);

            db.ChangeTracker.Clear();
            var healedPlacement = await db.ContainerPlacements.Include(x => x.Cells).AsNoTracking().FirstAsync(x => x.Id == placement.Id);
            Assert.Equal(gateOutAt, healedPlacement.RemovedAt);
            Assert.All(healedPlacement.Cells, c => Assert.Equal(gateOutAt, c.ReleasedAt));

            var locationHandler = new GetContainerLocationHandler(db, ctx, gateOutReader);
            var location = await locationHandler.Handle(new GetContainerLocationQuery(containerNo), CancellationToken.None);
            Assert.Null(location);

            var taskService = new TaskService(db, gateOutReader: gateOutReader);
            var detail = await taskService.GetContainerDetailAsync(clientId, siteId, containerNo, CancellationToken.None);
            Assert.Equal("Gate Out", detail.Location);
            Assert.NotNull(detail.Gate);
            Assert.Equal("GATE_OUT", detail.Gate!.Status);
            Assert.Equal(gateOutAt, detail.Gate.At);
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

    private sealed class FakeGateOutStatusReader(GateOutStatusResult result) : IGateOutStatusReader
    {
        public Task<GateOutStatusResult> GetGateOutStatusAsync(
            Guid clientId,
            Guid siteId,
            IReadOnlyCollection<string> containerNumbers,
            IReadOnlyCollection<string> visitIds,
            CancellationToken ct = default) => Task.FromResult(result);
    }
}
