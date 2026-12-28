using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Infrastructure.Data;
using CFS.Gate.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class InventoryPendingItemsTests
{
    private static GateDbContext CreateDummyContext()
    {
        var options = new DbContextOptionsBuilder<GateDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=postgres;Password=unused")
            .Options;
        return new GateDbContext(options);
    }

    private sealed class StubAlertReader(IReadOnlyList<ContainerAlertDto> alerts) : ICrossServiceAlertReader
    {
        public Task<IReadOnlyList<ContainerAlertDto>> GetContainerAlertsAsync(
            Guid clientId,
            Guid siteId,
            string containerNo,
            CancellationToken ct) => Task.FromResult(alerts);
    }

    private sealed class StubYardTaskLocationReader(
        Dictionary<string, string>? blockZones = null) : IYardTaskLocationReader
    {
        public Task<Dictionary<string, ContainerTaskLocationInfo>> GetLatestTaskLocationsAsync(
            Guid clientId, Guid siteId, IReadOnlyCollection<string>? containerNumbers, CancellationToken ct) =>
            Task.FromResult(new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase));

        public Task<Dictionary<string, string>> GetBlockZonesAsync(Guid siteId, CancellationToken ct) =>
            Task.FromResult(blockZones ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Customs_GetWithoutDataReturnsNulls_AndUpsertSavesRealData()
    {
        await using var db = CreateDummyContext();
        var repo = new InventoryRepository(db, NullLogger<InventoryRepository>.Instance);

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var containerNo = "CUST0000001";

        var empty = await repo.GetCustomsAsync(clientId, siteId, containerNo, CancellationToken.None);
        Assert.Null(empty.CustomsStatus);
        Assert.Null(empty.Cha);
        Assert.Null(empty.BillOfEntry);
        Assert.Null(empty.Examination);
        Assert.Null(empty.DutyPayment);

        var examAt = DateTimeOffset.Parse("2026-12-23T09:00:00Z");
        var saved = await repo.UpsertCustomsAsync(
            clientId,
            siteId,
            containerNo,
            new UpsertCustomsRequestDto("Cleared", "Global CHA LLP", "BOE-99881", examAt, "Paid"),
            "customs.officer",
            CancellationToken.None);

        Assert.Equal("Cleared", saved.CustomsStatus);
        Assert.Equal("Global CHA LLP", saved.Cha);
        Assert.Equal("BOE-99881", saved.BillOfEntry);
        Assert.Equal(examAt, saved.Examination);
        Assert.Equal("Paid", saved.DutyPayment);

        var fetched = await repo.GetCustomsAsync(clientId, siteId, containerNo, CancellationToken.None);
        Assert.Equal("Cleared", fetched.CustomsStatus);
        Assert.Equal("BOE-99881", fetched.BillOfEntry);
    }

    [Fact]
    public async Task Alerts_DoesNotSynthesizeFakeDwellAlert_AndReturnsRealAlertsFromReader()
    {
        await using var db = CreateDummyContext();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var containerNo = "ALRT0000001";

        // 1. No alerts in Alerts service -> empty list (no fake "a1" dwell alert even for old containers)
        var repoEmpty = new InventoryRepository(
            db,
            NullLogger<InventoryRepository>.Instance,
            alertReader: new StubAlertReader(Array.Empty<ContainerAlertDto>()));
        var emptyAlerts = await repoEmpty.GetAlertsAsync(clientId, siteId, containerNo, CancellationToken.None);
        Assert.Empty(emptyAlerts);

        // 2. Real alerts returned from CFS.Alerts service reader
        var now = DateTimeOffset.UtcNow;
        var realAlert = new ContainerAlertDto("ALT-000123", now, "High", "DWELL_OVER_30_DAYS", "Container dwell over 30 days", "Open");
        var repoWithAlert = new InventoryRepository(
            db,
            NullLogger<InventoryRepository>.Instance,
            alertReader: new StubAlertReader([realAlert]));
        var alerts = await repoWithAlert.GetAlertsAsync(clientId, siteId, containerNo, CancellationToken.None);

        var single = Assert.Single(alerts);
        Assert.Equal("ALT-000123", single.AlertId);
        Assert.Equal("DWELL_OVER_30_DAYS", single.Type);
        Assert.Equal("Open", single.Status);
    }

    [Fact]
    public async Task Sorting_SupportsAllNewColumnKeys_AscAndDesc()
    {
        var t0 = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        var items = new[]
        {
            MakeItem("MSCU1000001", "40' Dry", "42G1", "MSC", "Export", "Beta Customer", "B-1-A-1", 0, t0.AddDays(1), null, "Overstay", 10),
            MakeItem("MAEU2000002", "40' Reefer", "45R1", "MAERSK", "Import", "Alpha Customer", "A-2-B-2", 2, t0.AddDays(2), t0.AddDays(5), "Gate Out", 3),
            MakeItem("HLCU3000003", "40' HC", "45G1", "HAPAG", "Empty", "Gamma Customer", "C-3-C-1", 1, t0.AddDays(3), t0.AddDays(4), "In Yard", 5)
        };

        // type_asc: Dry -> HC -> Reefer
        var typeAsc = InventoryDwellSqlHelper.ApplySorting(items, "type_asc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["MSCU1000001", "HLCU3000003", "MAEU2000002"], typeAsc);

        // hold_desc: active_holds > 0 first (descending hold count)
        var holdDesc = InventoryDwellSqlHelper.ApplySorting(items, "hold_desc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["MAEU2000002", "HLCU3000003", "MSCU1000001"], holdDesc);

        // customer_asc
        var custAsc = InventoryDwellSqlHelper.ApplySorting(items, "customer_asc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["MAEU2000002", "MSCU1000001", "HLCU3000003"], custAsc);

        // line_desc
        var lineDesc = InventoryDwellSqlHelper.ApplySorting(items, "line_desc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["MSCU1000001", "MAEU2000002", "HLCU3000003"], lineDesc);

        // status_asc: Gate Out, In Yard, Overstay
        var statusAsc = InventoryDwellSqlHelper.ApplySorting(items, "status_asc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["MAEU2000002", "HLCU3000003", "MSCU1000001"], statusAsc);

        // cargo_desc: Import, Export, Empty
        var cargoDesc = InventoryDwellSqlHelper.ApplySorting(items, "cargo_desc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["MAEU2000002", "MSCU1000001", "HLCU3000003"], cargoDesc);

        // gateout_desc: null gateOutAt treated as MinValue -> populated newest gateOutAt first
        var gateoutDesc = InventoryDwellSqlHelper.ApplySorting(items, "gateout_desc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["MAEU2000002", "HLCU3000003", "MSCU1000001"], gateoutDesc);

        // location_desc & size_desc
        var locDesc = InventoryDwellSqlHelper.ApplySorting(items, "location_desc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["HLCU3000003", "MSCU1000001", "MAEU2000002"], locDesc);
        var sizeDesc = InventoryDwellSqlHelper.ApplySorting(items, "size_desc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["MAEU2000002", "HLCU3000003", "MSCU1000001"], sizeDesc);
    }

    [Fact]
    public void FastSql_AllowsBlockLocationAndIncludeNullYardLocationFilters()
    {
        var criteria = new InventorySearchCriteria(
            Block: "B",
            Location: "B-5-A-1",
            IncludeNullYardLocation: false);

        Assert.True(InventoryDwellSqlHelper.CanUseFastSqlForContainers(criteria));

        var cmd = new NpgsqlCommand();
        var where = InventoryDwellSqlHelper.BuildWhereClauses(criteria, cmd);
        Assert.Contains("block", where, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("effective_location", where, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NOT IN ('GATE OUT', 'IN YARD')", where, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DetailDto_RealMetadataOrNull_NeverFabricatesDemoDefaults()
    {
        var container = InventoryContainer.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "REFR0000001",
            "40' Reefer",
            "MSC",
            "Full",
            "Import",
            "In Yard",
            "A",
            "1",
            "2",
            "1",
            "Customer X",
            "BKG-1",
            null,
            null,
            false,
            DateTimeOffset.UtcNow);

        Assert.Null(container.Zone);
        Assert.Null(container.TemperatureC);
        Assert.False(container.PowerConnected);
        Assert.Null(container.MaxGrossKg);
        Assert.Null(container.PayloadKg);
        Assert.Null(container.ManufactureDate);
    }

    [Fact]
    public void ContainerEvents_ProducesGateInAndGateOutRowsInDateRange()
    {
        var baseTime = DateTimeOffset.UtcNow;
        var container = MakeItem(
            "EVNT0000001", "40' Dry", "42G1", "MSC", "Import", "CustA", "Gate Out",
            0, baseTime, baseTime.AddHours(2), "Gate Out", 0);

        var res = InventoryRepository.BuildContainerEvents(
            [container],
            baseTime.AddMinutes(-5),
            baseTime.AddHours(3),
            "date_desc",
            page: 1,
            pageSize: 25);

        Assert.Equal(2, res.TotalCount);
        Assert.Equal("Gate Out", res.Items[0].Event);
        Assert.Equal("Gate In", res.Items[1].Event);
    }

    private static InventoryContainerDto MakeItem(
        string containerNo,
        string sizeType,
        string isoCode,
        string line,
        string cargoType,
        string customer,
        string location,
        int holds,
        DateTimeOffset gateIn,
        DateTimeOffset? gateOut,
        string yardStatus,
        int days) =>
        new(
            Id: containerNo,
            ContainerNo: containerNo,
            SizeType: sizeType,
            IsoCode: isoCode,
            Line: line,
            FullEmpty: "Full",
            CargoType: cargoType,
            Status: cargoType,
            CurrentLocation: location,
            YardSlot: null,
            YardStatus: yardStatus,
            LastAction: gateOut.HasValue ? "Gate Out" : "Gate In",
            GateInAt: gateIn,
            GateOutAt: gateOut,
            DaysInYard: days,
            ActiveHolds: holds,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: "-",
            TareWeightKg: null,
            GrossWeightKg: null,
            CustomerName: customer,
            Cha: "-",
            BookingNo: "-",
            BoeNo: "-",
            CargoDescription: null,
            Hazardous: false,
            Reefer: sizeType.Contains("Reefer"),
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: gateOut ?? gateIn,
            ActiveHoldCount: holds);
}
