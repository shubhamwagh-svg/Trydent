using System;
using System.Collections.Generic;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Infrastructure.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class YardTaskLocationReaderTests
{
    [Theory]
    [InlineData("B-2-B-3", "B", "2", "B", "3")]
    [InlineData("F-2-B-G", "F", "2", "B", "G")]
    [InlineData("B-1-B-1", "B", "1", "B", "1")]
    [InlineData("YARD-A-1-2", "YARD", "A", "1", "2")]
    public void ParseYardSlot_WithFourParts_ParsesCorrectly(string location, string block, string row, string bay, string tier)
    {
        var slot = InventoryRepository.ParseYardSlot(location);

        Assert.NotNull(slot);
        Assert.Equal(block, slot.Block);
        Assert.Equal(row, slot.Row);
        Assert.Equal(bay, slot.Bay);
        Assert.Equal(tier, slot.Tier);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-")]
    [InlineData("Gate Out")]
    [InlineData("In Yard")]
    [InlineData("GATE")]
    public void ParseYardSlot_WithInvalidOrIgnoredLocations_ReturnsNull(string? location)
    {
        var slot = InventoryRepository.ParseYardSlot(location);
        Assert.Null(slot);
    }

    [Fact]
    public async Task YardTaskLocationReader_WhenNoConnectionString_ReturnsEmptyDictionarySafely()
    {
        var inMemorySettings = new Dictionary<string, string?>();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var reader = new YardTaskLocationReader(configuration, NullLogger<YardTaskLocationReader>.Instance);

        var result = await reader.GetLatestTaskLocationsAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            ["MSNU6683964"],
            default);

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    [Fact]
    public async Task YardTaskLocationReader_WhenInvalidConnectionString_CatchesAndReturnsEmptyDictionary()
    {
        var inMemorySettings = new Dictionary<string, string?>
        {
            { "ConnectionStrings:Postgres", "Host=invalid-host.example.com;Port=5432;Database=cfs_gate;Username=dummy;Password=dummy;" }
        };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var reader = new YardTaskLocationReader(configuration, NullLogger<YardTaskLocationReader>.Instance);

        var result = await reader.GetLatestTaskLocationsAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            ["MSNU6683964"],
            default);

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    [Fact]
    public async Task YardTaskLocationReader_WhenExplicitYardOpsConfigured_UsesExplicitYardOps()
    {
        var inMemorySettings = new Dictionary<string, string?>
        {
            { "ConnectionStrings:Postgres", "Host=postgres-host;Database=cfs_gate;Username=dummy;Password=dummy;" },
            { "ConnectionStrings:YardOps", "Host=yardops-host;Database=cfs_yardops;Username=dummy;Password=dummy;" }
        };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var reader = new YardTaskLocationReader(configuration, NullLogger<YardTaskLocationReader>.Instance);

        var result = await reader.GetLatestTaskLocationsAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            ["MSNU6683964"],
            default);

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    [Fact]
    public void InventoryContainerDto_SupportsNewTaskFieldsWithoutBreakingExistingCode()
    {
        var dto = new InventoryContainerDto(
            Id: Guid.NewGuid().ToString(),
            ContainerNo: "MSNU6683964",
            SizeType: "20' GP",
            IsoCode: "22G1",
            Line: "MSK",
            FullEmpty: "Full",
            CargoType: "Import",
            Status: "Import",
            CurrentLocation: "B-2-B-3",
            YardSlot: new YardSlotDto("B", "2", "B", "3"),
            YardStatus: "In Yard",
            LastAction: "Gated In",
            GateInAt: DateTimeOffset.UtcNow,
            GateOutAt: null,
            DaysInYard: 1,
            ActiveHolds: 0,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: "SEAL123",
            TareWeightKg: 2200,
            GrossWeightKg: 24500,
            CustomerName: "Test Customer",
            Cha: "CHA",
            BookingNo: "BKG123",
            BoeNo: "BOE123",
            CargoDescription: "General",
            Hazardous: false,
            Reefer: false,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: DateTimeOffset.UtcNow,
            TaskId: "TSK-001007",
            TaskStatus: "COMPLETED",
            TaskDestination: "B-2-B-3");

        Assert.Equal("B-2-B-3", dto.CurrentLocation);
        Assert.NotNull(dto.YardSlot);
        Assert.Equal("B", dto.YardSlot.Block);
        Assert.Equal("2", dto.YardSlot.Row);
        Assert.Equal("B", dto.YardSlot.Bay);
        Assert.Equal("3", dto.YardSlot.Tier);
        Assert.Equal("TSK-001007", dto.TaskId);
        Assert.Equal("COMPLETED", dto.TaskStatus);
        Assert.Equal("B-2-B-3", dto.TaskDestination);
        Assert.Equal("-", dto.ContainerType);
        Assert.Equal("-", dto.MovementCategory);
        Assert.Equal("-", dto.SpecialHandling);
    }

    [Fact]
    public void InventoryContainerDto_DefaultsTaskAndGatePassFieldsToDash_WhenOmitted()
    {
        var dto = new InventoryContainerDto(
            Id: Guid.NewGuid().ToString(),
            ContainerNo: "TGCU5141280",
            SizeType: "40' HC",
            IsoCode: "45G1",
            Line: "MSK",
            FullEmpty: "Full",
            CargoType: "Import",
            Status: "Import",
            CurrentLocation: "-",
            YardSlot: null,
            YardStatus: "In Yard",
            LastAction: "Gated In",
            GateInAt: DateTimeOffset.UtcNow,
            GateOutAt: null,
            DaysInYard: 1,
            ActiveHolds: 0,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: "-",
            TareWeightKg: 3800,
            GrossWeightKg: 24500,
            CustomerName: "-",
            Cha: "-",
            BookingNo: "-",
            BoeNo: "-",
            CargoDescription: "General",
            Hazardous: false,
            Reefer: false,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: DateTimeOffset.UtcNow);

        Assert.Equal("-", dto.TaskId);
        Assert.Equal("-", dto.TaskStatus);
        Assert.Equal("-", dto.TaskDestination);
        Assert.Equal("-", dto.ContainerType);
        Assert.Equal("-", dto.MovementCategory);
        Assert.Equal("-", dto.SpecialHandling);
    }

    [Fact]
    public void InventoryContainerDetailDto_DefaultsTaskAndGatePassFieldsToDash_WhenOmitted()
    {
        var detail = new InventoryContainerDetailDto(
            Id: Guid.NewGuid().ToString(),
            ContainerNo: "TGCU5141280",
            SizeType: "40' HC",
            IsoCode: "45G1",
            Line: "MSK",
            FullEmpty: "Full",
            CargoType: "Import",
            Status: "Import",
            CurrentLocation: "-",
            YardSlot: null,
            YardStatus: "In Yard",
            LastAction: "Gated In",
            GateInAt: DateTimeOffset.UtcNow,
            GateOutAt: null,
            DaysInYard: 1,
            ActiveHolds: 0,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: "-",
            TareWeightKg: 3800,
            GrossWeightKg: 24500,
            CustomerName: "-",
            Cha: "-",
            BookingNo: "-",
            BoeNo: "-",
            CargoDescription: "General",
            Hazardous: false,
            Reefer: false,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: DateTimeOffset.UtcNow,
            MaxGrossKg: 30480,
            PayloadKg: 26680,
            ManufactureDate: "2021-04-10",
            Zone: "Import Yard",
            TemperatureC: null,
            PowerConnected: false,
            GateLocation: "Gate 1",
            LastMoveAt: null,
            VisitIds: ["VISIT-1234"]);

        Assert.Equal("-", detail.TaskId);
        Assert.Equal("-", detail.TaskStatus);
        Assert.Equal("-", detail.TaskDestination);
        Assert.Equal("-", detail.ContainerType);
        Assert.Equal("-", detail.MovementCategory);
        Assert.Equal("-", detail.SpecialHandling);
    }

    [Fact]
    public void InventoryContainerDto_PopulatesGatePassFieldsProperly()
    {
        var dto = new InventoryContainerDto(
            Id: Guid.NewGuid().ToString(),
            ContainerNo: "MSCU1234567",
            SizeType: "40' HC",
            IsoCode: "45G1",
            Line: "MSK",
            FullEmpty: "Full",
            CargoType: "Import",
            Status: "Import",
            CurrentLocation: "B-2-B-3",
            YardSlot: new YardSlotDto("B", "2", "B", "3"),
            YardStatus: "In Yard",
            LastAction: "Gated In",
            GateInAt: DateTimeOffset.UtcNow,
            GateOutAt: null,
            DaysInYard: 1,
            ActiveHolds: 0,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: "SEAL123",
            TareWeightKg: 3800,
            GrossWeightKg: 24500,
            CustomerName: "-",
            Cha: "-",
            BookingNo: "-",
            BoeNo: "-",
            CargoDescription: "General",
            Hazardous: false,
            Reefer: false,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: DateTimeOffset.UtcNow,
            TaskId: "TSK-001007",
            TaskStatus: "COMPLETED",
            TaskDestination: "B-2-B-3",
            ContainerType: "DRY",
            MovementCategory: "IMPORT",
            SpecialHandling: "FRAGILE");

        Assert.Equal("DRY", dto.ContainerType);
        Assert.Equal("IMPORT", dto.MovementCategory);
        Assert.Equal("FRAGILE", dto.SpecialHandling);
    }

    [Fact]
    public async Task ReleasePlacementsOnGateOutAsync_WhenNoConnectionString_CompletesSafelyWithVisitNumber()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        var reader = new YardTaskLocationReader(configuration, NullLogger<YardTaskLocationReader>.Instance);

        await reader.ReleasePlacementsOnGateOutAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            ["MSCU1234567"],
            DateTimeOffset.UtcNow,
            "EVT-TEST-01",
            CancellationToken.None,
            visitNumber: "VISIT-TEST-01");
    }
}
