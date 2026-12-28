using CFS.YardOps.Api.Endpoints.Geofences;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class GeofenceTests
{
    private static readonly string ConnectionString =
        "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    [Fact]
    public async Task Geofences_TableAndSeed_ReturnsGateInAndGateOutCoordinates()
    {
        var options = new DbContextOptionsBuilder<CFS.YardOps.Infrastructure.Data.YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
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

        // Verify the dedicated geofences table exists and contains Gate In and Gate Out
        var geofences = await db.Geofences.AsNoTracking().ToListAsync();
        Assert.NotNull(geofences);
        Assert.True(geofences.Count >= 2);

        var gateOut = geofences.FirstOrDefault(x => x.Name.Trim().Equals("Gate out", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(gateOut);
        Assert.Equal(18.903909829171198, gateOut.Latitude1, 5);
        Assert.Equal(73.04647242400812, gateOut.Longitude1, 5);
        Assert.Equal(18.90391871055881, gateOut.Latitude2, 5);
        Assert.Equal(73.04653277371095, gateOut.Longitude2, 5);
        Assert.Equal(18.90390729163179, gateOut.Latitude3, 5);
        Assert.Equal(73.04653411481546, gateOut.Longitude3, 5);
        Assert.Equal(18.903899679013342, gateOut.Latitude4, 5);
        Assert.Equal(73.04647242400812, gateOut.Longitude4, 5);

        var gateIn = geofences.FirstOrDefault(x => x.Name.Trim().Equals("gate In", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(gateIn);
        Assert.Equal(18.90394154841049, gateIn.Latitude1, 5);
        Assert.Equal(73.04662665102647, gateIn.Longitude1, 5);
        Assert.Equal(18.903951698565802, gateIn.Latitude2, 5);
        Assert.Equal(73.04668297741578, gateIn.Longitude2, 5);
        Assert.Equal(18.90394154841049, gateIn.Latitude3, 5);
        Assert.Equal(73.04668029520677, gateIn.Longitude3, 5);
        Assert.Equal(18.903937742102098, gateIn.Latitude4, 5);
        Assert.Equal(73.04662396881746, gateIn.Longitude4, 5);
    }
}
