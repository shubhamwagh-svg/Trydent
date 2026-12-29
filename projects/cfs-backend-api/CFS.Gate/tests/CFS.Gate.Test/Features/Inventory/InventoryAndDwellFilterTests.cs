using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Infrastructure.Data;
using CFS.Gate.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class InventoryAndDwellFilterTests
{
    [Fact]
    public void BuildWhereClauses_And_InMemoryFilters_MatchStatusOnEffectiveYardStatus()
    {
        using var cmdInYard = new NpgsqlCommand();
        var sqlInYard = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(Status: "In Yard"), cmdInYard);
        Assert.Contains("effective_yard_status", sqlInYard);
        Assert.Contains("IN ('IN YARD', 'OVERSTAY')", sqlInYard);

        using var cmdOverstay = new NpgsqlCommand();
        var sqlOverstay = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(Status: "Overstay"), cmdOverstay);
        Assert.Contains("UPPER(effective_yard_status) = 'OVERSTAY'", sqlOverstay);

        using var cmdGateOutSpace = new NpgsqlCommand();
        var sqlGateOutSpace = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(Status: "Gate Out"), cmdGateOutSpace);
        Assert.Contains("UPPER(effective_yard_status) = 'GATE OUT'", sqlGateOutSpace);

        using var cmdGateOutHyphen = new NpgsqlCommand();
        var sqlGateOutHyphen = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(Status: "Gate-Out"), cmdGateOutHyphen);
        Assert.Contains("UPPER(effective_yard_status) = 'GATE OUT'", sqlGateOutHyphen);

        var inYardNormal = CreateDto("MSCU1000001", sizeType: "20' GP", isoCode: "22G1", status: "Import", yardStatus: "In Yard", daysInYard: 2);
        var heldOverstay = CreateDto("MSCU1000002", sizeType: "40' HC", isoCode: "45G1", status: "Special Hold", yardStatus: "Overstay", daysInYard: 12, activeHolds: 1);
        var gatedOut = CreateDto("MSCU1000003", sizeType: "20' GP", isoCode: "22G1", status: "Gate-Out", yardStatus: "Gate Out", daysInYard: 5, gateOutAt: DateTimeOffset.UtcNow);

        Assert.True(InventoryDwellSqlHelper.MatchesStatusFilter(inYardNormal, "In Yard"));
        Assert.True(InventoryDwellSqlHelper.MatchesStatusFilter(heldOverstay, "In Yard"));
        Assert.False(InventoryDwellSqlHelper.MatchesStatusFilter(gatedOut, "In Yard"));

        Assert.False(InventoryDwellSqlHelper.MatchesStatusFilter(inYardNormal, "Overstay"));
        Assert.True(InventoryDwellSqlHelper.MatchesStatusFilter(heldOverstay, "Overstay"));

        Assert.True(InventoryDwellSqlHelper.MatchesStatusFilter(gatedOut, "Gate Out"));
        Assert.True(InventoryDwellSqlHelper.MatchesStatusFilter(gatedOut, "Gate-Out"));
    }

    [Fact]
    public void TypeAndSizeFilters_RespectIsoGroupReeferDryHcTank_AndMissingSizeOnlyMatchesAll()
    {
        // Reefers: 20' RF, ISO 22R1, or Reefer flag
        Assert.True(InventoryDwellSqlHelper.MatchesTypeFilter(false, "22R1", "20' RF", "Reefer"));
        Assert.True(InventoryDwellSqlHelper.MatchesTypeFilter(true, "", "", "Reefer"));
        Assert.False(InventoryDwellSqlHelper.MatchesTypeFilter(false, "22R1", "20' RF", "Dry"));

        // Dry: GP, NOT HC
        Assert.True(InventoryDwellSqlHelper.MatchesTypeFilter(false, "22G1", "20' GP", "Dry"));
        Assert.True(InventoryDwellSqlHelper.MatchesTypeFilter(false, "42G1", "40' GP", "Dry"));
        Assert.False(InventoryDwellSqlHelper.MatchesTypeFilter(false, "45G1", "40' HC", "Dry"));
        Assert.False(InventoryDwellSqlHelper.MatchesTypeFilter(false, "22T1", "20' Tank", "Dry"));

        // HC: height code 5 or HC in sizeType
        Assert.True(InventoryDwellSqlHelper.MatchesTypeFilter(false, "45G1", "40' HC", "HC"));
        Assert.True(InventoryDwellSqlHelper.MatchesTypeFilter(false, "45G1", "40'", "HC"));
        Assert.True(InventoryDwellSqlHelper.MatchesTypeFilter(false, "", "40HC", "HC"));
        Assert.False(InventoryDwellSqlHelper.MatchesTypeFilter(false, "42G1", "40' GP", "HC"));

        // Tank: ISO group T or Tank in sizeType
        Assert.True(InventoryDwellSqlHelper.MatchesTypeFilter(false, "22T1", "20' TK", "Tank"));
        Assert.False(InventoryDwellSqlHelper.MatchesTypeFilter(false, "22G1", "20' GP", "Tank"));

        // Missing size: matches ONLY All
        Assert.True(InventoryDwellSqlHelper.MatchesSizeFilter("", "", "All"));
        Assert.False(InventoryDwellSqlHelper.MatchesSizeFilter("", "", "20"));
        Assert.False(InventoryDwellSqlHelper.MatchesSizeFilter("", "", "40"));
        Assert.False(InventoryDwellSqlHelper.MatchesSizeFilter("", "", "45"));
        Assert.False(InventoryDwellSqlHelper.MatchesTypeFilter(false, "", "", "Dry"));
        Assert.False(InventoryDwellSqlHelper.MatchesTypeFilter(false, "", "", "HC"));
        Assert.False(InventoryDwellSqlHelper.MatchesTypeFilter(false, "", "", "Reefer"));
        Assert.False(InventoryDwellSqlHelper.MatchesTypeFilter(false, "", "", "Tank"));

        Assert.Equal("", InventoryDwellSqlHelper.DeriveIsoCode(""));
        Assert.Equal("42G1", InventoryDwellSqlHelper.DeriveIsoCode("40' GP"));
        Assert.Equal("45G1", InventoryDwellSqlHelper.DeriveIsoCode("40' HC"));
    }

    [Fact]
    public void SqlCte_And_BlockFilter_KeepStoredMsc_LeaveMissingSizeEmpty_AndRouteBlockThroughYardOps()
    {
        var cteSql = InventoryDwellSqlHelper.BuildUnifiedContainerCteSql(false);
        Assert.DoesNotContain("NULLIF(NULLIF(BTRIM(inv.line), ''), 'MSC')", cteSql);
        Assert.DoesNotContain("'40'' HC' AS size_type", cteSql);

        // Block/YardBlock filter uses the fast SQL query backed by inventory_container_current
        Assert.True(InventoryDwellSqlHelper.CanUseFastSqlForContainers(new InventorySearchCriteria(Block: "A")));
        Assert.True(InventoryDwellSqlHelper.CanUseFastSqlForContainers(new InventorySearchCriteria(Block: "All")));

        using var cmd = new NpgsqlCommand();
        var sql = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(Type: "Dry", Size: "40", Dwell: "8-14"),
            cmd);
        Assert.Contains("days_in_yard BETWEEN 8 AND 14", sql);
        Assert.Contains("SUBSTRING(UPPER(COALESCE(iso_code, '')) FROM 3 FOR 1) = 'G'", sql);
        Assert.Contains("size_type ILIKE '%40%'", sql);
    }

    [Fact]
    public void SharedInYardRule_IncludesSlottedContainers_AndExcludesGateOut()
    {
        var now = DateTimeOffset.UtcNow;

        // Slotted container at A-01-02-1 (CurrentLocation != "In Yard") MUST be treated as in-yard
        var slotted = CreateDto("MSCU1111111", sizeType: "40' GP", isoCode: "42G1", currentLocation: "A-01-02-1", block: "A", gateInAt: now.AddDays(-10));
        var unslotted = CreateDto("MSCU2222222", sizeType: "20' RF", isoCode: "22R1", currentLocation: "In Yard", block: null, gateInAt: now.AddDays(-2));
        var gatedOut = CreateDto("MSCU3333333", sizeType: "20' GP", isoCode: "22G1", currentLocation: "Gate Out", block: null, gateInAt: now.AddDays(-5), gateOutAt: now.AddDays(-1));
        var locationGateOutNoTs = CreateDto("MSCU4444444", sizeType: "20' GP", isoCode: "22G1", currentLocation: "Gate Out", block: null, gateInAt: now.AddDays(-5), gateOutAt: null);

        Assert.True(InventoryDwellSqlHelper.IsInYard(slotted));
        Assert.True(InventoryDwellSqlHelper.IsInYard(unslotted));
        Assert.False(InventoryDwellSqlHelper.IsInYard(gatedOut));
        Assert.False(InventoryDwellSqlHelper.IsInYard(locationGateOutNoTs));

        // Historical point before gateOutAt should include gatedOut container
        Assert.True(InventoryDwellSqlHelper.IsInYard(gatedOut, asOf: now.AddDays(-2)));
    }

    [Fact]
    public async Task ApplyInMemorySearchFilters_PreservesStoredMsc_UsesCompletedTaskBlockFirst_AndAppliesUnifiedDwellTiers()
    {
        var opts = new DbContextOptionsBuilder<GateDbContext>().Options;
        await using var db = new GateDbContext(opts);
        var repo = new InventoryRepository(db, NullLogger<InventoryRepository>.Instance);

        var now = DateTimeOffset.UtcNow;
        var mscWithNonMscPrefix = CreateDto("TEMU1234567", line: "MSC", sizeType: "20' RF", isoCode: "22R1", currentLocation: "A-01-01-1", block: "A", daysInYard: 10, yardStatus: "Overstay", reefer: true, gateInAt: now.AddDays(-10));
        var missingSize = CreateDto("MSCU9999999", line: "MSC", sizeType: "", isoCode: "", currentLocation: "B-02-01-1", block: "B", daysInYard: 14, yardStatus: "Overstay", gateInAt: now.AddDays(-14));

        var all = new[] { mscWithNonMscPrefix, missingSize };

        var mscFiltered = repo.ApplyInMemorySearchFilters(all, new InventorySearchCriteria(Line: "MSC", Block: "A", Type: "Reefer", Status: "In Yard")).ToList();
        Assert.Single(mscFiltered);
        Assert.Equal("TEMU1234567", mscFiltered[0].ContainerNo);

        // Missing size excluded from size=40 & type=HC, included in 8-14 dwell tier
        Assert.Empty(repo.ApplyInMemorySearchFilters(all, new InventorySearchCriteria(Size: "40")));
        Assert.Empty(repo.ApplyInMemorySearchFilters(all, new InventorySearchCriteria(Type: "HC")));

        var tier8To14 = repo.ApplyInMemorySearchFilters(all, new InventorySearchCriteria(Dwell: "8-14")).ToList();
        Assert.Equal(2, tier8To14.Count);

        var tier15To30 = repo.ApplyInMemorySearchFilters(all, new InventorySearchCriteria(Dwell: "15-30")).ToList();
        Assert.Empty(tier15To30);
    }

    private static InventoryContainerDto CreateDto(
        string containerNo,
        string line = "MSC",
        string sizeType = "40' HC",
        string isoCode = "45G1",
        string status = "Import",
        string yardStatus = "In Yard",
        string currentLocation = "In Yard",
        string? block = null,
        int daysInYard = 1,
        int activeHolds = 0,
        bool reefer = false,
        DateTimeOffset? gateInAt = null,
        DateTimeOffset? gateOutAt = null) =>
        new(
            Id: Guid.NewGuid().ToString(),
            ContainerNo: containerNo,
            SizeType: sizeType,
            IsoCode: isoCode,
            Line: line,
            FullEmpty: "Full",
            CargoType: "Import",
            Status: status,
            CurrentLocation: currentLocation,
            YardSlot: block is null ? null : new YardSlotDto(block, "01", "01", "1"),
            YardStatus: yardStatus,
            LastAction: gateOutAt.HasValue ? "Gate Out" : "Gate In",
            GateInAt: gateInAt ?? DateTimeOffset.UtcNow.AddDays(-daysInYard),
            GateOutAt: gateOutAt,
            DaysInYard: daysInYard,
            ActiveHolds: activeHolds,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: null,
            TareWeightKg: null,
            GrossWeightKg: null,
            CustomerName: null,
            Cha: null,
            BookingNo: null,
            BoeNo: null,
            CargoDescription: null,
            Hazardous: false,
            Reefer: reefer,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: DateTimeOffset.UtcNow);
}
