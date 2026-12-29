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
public sealed class GetContainerDropYardEventsTests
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

    private static YardEvent BuildYardEvent(
        Guid clientId,
        Guid siteId,
        YardEventStatus status,
        string containerNumber,
        string? spotName,
        DateTimeOffset timestamp) => new()
    {
        Id = Guid.NewGuid(),
        ClientId = clientId,
        SiteId = siteId,
        SourceEventId = $"SRC-{Guid.NewGuid():N}"[..20],
        VisitId = "VISIT-" + Guid.NewGuid().ToString("N")[..6],
        EventType = status == YardEventStatus.Drop ? "STACKER_DROP" : "STACKER_PICK",
        EventStatus = status,
        DeviceId = "EDGE-STACKER-01",
        CapturedAt = timestamp,
        EventTimestamp = timestamp,
        ContainerNumber = containerNumber,
        ContainerConfidence = 0.98,
        ContainerSize = ContainerSize.Ft20,
        GpsPoint = new Point(73.0468, 18.9037) { SRID = 4326 },
        ParkingSpotName = spotName,
        CreatedAt = timestamp
    };

    [Fact]
    public async Task Handle_WhenArrivalExists_ReturnsOnlyDropEventsAfterLatestArrival()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var containerNo = "CDRP" + Random.Shared.Next(1000000, 9999999);
        var arrivalAt = now.AddMinutes(-50);

        var oldTripDrop = BuildYardEvent(clientId, siteId, YardEventStatus.Drop, containerNo, "A-1-A", now.AddMinutes(-120));
        var drop1AfterArrival = BuildYardEvent(clientId, siteId, YardEventStatus.Drop, containerNo, "B-2-B", now.AddMinutes(-40));
        var pickBetweenDrops = BuildYardEvent(clientId, siteId, YardEventStatus.Pick, containerNo, "B-2-B", now.AddMinutes(-30));
        var drop2AfterArrival = BuildYardEvent(clientId, siteId, YardEventStatus.Drop, containerNo, "UNKNOWN", now.AddMinutes(-10));
        var otherContainerDrop = BuildYardEvent(clientId, siteId, YardEventStatus.Drop, "OTHR" + Random.Shared.Next(1000000, 9999999), "C-3-C", now.AddMinutes(-5));

        YardEvent[] allEvents = [oldTripDrop, drop1AfterArrival, pickBetweenDrops, drop2AfterArrival, otherContainerDrop];
        await db.YardEvents.AddRangeAsync(allEvents);
        await db.SaveChangesAsync();

        try
        {
            var handler = new GetContainerDropYardEventsHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()),
                new FakeGateArrivalReader(arrivalAt));

            var result = await handler.Handle(
                new GetContainerDropYardEventsQuery($"  {containerNo.ToLowerInvariant()}  "),
                CancellationToken.None);

            Assert.Equal(2, result.Count);
            Assert.Equal(drop2AfterArrival.Id, result[0].Id);
            Assert.Equal(drop1AfterArrival.Id, result[1].Id);
        }
        finally
        {
            db.YardEvents.RemoveRange(allEvents);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Handle_WhenNoArrivalFound_ReturnsLast5DropEventsOnly()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var containerNo = "CFBK" + Random.Shared.Next(1000000, 9999999);

        var drops = Enumerable.Range(1, 7)
            .Select(i => BuildYardEvent(clientId, siteId, YardEventStatus.Drop, containerNo, $"A-{i}-A", now.AddMinutes(-i * 10)))
            .ToArray();
        var recentPick = BuildYardEvent(clientId, siteId, YardEventStatus.Pick, containerNo, "A-1-A", now.AddMinutes(-2));

        YardEvent[] allEvents = [.. drops, recentPick];
        await db.YardEvents.AddRangeAsync(allEvents);
        await db.SaveChangesAsync();

        try
        {
            var handler = new GetContainerDropYardEventsHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()),
                NullGateArrivalReader.Instance);

            var result = await handler.Handle(new GetContainerDropYardEventsQuery(containerNo), CancellationToken.None);

            Assert.Equal(5, result.Count);
            Assert.Equal(drops[0].Id, result[0].Id);
            Assert.Equal(drops[4].Id, result[4].Id);
        }
        finally
        {
            db.YardEvents.RemoveRange(allEvents);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Handle_WhenContainerNumberIsUnknown_ReturnsEmptyList()
    {
        await using var db = CreateDbContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        var unknownEvent = BuildYardEvent(clientId, siteId, YardEventStatus.Drop, "UNKNOWN", "A-1-A", now);
        await db.YardEvents.AddAsync(unknownEvent);
        await db.SaveChangesAsync();

        try
        {
            var handler = new GetContainerDropYardEventsHandler(
                db,
                new FakeRequestContextAccessor(clientId, siteId, Guid.NewGuid()),
                NullGateArrivalReader.Instance);

            Assert.Empty(await handler.Handle(new GetContainerDropYardEventsQuery("UNKNOWN"), CancellationToken.None));
            Assert.Empty(await handler.Handle(new GetContainerDropYardEventsQuery("unknown-1"), CancellationToken.None));
        }
        finally
        {
            db.YardEvents.Remove(unknownEvent);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public void Validator_WhenContainerNumberIsBlank_FailsValidation()
    {
        var validator = new GetContainerDropYardEventsQueryValidator();
        validator.TestValidate(new GetContainerDropYardEventsQuery("")).ShouldHaveValidationErrorFor(x => x.ContainerNumber);
        validator.TestValidate(new GetContainerDropYardEventsQuery("   ")).ShouldHaveValidationErrorFor(x => x.ContainerNumber);
        validator.TestValidate(new GetContainerDropYardEventsQuery("MSCU1234567")).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task GateArrivalReader_ReadsGateDatabaseSchemaWithoutSqlErrors()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:YardOps"] = ConnectionString
            })
            .Build();

        await using var reader = new GateArrivalReader(config, NullLogger<GateArrivalReader>.Instance);

        var missing = await reader.GetLatestArrivalAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "NONEXISTENT9999999",
            CancellationToken.None);

        Assert.Null(missing);
    }

    private sealed class FakeRequestContextAccessor(Guid clientId, Guid siteId, Guid userId) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext() => new(userId, clientId, siteId);
    }

    private sealed class FakeGateArrivalReader(DateTimeOffset? arrivalAt) : IGateArrivalReader
    {
        public Task<DateTimeOffset?> GetLatestArrivalAsync(
            Guid clientId,
            Guid siteId,
            string containerNumber,
            CancellationToken ct = default) => Task.FromResult(arrivalAt);
    }
}
