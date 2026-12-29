using System.Text.RegularExpressions;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Zones;

public sealed partial class ZoneManagementService(IYardOpsDbContext db) : IZoneManagementService
{
    private const int CategoryCodeMaxLength = 20;
    private const int CategoryNameMaxLength = 100;
    private const int DescriptionMaxLength = 500;
    private const int ZoneIdMaxLength = 20;
    private const int ZoneNameMaxLength = 100;

    [GeneratedRegex("^[A-Z0-9]+-\\d{2,}$", RegexOptions.CultureInvariant)]
    private static partial Regex ZoneIdRegex();

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorHexRegex();

    public async Task<IReadOnlyList<ZoneCategoryDto>> ListCategoriesAsync(
        Guid clientId,
        Guid siteId,
        string? status,
        string? search,
        CancellationToken ct = default)
    {
        EnsureValidSite(siteId);

        var query = db.ZoneCategories
            .AsNoTracking()
            .Where(x => x.SiteId == siteId && (clientId == Guid.Empty || x.ClientId == clientId));

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = NormalizeStatusFilter(status);
            query = query.Where(x => x.Status == normalizedStatus);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var termUpper = search.Trim().ToUpperInvariant();
            query = query.Where(x =>
                x.CategoryCode.ToUpper().Contains(termUpper) ||
                x.CategoryName.ToUpper().Contains(termUpper));
        }

        return await query
            .OrderBy(x => x.CategoryName)
            .ThenBy(x => x.CategoryCode)
            .Select(x => new ZoneCategoryDto(
                x.Id,
                x.CategoryCode,
                x.CategoryName,
                x.Description,
                x.ColorHex,
                x.Priority,
                x.Status,
                x.Zones.Count(z => z.SiteId == siteId && (clientId == Guid.Empty || z.ClientId == clientId)),
                x.CreatedAt,
                x.UpdatedAt,
                x.CreatedBy,
                x.UpdatedBy))
            .ToListAsync(ct);
    }

    public async Task<ZoneCategoryDto> CreateCategoryAsync(
        Guid clientId,
        Guid siteId,
        SaveZoneCategoryRequest request,
        string performedBy,
        CancellationToken ct = default)
    {
        EnsureValidSite(siteId);

        var validated = ValidateAndNormalizeCategory(request);
        await EnsureCategoryUniqueAsync(siteId, validated.CategoryCode, validated.CategoryName, excludeId: null, ct);

        var now = DateTimeOffset.UtcNow;
        var actor = string.IsNullOrWhiteSpace(performedBy) ? "system" : performedBy.Trim();

        var entity = new ZoneCategory
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            CategoryCode = validated.CategoryCode,
            CategoryName = validated.CategoryName,
            Description = validated.Description,
            ColorHex = validated.ColorHex,
            Priority = validated.Priority,
            Status = validated.Status,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor,
            UpdatedBy = actor
        };

        db.ZoneCategories.Add(entity);
        await SaveChangesWithConflictMappingAsync(validated.CategoryCode, validated.CategoryName, zoneId: null, ct);

        return ToCategoryDto(entity, zoneCount: 0);
    }

    public async Task<ZoneCategoryDto> UpdateCategoryAsync(
        Guid clientId,
        Guid siteId,
        Guid id,
        SaveZoneCategoryRequest request,
        string performedBy,
        CancellationToken ct = default)
    {
        EnsureValidSite(siteId);

        var entity = await db.ZoneCategories
            .FirstOrDefaultAsync(x => x.Id == id && x.SiteId == siteId && (clientId == Guid.Empty || x.ClientId == clientId), ct)
            ?? throw ZoneApiException.NotFound($"Zone category '{id}' was not found in this site.");

        var validated = ValidateAndNormalizeCategory(request);
        await EnsureCategoryUniqueAsync(siteId, validated.CategoryCode, validated.CategoryName, excludeId: entity.Id, ct);

        entity.CategoryCode = validated.CategoryCode;
        entity.CategoryName = validated.CategoryName;
        entity.Description = validated.Description;
        entity.ColorHex = validated.ColorHex;
        entity.Priority = validated.Priority;
        entity.Status = validated.Status;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        entity.UpdatedBy = string.IsNullOrWhiteSpace(performedBy) ? "system" : performedBy.Trim();

        await SaveChangesWithConflictMappingAsync(validated.CategoryCode, validated.CategoryName, zoneId: null, ct);

        var zoneCount = await db.Zones
            .AsNoTracking()
            .CountAsync(z => z.CategoryId == entity.Id && z.SiteId == siteId && (clientId == Guid.Empty || z.ClientId == clientId), ct);

        return ToCategoryDto(entity, zoneCount);
    }

    public async Task DeleteCategoryAsync(
        Guid clientId,
        Guid siteId,
        Guid id,
        CancellationToken ct = default)
    {
        EnsureValidSite(siteId);

        var entity = await db.ZoneCategories
            .FirstOrDefaultAsync(x => x.Id == id && x.SiteId == siteId && (clientId == Guid.Empty || x.ClientId == clientId), ct)
            ?? throw ZoneApiException.NotFound($"Zone category '{id}' was not found in this site.");

        var zoneCount = await db.Zones
            .AsNoTracking()
            .CountAsync(z => z.CategoryId == entity.Id && z.SiteId == siteId && (clientId == Guid.Empty || z.ClientId == clientId), ct);

        if (zoneCount > 0)
        {
            throw ZoneApiException.CategoryInUse(entity.CategoryName, zoneCount);
        }

        db.ZoneCategories.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ZoneDto>> ListZonesAsync(
        Guid clientId,
        Guid siteId,
        Guid? categoryId,
        string? block,
        string? status,
        string? search,
        CancellationToken ct = default)
    {
        EnsureValidSite(siteId);

        var query = db.Zones
            .AsNoTracking()
            .Where(x => x.SiteId == siteId && (clientId == Guid.Empty || x.ClientId == clientId));

        if (categoryId.HasValue && categoryId.Value != Guid.Empty)
        {
            query = query.Where(x => x.CategoryId == categoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(block))
        {
            var normBlock = block.Trim().ToUpperInvariant();
            query = query.Where(x => Enumerable.Contains(x.Blocks, normBlock));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = NormalizeStatusFilter(status);
            query = query.Where(x => x.Status == normalizedStatus);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var termUpper = search.Trim().ToUpperInvariant();
            query = query.Where(x =>
                x.ZoneId.ToUpper().Contains(termUpper) ||
                x.ZoneName.ToUpper().Contains(termUpper));
        }

        return await query
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.ZoneId)
            .Select(x => new ZoneDto(
                x.Id,
                x.ZoneId,
                x.ZoneName,
                x.CategoryId,
                x.Category != null ? x.Category.CategoryName : string.Empty,
                x.ColorHex,
                x.Blocks,
                x.Stacks,
                x.Status,
                x.CreatedAt,
                x.UpdatedAt,
                x.CreatedBy,
                x.UpdatedBy))
            .ToListAsync(ct);
    }

    public async Task<ZoneDto> CreateZoneAsync(
        Guid clientId,
        Guid siteId,
        SaveZoneRequest request,
        string performedBy,
        CancellationToken ct = default)
    {
        EnsureValidSite(siteId);

        var validated = await ValidateAndNormalizeZoneAsync(clientId, siteId, request, ct);
        await EnsureZoneIdUniqueAsync(siteId, validated.ZoneId, excludeId: null, ct);

        var now = DateTimeOffset.UtcNow;
        var actor = string.IsNullOrWhiteSpace(performedBy) ? "system" : performedBy.Trim();

        var entity = new Zone
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            ZoneId = validated.ZoneId,
            ZoneName = validated.ZoneName,
            CategoryId = validated.CategoryId,
            ColorHex = validated.ColorHex,
            Blocks = validated.Blocks,
            Stacks = validated.Stacks,
            Status = validated.Status,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor,
            UpdatedBy = actor
        };

        db.Zones.Add(entity);
        await SaveChangesWithConflictMappingAsync(categoryCode: null, categoryName: null, validated.ZoneId, ct);

        return ToZoneDto(entity, validated.CategoryName);
    }

    public async Task<ZoneDto> UpdateZoneAsync(
        Guid clientId,
        Guid siteId,
        Guid id,
        SaveZoneRequest request,
        string performedBy,
        CancellationToken ct = default)
    {
        EnsureValidSite(siteId);

        var entity = await db.Zones
            .FirstOrDefaultAsync(x => x.Id == id && x.SiteId == siteId && (clientId == Guid.Empty || x.ClientId == clientId), ct)
            ?? throw ZoneApiException.NotFound($"Zone '{id}' was not found in this site.");

        var validated = await ValidateAndNormalizeZoneAsync(clientId, siteId, request, ct);
        await EnsureZoneIdUniqueAsync(siteId, validated.ZoneId, excludeId: entity.Id, ct);

        entity.ZoneId = validated.ZoneId;
        entity.ZoneName = validated.ZoneName;
        entity.CategoryId = validated.CategoryId;
        entity.ColorHex = validated.ColorHex;
        entity.Blocks = validated.Blocks;
        entity.Stacks = validated.Stacks;
        entity.Status = validated.Status;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        entity.UpdatedBy = string.IsNullOrWhiteSpace(performedBy) ? "system" : performedBy.Trim();

        await SaveChangesWithConflictMappingAsync(categoryCode: null, categoryName: null, validated.ZoneId, ct);

        return ToZoneDto(entity, validated.CategoryName);
    }

    public async Task DeleteZoneAsync(
        Guid clientId,
        Guid siteId,
        Guid id,
        CancellationToken ct = default)
    {
        EnsureValidSite(siteId);

        var entity = await db.Zones
            .FirstOrDefaultAsync(x => x.Id == id && x.SiteId == siteId && (clientId == Guid.Empty || x.ClientId == clientId), ct)
            ?? throw ZoneApiException.NotFound($"Zone '{id}' was not found in this site.");

        db.Zones.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureCategoryUniqueAsync(
        Guid siteId,
        string categoryCode,
        string categoryName,
        Guid? excludeId,
        CancellationToken ct)
    {
        var lowerName = categoryName.ToLowerInvariant();
        var duplicate = await db.ZoneCategories
            .AsNoTracking()
            .Where(x => x.SiteId == siteId && (!excludeId.HasValue || x.Id != excludeId.Value))
            .Where(x => x.CategoryCode.ToUpper() == categoryCode || x.CategoryName.ToLower() == lowerName)
            .Select(x => new { x.CategoryCode, x.CategoryName })
            .FirstOrDefaultAsync(ct);

        if (duplicate is null)
        {
            return;
        }

        if (string.Equals(duplicate.CategoryCode, categoryCode, StringComparison.OrdinalIgnoreCase))
        {
            throw ZoneApiException.Conflict(
                $"Category code '{categoryCode}' already exists in this site.",
                "categoryCode",
                $"Category code '{categoryCode}' is already in use.");
        }

        throw ZoneApiException.Conflict(
            $"Category name '{categoryName}' already exists in this site.",
            "categoryName",
            $"Category name '{categoryName}' is already in use.");
    }

    private async Task EnsureZoneIdUniqueAsync(
        Guid siteId,
        string zoneId,
        Guid? excludeId,
        CancellationToken ct)
    {
        var exists = await db.Zones
            .AsNoTracking()
            .AnyAsync(x => x.SiteId == siteId
                        && (!excludeId.HasValue || x.Id != excludeId.Value)
                        && x.ZoneId.ToUpper() == zoneId, ct);

        if (exists)
        {
            throw ZoneApiException.Conflict(
                $"Zone ID '{zoneId}' already exists in this site.",
                "zoneId",
                $"Zone ID '{zoneId}' is already in use.");
        }
    }

    private async Task SaveChangesWithConflictMappingAsync(
        string? categoryCode,
        string? categoryName,
        string? zoneId,
        CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            var msg = ex.GetBaseException().Message;
            if (!msg.Contains("23505", StringComparison.OrdinalIgnoreCase) &&
                !msg.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
            {
                throw;
            }

            if (msg.Contains("uq_zone_categories_site_code", StringComparison.OrdinalIgnoreCase) && categoryCode is not null)
            {
                throw ZoneApiException.Conflict(
                    $"Category code '{categoryCode}' already exists in this site.",
                    "categoryCode",
                    $"Category code '{categoryCode}' is already in use.");
            }

            if (msg.Contains("uq_zone_categories_site_name", StringComparison.OrdinalIgnoreCase) && categoryName is not null)
            {
                throw ZoneApiException.Conflict(
                    $"Category name '{categoryName}' already exists in this site.",
                    "categoryName",
                    $"Category name '{categoryName}' is already in use.");
            }

            if (msg.Contains("uq_zones_site_zone_id", StringComparison.OrdinalIgnoreCase) && zoneId is not null)
            {
                throw ZoneApiException.Conflict(
                    $"Zone ID '{zoneId}' already exists in this site.",
                    "zoneId",
                    $"Zone ID '{zoneId}' is already in use.");
            }

            throw new ConflictException("A duplicate record already exists in this site.");
        }
    }

    private static (string CategoryCode, string CategoryName, string? Description, string ColorHex, string Priority, string Status)
        ValidateAndNormalizeCategory(SaveZoneCategoryRequest request)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        var code = (request.CategoryCode ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code))
        {
            AddError(errors, "categoryCode", "Category code is required.");
        }
        else if (code.Length > CategoryCodeMaxLength)
        {
            AddError(errors, "categoryCode", $"Category code must be {CategoryCodeMaxLength} characters or fewer.");
        }

        var name = (request.CategoryName ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(name))
        {
            AddError(errors, "categoryName", "Category name is required.");
        }
        else if (name.Length > CategoryNameMaxLength)
        {
            AddError(errors, "categoryName", $"Category name must be {CategoryNameMaxLength} characters or fewer.");
        }

        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        if (description is not null && description.Length > DescriptionMaxLength)
        {
            AddError(errors, "description", $"Description must be {DescriptionMaxLength} characters or fewer.");
        }

        var colorHex = ValidateAndNormalizeColorHex(request.ColorHex, errors);
        var priority = ValidateAndNormalizePriority(request.Priority, errors);
        var status = ValidateAndNormalizeStatus(request.Status, errors);

        ThrowIfAnyErrors(errors);

        return (code, name, description, colorHex, priority, status);
    }

    private async Task<(string ZoneId, string ZoneName, Guid CategoryId, string CategoryName, string ColorHex, string[] Blocks, int[] Stacks, string Status)>
        ValidateAndNormalizeZoneAsync(
            Guid clientId,
            Guid siteId,
            SaveZoneRequest request,
            CancellationToken ct)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        var zoneId = (request.ZoneId ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(zoneId))
        {
            AddError(errors, "zoneId", "Zone ID is required.");
        }
        else if (zoneId.Length > ZoneIdMaxLength)
        {
            AddError(errors, "zoneId", $"Zone ID must be {ZoneIdMaxLength} characters or fewer.");
        }
        else if (!ZoneIdRegex().IsMatch(zoneId))
        {
            AddError(errors, "zoneId", "Zone ID must match block code followed by a 2+ digit number (e.g. A-01, HS-01).");
        }

        var zoneName = (request.ZoneName ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(zoneName))
        {
            AddError(errors, "zoneName", "Zone name is required.");
        }
        else if (zoneName.Length > ZoneNameMaxLength)
        {
            AddError(errors, "zoneName", $"Zone name must be {ZoneNameMaxLength} characters or fewer.");
        }

        string categoryName = string.Empty;
        if (request.CategoryId == Guid.Empty)
        {
            AddError(errors, "categoryId", "Category is required.");
        }
        else
        {
            var category = await db.ZoneCategories
                .AsNoTracking()
                .Where(x => x.Id == request.CategoryId && x.SiteId == siteId && (clientId == Guid.Empty || x.ClientId == clientId))
                .Select(x => new { x.CategoryName })
                .FirstOrDefaultAsync(ct);

            if (category is null)
            {
                AddError(errors, "categoryId", "Selected category does not exist in this site.");
            }
            else
            {
                categoryName = category.CategoryName;
            }
        }

        var colorHex = ValidateAndNormalizeColorHex(request.ColorHex, errors);

        var normalizedBlocks = (request.Blocks ?? [])
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Select(b => b.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (normalizedBlocks.Length == 0)
        {
            AddError(errors, "blocks", "At least one yard block is required.");
        }
        else
        {
            var existingBlocks = await db.ParkingSpots
                .AsNoTracking()
                .Where(x => x.SiteId == siteId
                         && (clientId == Guid.Empty || x.ClientId == clientId)
                         && x.IsActive)
                .Select(x => x.Bay.ToUpper())
                .Distinct()
                .ToListAsync(ct);

            var validBlockSet = new HashSet<string>(existingBlocks, StringComparer.OrdinalIgnoreCase);
            var unknownBlocks = normalizedBlocks.Where(b => !validBlockSet.Contains(b)).ToArray();
            if (unknownBlocks.Length > 0)
            {
                AddError(errors, "blocks", $"Block(s) not found in site parking spots: {string.Join(", ", unknownBlocks)}.");
            }
        }

        var rawStacks = request.Stacks ?? [];
        if (rawStacks.Any(s => s <= 0))
        {
            AddError(errors, "stacks", "All stack numbers must be positive integers.");
        }

        var normalizedStacks = rawStacks
            .Where(s => s > 0)
            .Distinct()
            .ToArray();

        var status = ValidateAndNormalizeStatus(request.Status, errors);

        ThrowIfAnyErrors(errors);

        return (zoneId, zoneName, request.CategoryId, categoryName, colorHex, normalizedBlocks, normalizedStacks, status);
    }

    private static string ValidateAndNormalizeColorHex(string? raw, Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var trimmed = raw.Trim();
        if (!ColorHexRegex().IsMatch(trimmed))
        {
            AddError(errors, "colorHex", "Color must be empty or a valid #RRGGBB hex value.");
            return string.Empty;
        }

        return trimmed.ToUpperInvariant();
    }

    private static string ValidateAndNormalizePriority(string? raw, Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Normal";
        }

        return raw.Trim().ToUpperInvariant() switch
        {
            "HIGH" => "High",
            "NORMAL" => "Normal",
            "LOW" => "Low",
            _ => RecordInvalidEnum(errors, "priority", "Priority must be High, Normal, or Low.", "Normal")
        };
    }

    private static string ValidateAndNormalizeStatus(string? raw, Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Active";
        }

        return raw.Trim().ToUpperInvariant() switch
        {
            "ACTIVE" => "Active",
            "INACTIVE" => "Inactive",
            _ => RecordInvalidEnum(errors, "status", "Status must be Active or Inactive.", "Active")
        };
    }

    private static string NormalizeStatusFilter(string raw)
    {
        return raw.Trim().ToUpperInvariant() switch
        {
            "ACTIVE" => "Active",
            "INACTIVE" => "Inactive",
            _ => throw ZoneApiException.Validation(
                "Status filter must be Active or Inactive.",
                new Dictionary<string, string[]> { ["status"] = ["Status must be Active or Inactive."] })
        };
    }

    private static string RecordInvalidEnum(
        Dictionary<string, List<string>> errors,
        string field,
        string message,
        string fallback)
    {
        AddError(errors, field, message);
        return fallback;
    }

    private static void EnsureValidSite(Guid siteId)
    {
        if (siteId == Guid.Empty)
        {
            throw ZoneApiException.Validation(
                "X-Site-Id header is required.",
                new Dictionary<string, string[]> { ["siteId"] = ["A valid X-Site-Id header is required."] });
        }
    }

    private static void AddError(Dictionary<string, List<string>> errors, string field, string message)
    {
        if (!errors.TryGetValue(field, out var list))
        {
            list = [];
            errors[field] = list;
        }
        list.Add(message);
    }

    private static void ThrowIfAnyErrors(Dictionary<string, List<string>> errors)
    {
        if (errors.Count == 0)
        {
            return;
        }

        var map = errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray(), StringComparer.Ordinal);
        var firstMessage = errors.Values.SelectMany(v => v).FirstOrDefault() ?? "Validation failed.";
        throw ZoneApiException.Validation(firstMessage, map);
    }

    private static ZoneCategoryDto ToCategoryDto(ZoneCategory entity, int zoneCount) =>
        new(
            entity.Id,
            entity.CategoryCode,
            entity.CategoryName,
            entity.Description,
            entity.ColorHex,
            entity.Priority,
            entity.Status,
            zoneCount,
            entity.CreatedAt,
            entity.UpdatedAt,
            entity.CreatedBy,
            entity.UpdatedBy);

    private static ZoneDto ToZoneDto(Zone entity, string categoryName) =>
        new(
            entity.Id,
            entity.ZoneId,
            entity.ZoneName,
            entity.CategoryId,
            categoryName,
            entity.ColorHex,
            entity.Blocks,
            entity.Stacks,
            entity.Status,
            entity.CreatedAt,
            entity.UpdatedAt,
            entity.CreatedBy,
            entity.UpdatedBy);
}
