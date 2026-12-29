using System.Text.Json;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class RuleServiceTests
{
    private const string ConnectionString =
        "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require;Trust Server Certificate=true";

    [Fact]
    public void GetRuleOptions_ReturnsAllFiveMasterLists()
    {
        var service = new RuleService(null!);
        var options = service.GetRuleOptions();

        Assert.NotEmpty(options.ContainerTypes);
        Assert.NotEmpty(options.ContainerSizes);
        Assert.NotEmpty(options.MovementCategories);
        Assert.NotEmpty(options.SpecialHandling);
        Assert.NotEmpty(options.Priorities);

        Assert.Contains("Standard Dry", options.ContainerTypes);
        Assert.Contains("Reefer", options.ContainerTypes);
        Assert.Contains("20 FT", options.ContainerSizes);
        Assert.Contains("40 FT", options.ContainerSizes);
        Assert.Contains("Import Loaded", options.MovementCategories);
        Assert.Contains("Hazardous / DG", options.SpecialHandling);
        Assert.Contains("Critical", options.Priorities);
    }

    [Fact]
    public void YardSlotDto_DefaultValues_ConstructsProperly()
    {
        var polygon = new List<PolygonPointDto>
        {
            new(18.9501, 72.9501),
            new(18.9501, 72.9505),
            new(18.9505, 72.9505),
            new(18.9505, 72.9501)
        };

        var dto = new YardSlotDto(
            Slot: "A-12-C-1",
            Block: "A",
            Row: "C",
            Tier: 1,
            IsAvailable: true,
            Name: "A-12-C-1",
            Bay: "12",
            Polygon: polygon,
            Occupied: false,
            ContainerNo: null,
            AllottedRuleId: "RL-101");

        Assert.Equal("A-12-C-1", dto.Slot);
        Assert.Equal("A-12-C-1", dto.Name);
        Assert.Equal("A", dto.Block);
        Assert.Equal("12", dto.Bay);
        Assert.Equal("C", dto.Row);
        Assert.Equal("G", dto.Tier);
        Assert.Equal("G", dto.TierCode);
        Assert.Equal(1, dto.TierNo);
        Assert.True(dto.IsAvailable);
        Assert.False(dto.Occupied);
        Assert.Equal("RL-101", dto.AllottedRuleId);
        Assert.NotNull(dto.Polygon);
        Assert.Equal(4, dto.Polygon.Count);
    }

    [Fact]
    public void YardSlotDto_FourTiers_MapsTierCodesG123Accurately()
    {
        var slotG = new YardSlotDto("A-1-A-G", "A", "A", 1, true);
        Assert.Equal("G", slotG.Tier);
        Assert.Equal("G", slotG.TierCode);
        Assert.Equal(1, slotG.TierNo);

        var slot1 = new YardSlotDto("A-1-A-1", "A", "A", 2, true);
        Assert.Equal("1", slot1.Tier);
        Assert.Equal("1", slot1.TierCode);
        Assert.Equal(2, slot1.TierNo);

        var slot2 = new YardSlotDto("A-1-A-2", "A", "A", 3, true);
        Assert.Equal("2", slot2.Tier);
        Assert.Equal("2", slot2.TierCode);
        Assert.Equal(3, slot2.TierNo);

        var slot3 = new YardSlotDto("A-1-A-3", "A", "A", 4, true);
        Assert.Equal("3", slot3.Tier);
        Assert.Equal("3", slot3.TierCode);
        Assert.Equal(4, slot3.TierNo);
    }

    [Fact]
    public void RuleTabCountsDto_CalculatesCorrectly()
    {
        var counts = new RuleTabCountsDto(
            All: 15,
            ContainerTypes: 8,
            MovementCategories: 4,
            SpecialHandling: 3,
            Active: 12,
            Inactive: 3);

        Assert.Equal(15, counts.All);
        Assert.Equal(8, counts.ContainerTypes);
        Assert.Equal(4, counts.MovementCategories);
        Assert.Equal(3, counts.SpecialHandling);
        Assert.Equal(12, counts.Active);
        Assert.Equal(3, counts.Inactive);
    }

    [Fact]
    public async Task VerifyRuleOperations_WhenDbAvailable()
    {
        YardOpsDbContext db;
        try
        {
            var options = new DbContextOptionsBuilder<YardOpsDbContext>()
                .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
                .Options;
            db = new YardOpsDbContext(options);
            if (!await db.Database.CanConnectAsync())
            {
                return; // Gracefully skip in environments without outbound DB access
            }

            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE IF NOT EXISTS public.task_rules (
                    id VARCHAR(50) PRIMARY KEY,
                    client_id UUID NOT NULL,
                    site_id UUID NOT NULL,
                    name VARCHAR(200) NOT NULL,
                    category VARCHAR(100) NOT NULL,
                    description TEXT,
                    container_types_json TEXT NOT NULL DEFAULT '[]',
                    container_sizes_json TEXT NOT NULL DEFAULT '[]',
                    movement_categories_json TEXT NOT NULL DEFAULT '[]',
                    special_handling_json TEXT NOT NULL DEFAULT '[]',
                    blocks_json TEXT NOT NULL DEFAULT '[]',
                    slots_json TEXT NOT NULL DEFAULT '{}',
                    ground_slots INT NOT NULL DEFAULT 0,
                    priority VARCHAR(50) NOT NULL DEFAULT 'Medium',
                    active BOOLEAN NOT NULL DEFAULT TRUE,
                    icon VARCHAR(50),
                    tone VARCHAR(50),
                    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                    is_deleted BOOLEAN NOT NULL DEFAULT FALSE
                );

                CREATE TABLE IF NOT EXISTS public.user_task_display_settings (
                    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                    client_id UUID NOT NULL,
                    site_id UUID NOT NULL,
                    user_id UUID NOT NULL,
                    settings_json TEXT NOT NULL DEFAULT '{}',
                    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
                );

                ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS parking_locations_json text NOT NULL DEFAULT '[]';
                ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS parking_locations_by_block_json text NOT NULL DEFAULT '{}';
                ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS bay_name varchar(100);
                ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS parking_location_name varchar(100);

                ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS cycle varchar(50) NOT NULL DEFAULT 'IMPORT';
                ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS container_type varchar(50);
                ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS iso_code varchar(20);
            ");
        }
        catch
        {
            return;
        }

        await using (db)
        {
            var ct = CancellationToken.None;
            var spot = await db.ParkingSpots.AsNoTracking().FirstOrDefaultAsync(ct);
            var clientId = spot?.ClientId ?? Guid.Parse("11111111-1111-1111-1111-111111111111");
            var siteId = spot?.SiteId ?? Guid.Parse("22222222-2222-2222-2222-222222222222");
            var service = new RuleService(db);

            // 1. Create Rule
            var ruleName = "AutoTest Rule " + Random.Shared.Next(10000, 99999);
            var created = await service.CreateRuleAsync(clientId, siteId, new SaveRuleRequest
            {
                Name = ruleName,
                Category = "Container Types",
                Description = "Created by automated test",
                Blocks = ["A"],
                Slots = new Dictionary<string, List<string>> { ["A"] = ["A-99-Z-1"] },
                GroundSlots = 1,
                Priority = "High",
                Active = true
            }, "tester@cfs.local", ct);

            Assert.NotNull(created);
            Assert.StartsWith("RL-", created.Id);
            Assert.Equal(ruleName, created.Name);

            // 2. Duplicate Rule (should create inactive copy)
            var copy = await service.DuplicateRuleAsync(clientId, siteId, created.Id, "tester@cfs.local", ct);
            Assert.NotNull(copy);
            Assert.False(copy.Active);
            Assert.Contains("(Copy)", copy.Name);

            // 3. Yard Blocks
            var blocks = await service.GetYardBlocksAsync(clientId, siteId, ct);
            Assert.Equal(9, blocks.Count);

            // 4. Clean up
            var toClean = await db.TaskRules.Where(x => x.Id == created.Id || x.Id == copy.Id).ToListAsync(ct);
            db.TaskRules.RemoveRange(toClean);
            await db.SaveChangesAsync(ct);
        }
    }

    [Fact]
    public async Task HarmonizeLocations_And_ConflictValidation_WorkAsExpected()
    {
        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var db = new YardOpsDbContext(options);
        try
        {
            if (!await db.Database.CanConnectAsync()) return;

            await db.Database.ExecuteSqlRawAsync(@"
                ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS parking_locations_json text NOT NULL DEFAULT '[]';
                ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS parking_locations_by_block_json text NOT NULL DEFAULT '{}';
                ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS bay_name varchar(100);
                ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS parking_location_name varchar(100);

                ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS cycle varchar(50) NOT NULL DEFAULT 'IMPORT';
                ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS container_type varchar(50);
                ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS iso_code varchar(20);
            ");
        }
        catch
        {
            return;
        }

        var ct = CancellationToken.None;
        var spot = await db.ParkingSpots.AsNoTracking().FirstOrDefaultAsync(ct);
        var clientId = spot?.ClientId ?? Guid.Parse("11111111-1111-1111-1111-111111111111");
        var siteId = spot?.SiteId ?? Guid.Parse("22222222-2222-2222-2222-222222222222");
        var service = new RuleService(db);

        var sharedSpot = "Z-" + Random.Shared.Next(100, 999) + "-A";
        var ruleName1 = "ConflictRule1_" + Guid.NewGuid().ToString("N")[..6];
        var ruleName2 = "ConflictRule2_" + Guid.NewGuid().ToString("N")[..6];

        // 1. Create rule with parkingLocations
        var rule1 = await service.CreateRuleAsync(clientId, siteId, new SaveRuleRequest
        {
            Name = ruleName1,
            Category = "Import",
            ParkingLocations = [sharedSpot],
            Active = true,
            Priority = "High"
        }, "test-user", ct);

        try
        {
            Assert.NotNull(rule1);
            Assert.NotNull(rule1.ParkingLocations);
            Assert.Contains(sharedSpot, rule1.ParkingLocations);

            // 2. Query by parking location
            var rulesForLoc = await service.GetRulesByParkingLocationAsync(clientId, siteId, sharedSpot, ct);
            Assert.Contains(rulesForLoc, r => r.Id == rule1.Id);

            // 3. Attempting to create an active rule overlapping with rule1 should throw ConflictException (HTTP 409)
            await Assert.ThrowsAsync<ConflictException>(() => service.CreateRuleAsync(clientId, siteId, new SaveRuleRequest
            {
                Name = ruleName2,
                Category = "Export",
                ParkingLocations = [sharedSpot],
                Active = true,
                Priority = "Medium"
            }, "test-user", ct));
        }
        finally
        {
            var cleanup = await db.TaskRules.Where(r => r.Id == rule1.Id).ToListAsync(ct);
            db.TaskRules.RemoveRange(cleanup);
            await db.SaveChangesAsync(ct);
        }
    }
}
