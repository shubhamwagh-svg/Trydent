using System.Text.Json;
using CFS.YardOps.Api.ExceptionHandling;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Zones;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;
using Xunit;

namespace CFS.YardOps.Test;

[Collection("LiveDb")]
public sealed class ZonesAndCategoriesTests
{
    private const string ConnectionString = "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    private static YardOpsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;
        var db = new YardOpsDbContext(options);

        db.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS public.zone_categories (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000'::uuid,
                site_id UUID NOT NULL,
                category_code VARCHAR(20) NOT NULL,
                category_name VARCHAR(100) NOT NULL,
                description VARCHAR(500),
                color_hex VARCHAR(7),
                priority VARCHAR(20) NOT NULL DEFAULT 'Normal',
                status VARCHAR(20) NOT NULL DEFAULT 'Active',
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                created_by VARCHAR(150) NOT NULL DEFAULT '',
                updated_by VARCHAR(150) NOT NULL DEFAULT ''
            );

            CREATE INDEX IF NOT EXISTS ix_zone_categories_site ON public.zone_categories(site_id);
            CREATE UNIQUE INDEX IF NOT EXISTS uq_zone_categories_site_code
                ON public.zone_categories(site_id, UPPER(category_code));
            CREATE UNIQUE INDEX IF NOT EXISTS uq_zone_categories_site_name
                ON public.zone_categories(site_id, LOWER(category_name));

            CREATE TABLE IF NOT EXISTS public.zones (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000'::uuid,
                site_id UUID NOT NULL,
                zone_id VARCHAR(20) NOT NULL,
                zone_name VARCHAR(100) NOT NULL,
                category_id UUID NOT NULL REFERENCES public.zone_categories(id) ON DELETE RESTRICT,
                color_hex VARCHAR(7),
                blocks TEXT[] NOT NULL DEFAULT ARRAY[]::TEXT[],
                stacks INTEGER[] NOT NULL DEFAULT ARRAY[]::INTEGER[],
                status VARCHAR(20) NOT NULL DEFAULT 'Active',
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                created_by VARCHAR(150) NOT NULL DEFAULT '',
                updated_by VARCHAR(150) NOT NULL DEFAULT ''
            );

            CREATE INDEX IF NOT EXISTS ix_zones_site_category ON public.zones(site_id, category_id);
            CREATE UNIQUE INDEX IF NOT EXISTS uq_zones_site_zone_id
                ON public.zones(site_id, UPPER(zone_id));
            CREATE INDEX IF NOT EXISTS ix_zones_blocks_gin ON public.zones USING GIN (blocks);
        ");

        return db;
    }

    private static ParkingSpot CreateTestSpot(Guid clientId, Guid siteId, string bay, int rowNo)
    {
        var poly = new Polygon(new LinearRing(
        [
            new Coordinate(73.0468, 18.9037),
            new Coordinate(73.0469, 18.9037),
            new Coordinate(73.0469, 18.9038),
            new Coordinate(73.0468, 18.9038),
            new Coordinate(73.0468, 18.9037)
        ])) { SRID = 4326 };

        return new ParkingSpot
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            SourceRowNumber = rowNo,
            Name = $"{bay}-1-A",
            Bay = bay,
            StackNumber = 1,
            RowCode = "A",
            Boundary = poly,
            Center = poly.Centroid,
            MaxTier = 4,
            IsActive = true
        };
    }

    [Fact]
    public async Task CategoryCrud_EnforcesUniqueness_RenamesSafely_AndBlocksDeleteWhileUsed()
    {
        await using var db = CreateDbContext();
        var service = new ZoneManagementService(db);
        var clientId = Guid.NewGuid();
        var siteA = Guid.NewGuid();
        var siteB = Guid.NewGuid();
        var spotA = CreateTestSpot(clientId, siteA, "A", 1);
        await db.ParkingSpots.AddAsync(spotA);
        await db.SaveChangesAsync();

        try
        {
            var created = await service.CreateCategoryAsync(
                clientId,
                siteA,
                new SaveZoneCategoryRequest("imp", "Import", "Loaded import containers", "#1976d2", "High", "Active"),
                "tester@cfs");

            Assert.Equal("IMP", created.CategoryCode);
            Assert.Equal("Import", created.CategoryName);
            Assert.Equal("#1976D2", created.ColorHex);
            Assert.Equal("High", created.Priority);
            Assert.Equal("Active", created.Status);
            Assert.Equal(0, created.ZoneCount);

            // Duplicate code or name in same site -> 409
            var dupCodeEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.CreateCategoryAsync(clientId, siteA, new SaveZoneCategoryRequest("IMP", "Other Name"), "tester"));
            Assert.Equal(409, dupCodeEx.StatusCode);

            var dupNameEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.CreateCategoryAsync(clientId, siteA, new SaveZoneCategoryRequest("OTH", "import"), "tester"));
            Assert.Equal(409, dupNameEx.StatusCode);

            // Same code/name in different site -> allowed
            var siteBCat = await service.CreateCategoryAsync(
                clientId, siteB, new SaveZoneCategoryRequest("IMP", "Import"), "tester");
            Assert.Equal("IMP", siteBCat.CategoryCode);

            // Cross-site update/delete -> 404
            var crossUpdateEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.UpdateCategoryAsync(clientId, siteB, created.Id, new SaveZoneCategoryRequest("IMP", "X"), "tester"));
            Assert.Equal(404, crossUpdateEx.StatusCode);

            // Create a zone under this category
            var zone = await service.CreateZoneAsync(
                clientId,
                siteA,
                new SaveZoneRequest("A-01", "Import Stack A", created.Id, "#1976D2", ["a"], [1, 3], "Active"),
                "tester");

            // Rename category -> zone keeps link & gets new categoryName
            var renamed = await service.UpdateCategoryAsync(
                clientId,
                siteA,
                created.Id,
                new SaveZoneCategoryRequest("IMP", "Import Cargo", "Updated desc", "", "Low", "Inactive"),
                "updater@cfs");

            Assert.Equal("Import Cargo", renamed.CategoryName);
            Assert.Equal(1, renamed.ZoneCount);
            Assert.Equal("Low", renamed.Priority);
            Assert.Equal("Inactive", renamed.Status);

            var categoriesFiltered = await service.ListCategoriesAsync(clientId, siteA, "Inactive", "cargo");
            var listedCat = Assert.Single(categoriesFiltered);
            Assert.Equal(1, listedCat.ZoneCount);

            var listedZones = await service.ListZonesAsync(clientId, siteA, created.Id, "A", null, null);
            var listedZone = Assert.Single(listedZones);
            Assert.Equal("Import Cargo", listedZone.CategoryName);

            // Delete category while used by 1 zone -> 409 with zoneCount
            var deleteInUseEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.DeleteCategoryAsync(clientId, siteA, created.Id));
            Assert.Equal(409, deleteInUseEx.StatusCode);
            Assert.Equal(1, deleteInUseEx.ZoneCount);

            // Delete zone first, then delete category succeeds
            await service.DeleteZoneAsync(clientId, siteA, zone.Id);
            await service.DeleteCategoryAsync(clientId, siteA, created.Id);

            Assert.Empty(await service.ListCategoriesAsync(clientId, siteA, null, null));
        }
        finally
        {
            var leftoverZones = await db.Zones.Where(x => x.SiteId == siteA || x.SiteId == siteB).ToListAsync();
            if (leftoverZones.Count > 0) db.Zones.RemoveRange(leftoverZones);
            var leftoverCats = await db.ZoneCategories.Where(x => x.SiteId == siteA || x.SiteId == siteB).ToListAsync();
            if (leftoverCats.Count > 0) db.ZoneCategories.RemoveRange(leftoverCats);
            db.ParkingSpots.Remove(spotA);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task ZoneCrud_ValidatesFieldsBlocksStacks_AllowsOverlap_AndFiltersProperly()
    {
        await using var db = CreateDbContext();
        var service = new ZoneManagementService(db);
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var otherSiteId = Guid.NewGuid();

        var spotA = CreateTestSpot(clientId, siteId, "A", 1);
        var spotB = CreateTestSpot(clientId, siteId, "B", 2);
        var spotBx = CreateTestSpot(clientId, siteId, "BX", 3);
        await db.ParkingSpots.AddRangeAsync(spotA, spotB, spotBx);
        await db.SaveChangesAsync();

        try
        {
            var cat = await service.CreateCategoryAsync(
                clientId, siteId, new SaveZoneCategoryRequest("EMP", "Empty"), "tester");

            // Invalid zoneId regex -> 400
            var badZoneIdEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.CreateZoneAsync(clientId, siteId, new SaveZoneRequest("BADZONE", "Bad", cat.Id, null, ["A"], [], "Active"), "tester"));
            Assert.Equal(400, badZoneIdEx.StatusCode);
            Assert.True(badZoneIdEx.Errors!.ContainsKey("zoneId"));

            // Unknown block -> 400
            var badBlockEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.CreateZoneAsync(clientId, siteId, new SaveZoneRequest("Z-01", "Bad Block", cat.Id, null, ["ZZ"], [], "Active"), "tester"));
            Assert.Equal(400, badBlockEx.StatusCode);
            Assert.True(badBlockEx.Errors!.ContainsKey("blocks"));

            // Non-positive stack -> 400
            var badStackEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.CreateZoneAsync(clientId, siteId, new SaveZoneRequest("A-01", "Bad Stack", cat.Id, null, ["A"], [0, 1], "Active"), "tester"));
            Assert.Equal(400, badStackEx.StatusCode);
            Assert.True(badStackEx.Errors!.ContainsKey("stacks"));

            // Invalid colorHex -> 400
            var badColorEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.CreateZoneAsync(clientId, siteId, new SaveZoneRequest("A-01", "Bad Color", cat.Id, "red", ["A"], [], "Active"), "tester"));
            Assert.Equal(400, badColorEx.StatusCode);
            Assert.True(badColorEx.Errors!.ContainsKey("colorHex"));

            // Missing / other-site categoryId -> 400
            var otherCat = await service.CreateCategoryAsync(clientId, otherSiteId, new SaveZoneCategoryRequest("EMP", "Empty"), "tester");
            var badCatEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.CreateZoneAsync(clientId, siteId, new SaveZoneRequest("A-01", "Bad Cat", otherCat.Id, null, ["A"], [], "Active"), "tester"));
            Assert.Equal(400, badCatEx.StatusCode);
            Assert.True(badCatEx.Errors!.ContainsKey("categoryId"));

            // Create two overlapping zones -> both succeed, ordered first-created first
            var z1 = await service.CreateZoneAsync(
                clientId, siteId, new SaveZoneRequest("b-01", "Block B Stack 1", cat.Id, "", ["b", "bx"], [], "Active"), "tester");
            await Task.Delay(20);
            var z2 = await service.CreateZoneAsync(
                clientId, siteId, new SaveZoneRequest("B-02", "Block B Subset", cat.Id, "#2E7D32", ["B"], [1, 3, 5], "Inactive"), "tester");

            Assert.Equal("B-01", z1.ZoneId);
            Assert.Equal(["B", "BX"], z1.Blocks);
            Assert.Empty(z1.Stacks);

            // Duplicate zoneId in same site -> 409
            var dupZoneEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.CreateZoneAsync(clientId, siteId, new SaveZoneRequest("B-01", "Dup", cat.Id, null, ["A"], [], "Active"), "tester"));
            Assert.Equal(409, dupZoneEx.StatusCode);

            // List ordering & filtering
            var byBlockBx = await service.ListZonesAsync(clientId, siteId, null, "bx", null, null);
            Assert.Equal(z1.Id, Assert.Single(byBlockBx).Id);

            var byBlockB = await service.ListZonesAsync(clientId, siteId, null, "B", null, null);
            Assert.Equal(2, byBlockB.Count);
            Assert.Equal(z1.Id, byBlockB[0].Id);
            Assert.Equal(z2.Id, byBlockB[1].Id);

            var bySearch = await service.ListZonesAsync(clientId, siteId, null, null, "Inactive", "subset");
            Assert.Equal(z2.Id, Assert.Single(bySearch).Id);

            // Update zone
            var updated = await service.UpdateZoneAsync(
                clientId, siteId, z2.Id, new SaveZoneRequest("A-01", "Block A Whole", cat.Id, "#ABCDEF", ["a"], null, "Active"), "updater");
            Assert.Equal("A-01", updated.ZoneId);
            Assert.Equal(["A"], updated.Blocks);
            Assert.Empty(updated.Stacks);
            Assert.Equal("Active", updated.Status);

            // Cross-site delete -> 404
            var crossDelEx = await Assert.ThrowsAsync<ZoneApiException>(() =>
                service.DeleteZoneAsync(clientId, otherSiteId, z1.Id));
            Assert.Equal(404, crossDelEx.StatusCode);
        }
        finally
        {
            var leftoverZones = await db.Zones.Where(x => x.SiteId == siteId || x.SiteId == otherSiteId).ToListAsync();
            if (leftoverZones.Count > 0) db.Zones.RemoveRange(leftoverZones);
            var leftoverCats = await db.ZoneCategories.Where(x => x.SiteId == siteId || x.SiteId == otherSiteId).ToListAsync();
            if (leftoverCats.Count > 0) db.ZoneCategories.RemoveRange(leftoverCats);
            db.ParkingSpots.RemoveRange(spotA, spotB, spotBx);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task ApiExceptionMiddleware_SerializesZoneApiExceptionShapes_WithoutAffectingExistingExceptions()
    {
        // 1. Delete category in use -> { message, zoneCount }
        var ctxInUse = new DefaultHttpContext();
        ctxInUse.Response.Body = new MemoryStream();
        var mwInUse = new ApiExceptionMiddleware(
            _ => throw ZoneApiException.CategoryInUse("Import", 3),
            NullLogger<ApiExceptionMiddleware>.Instance);

        await mwInUse.Invoke(ctxInUse);
        ctxInUse.Response.Body.Position = 0;
        using var docInUse = await JsonDocument.ParseAsync(ctxInUse.Response.Body);
        Assert.Equal(409, ctxInUse.Response.StatusCode);
        Assert.Equal("Category Import is used by 3 zones", docInUse.RootElement.GetProperty("message").GetString());
        Assert.Equal(3, docInUse.RootElement.GetProperty("zoneCount").GetInt32());

        // 2. Validation error -> { message, errors }
        var ctxVal = new DefaultHttpContext();
        ctxVal.Response.Body = new MemoryStream();
        var mwVal = new ApiExceptionMiddleware(
            _ => throw ZoneApiException.Validation("Zone ID is invalid.", new Dictionary<string, string[]> { ["zoneId"] = ["Bad format."] }),
            NullLogger<ApiExceptionMiddleware>.Instance);

        await mwVal.Invoke(ctxVal);
        ctxVal.Response.Body.Position = 0;
        using var docVal = await JsonDocument.ParseAsync(ctxVal.Response.Body);
        Assert.Equal(400, ctxVal.Response.StatusCode);
        Assert.Equal("Zone ID is invalid.", docVal.RootElement.GetProperty("message").GetString());
        Assert.Equal("Bad format.", docVal.RootElement.GetProperty("errors").GetProperty("zoneId")[0].GetString());

        // 3. Existing NotFoundException remains RFC 7807 problem+json unchanged
        var ctxNotFound = new DefaultHttpContext();
        ctxNotFound.Response.Body = new MemoryStream();
        var mwNotFound = new ApiExceptionMiddleware(
            _ => throw new NotFoundException("Missing item"),
            NullLogger<ApiExceptionMiddleware>.Instance);

        await mwNotFound.Invoke(ctxNotFound);
        ctxNotFound.Response.Body.Position = 0;
        using var docNotFound = await JsonDocument.ParseAsync(ctxNotFound.Response.Body);
        Assert.Equal(404, ctxNotFound.Response.StatusCode);
        Assert.Equal("Not found", docNotFound.RootElement.GetProperty("title").GetString());
        Assert.Equal("Missing item", docNotFound.RootElement.GetProperty("detail").GetString());
    }
}
