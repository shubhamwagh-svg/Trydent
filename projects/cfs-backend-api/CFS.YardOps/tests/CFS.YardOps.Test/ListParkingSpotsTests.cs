using CFS.YardOps.Api.Endpoints.Queries;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Queries;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class ListParkingSpotsTests
{
    private const string ConnectionString = "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    [Fact]
    public async Task ListParkingSpotsHandler_ReturnsAllFourBoundaryCornersAndCenterCoordinates()
    {
        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;

        await using var db = new YardOpsDbContext(options);

        var sampleSpot = await db.ParkingSpots
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.IsActive);

        if (sampleSpot is null) return;

        var handler = new ListParkingSpotsHandler(
            db,
            new FakeRequestContextAccessor(sampleSpot.ClientId, sampleSpot.SiteId, Guid.NewGuid()));

        var results = await handler.Handle(new ListParkingSpotsQuery(), CancellationToken.None);

        Assert.NotEmpty(results);
        var matched = Assert.Single(results, r => r.Id == sampleSpot.Id);

        Assert.Equal(sampleSpot.Name, matched.Name);
        Assert.Equal(sampleSpot.Center?.X, matched.CenterLongitude);
        Assert.Equal(sampleSpot.Center?.Y, matched.CenterLatitude);

        var ring = sampleSpot.Boundary.Coordinates;
        Assert.True(ring.Length >= 4);

        Assert.NotNull(matched.Coordinates);
        Assert.Equal(4, matched.Coordinates!.Count);
        Assert.Equal(ring[0].Y, matched.Latitude1);
        Assert.Equal(ring[0].X, matched.Longitude1);
        Assert.Equal(ring[1].Y, matched.Latitude2);
        Assert.Equal(ring[1].X, matched.Longitude2);
        Assert.Equal(ring[2].Y, matched.Latitude3);
        Assert.Equal(ring[2].X, matched.Longitude3);
        Assert.Equal(ring[3].Y, matched.Latitude4);
        Assert.Equal(ring[3].X, matched.Longitude4);

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(ring[i].Y, matched.Coordinates[i].Lat);
            Assert.Equal(ring[i].X, matched.Coordinates[i].Lng);
        }

        // Verify backward-compatible 10-argument ParkingSpotResponse constructor still works
        var legacyResponse = new ParkingSpotResponse(
            matched.Id,
            matched.Name,
            matched.Bay,
            matched.StackNumber,
            matched.Row,
            matched.SourceRowNumber,
            matched.MaxTier,
            matched.ActiveContainers,
            matched.CenterLongitude,
            matched.CenterLatitude);
        Assert.Null(legacyResponse.Coordinates);
        Assert.Null(legacyResponse.Latitude1);
    }

    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId, Guid userId) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext() => new(userId, clientId, siteId);
    }
}
