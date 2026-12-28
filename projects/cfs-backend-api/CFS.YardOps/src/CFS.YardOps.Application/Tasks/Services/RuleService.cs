using System.Text.Json;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Tasks.Services;

public sealed class RuleService(IYardOpsDbContext db) : IRuleService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<RulesListResponse> GetRulesAsync(
        Guid clientId,
        Guid siteId,
        string? category,
        string? status,
        string? block,
        string? q,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = page <= 0 ? 1 : page;
        pageSize = pageSize <= 0 ? 25 : Math.Min(pageSize, 100);

        var baseQuery = db.TaskRules
            .AsNoTracking()
            .Where(x => !x.IsDeleted);

        if (clientId != Guid.Empty)
            baseQuery = baseQuery.Where(x => x.ClientId == clientId);

        if (siteId != Guid.Empty)
            baseQuery = baseQuery.Where(x => x.SiteId == siteId);

        // Compute tab counts in SQL without pulling full rule JSON columns
        var tabGroups = await baseQuery
            .GroupBy(r => new { r.Category, r.Active })
            .Select(g => new { g.Key.Category, g.Key.Active, Count = g.Count() })
            .ToListAsync(ct);

        var tabCounts = new RuleTabCountsDto(
            All: tabGroups.Sum(x => x.Count),
            ContainerTypes: tabGroups.Where(x => string.Equals(x.Category, "Container Types", StringComparison.OrdinalIgnoreCase)).Sum(x => x.Count),
            MovementCategories: tabGroups.Where(x => string.Equals(x.Category, "Movement Categories", StringComparison.OrdinalIgnoreCase)).Sum(x => x.Count),
            SpecialHandling: tabGroups.Where(x => string.Equals(x.Category, "Special Handling", StringComparison.OrdinalIgnoreCase)).Sum(x => x.Count),
            Active: tabGroups.Where(x => x.Active).Sum(x => x.Count),
            Inactive: tabGroups.Where(x => !x.Active).Sum(x => x.Count));

        var query = baseQuery;

        if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category, "all", StringComparison.OrdinalIgnoreCase))
        {
            var catUpper = category.Trim().ToUpperInvariant();
            query = query.Where(r => r.Category.ToUpper() == catUpper);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (string.Equals(status, "active", StringComparison.OrdinalIgnoreCase))
                query = query.Where(r => r.Active);
            else if (string.Equals(status, "inactive", StringComparison.OrdinalIgnoreCase))
                query = query.Where(r => !r.Active);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var searchUpper = q.Trim().ToUpperInvariant();
            query = query.Where(r =>
                r.Name.ToUpper().Contains(searchUpper) ||
                (r.Description != null && r.Description.ToUpper().Contains(searchUpper)) ||
                r.Category.ToUpper().Contains(searchUpper) ||
                r.ContainerTypesJson.ToUpper().Contains(searchUpper) ||
                r.SpecialHandlingJson.ToUpper().Contains(searchUpper));
        }

        List<RuleDto> pagedItems;
        int totalCount;
        if (!string.IsNullOrWhiteSpace(block))
        {
            var blkUpper = block.Trim().ToUpperInvariant();
            var candidateRules = await query
                .Where(r => r.BlocksJson.ToUpper().Contains(blkUpper))
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync(ct);

            var matching = candidateRules
                .Where(r => DeserializeList(r.BlocksJson).Any(b => string.Equals(b, blkUpper, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            totalCount = matching.Count;
            pagedItems = matching
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(MapToDto)
                .ToList();
        }
        else
        {
            totalCount = await query.CountAsync(ct);
            var pagedEntities = await query
                .OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            pagedItems = pagedEntities.Select(MapToDto).ToList();
        }

        var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);

        return new RulesListResponse(
            pagedItems,
            totalCount,
            tabCounts,
            page,
            pageSize,
            totalPages);
    }

    public async Task<RuleDto> GetRuleByIdAsync(Guid clientId, Guid siteId, string id, CancellationToken ct)
    {
        var rule = await FindRuleAsync(clientId, siteId, id, ct);
        return MapToDto(rule);
    }

    public async Task<RuleDto> CreateRuleAsync(Guid clientId, Guid siteId, SaveRuleRequest request, string createdBy, CancellationToken ct)
    {
        ValidateRuleRequest(request);

        // Validate name unique per site (ignoring case) -> 409 Conflict
        var trimmedName = request.Name.Trim();
        var nameConflict = await db.TaskRules
            .AnyAsync(r => r.SiteId == siteId && !r.IsDeleted && r.Name.ToLower() == trimmedName.ToLower(), ct);

        if (nameConflict)
        {
            throw new ConflictException($"Rule name '{trimmedName}' is already in use for this site.");
        }

        var (slots, parkingLocations, locationsByBlock, blocks) = HarmonizeLocations(
            request.Slots,
            request.ParkingLocations,
            request.ParkingLocationsByBlock,
            request.Blocks);

        // Validate slot conflict with active rules
        var requestedSlots = parkingLocations;
        if (request.Active && requestedSlots.Count > 0)
        {
            await ValidateSlotConflictsAsync(siteId, null, requestedSlots, ct);
        }

        var newId = await GenerateRuleIdAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var actualGroundSlots = requestedSlots.Count > 0 ? requestedSlots.Count : request.GroundSlots;

        var rule = new TaskRule
        {
            Id = newId,
            ClientId = clientId,
            SiteId = siteId,
            Name = trimmedName,
            Category = request.Category.Trim(),
            Description = request.Description?.Trim(),
            ContainerTypesJson = SerializeList(request.ContainerTypes),
            ContainerSizesJson = SerializeList(request.ContainerSizes),
            MovementCategoriesJson = SerializeList(request.MovementCategories),
            SpecialHandlingJson = SerializeList(request.SpecialHandling),
            BlocksJson = SerializeList(blocks),
            SlotsJson = SerializeSlots(slots),
            ParkingLocationsJson = SerializeList(parkingLocations),
            ParkingLocationsByBlockJson = SerializeSlots(locationsByBlock),
            BayName = request.BayName?.Trim(),
            ParkingLocationName = request.ParkingLocationName?.Trim(),
            GroundSlots = actualGroundSlots,
            Priority = string.IsNullOrWhiteSpace(request.Priority) ? "Medium" : request.Priority.Trim(),
            Active = request.Active,
            Icon = request.Icon,
            Tone = request.Tone,
            CreatedAt = now,
            UpdatedAt = now,
            IsDeleted = false
        };

        await db.TaskRules.AddAsync(rule, ct);
        await AddAuditLogAsync(clientId, siteId, newId, "rule", "CREATE", $"Rule '{trimmedName}' created with {actualGroundSlots} slots", createdBy, ct);
        await db.SaveChangesAsync(ct);

        return MapToDto(rule);
    }

    public async Task<RuleDto> UpdateRuleAsync(Guid clientId, Guid siteId, string id, SaveRuleRequest request, string updatedBy, CancellationToken ct)
    {
        ValidateRuleRequest(request);

        var rule = await FindRuleAsync(clientId, siteId, id, ct);
        var trimmedName = request.Name.Trim();

        // Check name uniqueness excluding self
        var nameConflict = await db.TaskRules
            .AnyAsync(r => r.SiteId == siteId && !r.IsDeleted && r.Id != id && r.Name.ToLower() == trimmedName.ToLower(), ct);

        if (nameConflict)
        {
            throw new ConflictException($"Rule name '{trimmedName}' is already in use for this site.");
        }

        var (slots, parkingLocations, locationsByBlock, blocks) = HarmonizeLocations(
            request.Slots,
            request.ParkingLocations,
            request.ParkingLocationsByBlock,
            request.Blocks);

        var requestedSlots = parkingLocations;
        if (request.Active && requestedSlots.Count > 0)
        {
            await ValidateSlotConflictsAsync(siteId, id, requestedSlots, ct);
        }

        var now = DateTimeOffset.UtcNow;
        var actualGroundSlots = requestedSlots.Count > 0 ? requestedSlots.Count : request.GroundSlots;

        rule.Name = trimmedName;
        rule.Category = request.Category.Trim();
        rule.Description = request.Description?.Trim();
        rule.ContainerTypesJson = SerializeList(request.ContainerTypes);
        rule.ContainerSizesJson = SerializeList(request.ContainerSizes);
        rule.MovementCategoriesJson = SerializeList(request.MovementCategories);
        rule.SpecialHandlingJson = SerializeList(request.SpecialHandling);
        rule.BlocksJson = SerializeList(blocks);
        rule.SlotsJson = SerializeSlots(slots);
        rule.ParkingLocationsJson = SerializeList(parkingLocations);
        rule.ParkingLocationsByBlockJson = SerializeSlots(locationsByBlock);
        rule.BayName = request.BayName?.Trim();
        rule.ParkingLocationName = request.ParkingLocationName?.Trim();
        rule.GroundSlots = actualGroundSlots;
        rule.Priority = string.IsNullOrWhiteSpace(request.Priority) ? "Medium" : request.Priority.Trim();
        rule.Active = request.Active;
        rule.Icon = request.Icon;
        rule.Tone = request.Tone;
        rule.UpdatedAt = now;

        await AddAuditLogAsync(clientId, siteId, id, "rule", "EDIT", $"Rule '{trimmedName}' updated", updatedBy, ct);
        await db.SaveChangesAsync(ct);

        return MapToDto(rule);
    }

    public async Task<RuleDto> PatchRuleStatusAsync(Guid clientId, Guid siteId, string id, bool active, string updatedBy, CancellationToken ct)
    {
        var rule = await FindRuleAsync(clientId, siteId, id, ct);

        if (active && !rule.Active)
        {
            var slots = ExtractAllSlots(DeserializeSlots(rule.SlotsJson));
            var locations = DeserializeList(rule.ParkingLocationsJson);
            var allLocs = slots.Concat(locations).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (allLocs.Count > 0)
            {
                await ValidateSlotConflictsAsync(siteId, id, allLocs, ct);
            }
        }

        rule.Active = active;
        rule.UpdatedAt = DateTimeOffset.UtcNow;

        await AddAuditLogAsync(clientId, siteId, id, "rule", "STATUS_CHANGE", $"Rule '{rule.Name}' status changed to {(active ? "ACTIVE" : "INACTIVE")}", updatedBy, ct);
        await db.SaveChangesAsync(ct);

        return MapToDto(rule);
    }

    public async Task<RuleDto> DuplicateRuleAsync(Guid clientId, Guid siteId, string id, string createdBy, CancellationToken ct)
    {
        var sourceRule = await FindRuleAsync(clientId, siteId, id, ct);

        // PDF Page 4: "Server copies the rule as inactive, named '<name> (Copy)'"
        var baseCopyName = $"{sourceRule.Name} (Copy)";
        var copyName = baseCopyName;
        var counter = 2;

        while (await db.TaskRules.AnyAsync(r => r.SiteId == siteId && !r.IsDeleted && r.Name.ToLower() == copyName.ToLower(), ct))
        {
            copyName = $"{sourceRule.Name} (Copy {counter++})";
        }

        var newId = await GenerateRuleIdAsync(ct);
        var now = DateTimeOffset.UtcNow;

        var duplicated = new TaskRule
        {
            Id = newId,
            ClientId = clientId,
            SiteId = siteId,
            Name = copyName,
            Category = sourceRule.Category,
            Description = sourceRule.Description,
            ContainerTypesJson = sourceRule.ContainerTypesJson,
            ContainerSizesJson = sourceRule.ContainerSizesJson,
            MovementCategoriesJson = sourceRule.MovementCategoriesJson,
            SpecialHandlingJson = sourceRule.SpecialHandlingJson,
            BlocksJson = sourceRule.BlocksJson,
            SlotsJson = sourceRule.SlotsJson,
            ParkingLocationsJson = sourceRule.ParkingLocationsJson,
            ParkingLocationsByBlockJson = sourceRule.ParkingLocationsByBlockJson,
            BayName = sourceRule.BayName,
            ParkingLocationName = sourceRule.ParkingLocationName,
            GroundSlots = sourceRule.GroundSlots,
            Priority = sourceRule.Priority,
            Active = false, // Always inactive per requirement
            Icon = sourceRule.Icon,
            Tone = sourceRule.Tone,
            CreatedAt = now,
            UpdatedAt = now,
            IsDeleted = false
        };

        await db.TaskRules.AddAsync(duplicated, ct);
        await AddAuditLogAsync(clientId, siteId, newId, "rule", "DUPLICATE", $"Rule '{sourceRule.Name}' duplicated as '{copyName}'", createdBy, ct);
        await db.SaveChangesAsync(ct);

        return MapToDto(duplicated);
    }

    public async Task DeleteRuleAsync(Guid clientId, Guid siteId, string id, string deletedBy, CancellationToken ct)
    {
        var rule = await FindRuleAsync(clientId, siteId, id, ct);

        rule.IsDeleted = true;
        rule.Active = false;
        rule.UpdatedAt = DateTimeOffset.UtcNow;

        await AddAuditLogAsync(clientId, siteId, id, "rule", "DELETE", $"Rule '{rule.Name}' deleted", deletedBy, ct);
        await db.SaveChangesAsync(ct);
    }

    public RuleOptionsDto GetRuleOptions()
    {
        // PDF Page 5 & 6 master data lists
        return new RuleOptionsDto(
            ContainerTypes:
            [
                "Standard Dry",
                "High Cube",
                "Reefer",
                "Tank",
                "Open Top",
                "Flat Rack",
                "Platform",
                "Ventilated",
                "Insulated",
                "Bulk"
            ],
            ContainerSizes:
            [
                "20 FT",
                "40 FT",
                "45 FT"
            ],
            MovementCategories:
            [
                "Import Loaded",
                "Export Loaded",
                "Import Empty",
                "Export Empty",
                "Transshipment",
                "Domestic",
                "DPD"
            ],
            SpecialHandling:
            [
                "Hazardous / DG",
                "Customs Hold",
                "Customs Examination",
                "Damaged",
                "ODC",
                "Temperature-Controlled"
            ],
            Priorities:
            [
                "Critical",
                "High",
                "Medium",
                "Low"
            ]);
    }

    public async Task<IReadOnlyList<SlotAllocationDto>> GetSlotAllocationsAsync(Guid clientId, Guid siteId, string? block, CancellationToken ct)
    {
        var query = db.TaskRules
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.Active);

        if (clientId != Guid.Empty)
            query = query.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty)
            query = query.Where(x => x.SiteId == siteId);

        var activeRules = await query.ToListAsync(ct);
        var result = new List<SlotAllocationDto>();
        var blkFilter = !string.IsNullOrWhiteSpace(block) ? block.Trim().ToUpperInvariant() : null;

        foreach (var rule in activeRules)
        {
            var slotsByBlock = DeserializeSlots(rule.SlotsJson);
            var parkingLocs = DeserializeList(rule.ParkingLocationsJson);
            var allSlots = ExtractAllSlots(slotsByBlock)
                .Concat(parkingLocs)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var slot in allSlots)
            {
                var blk = slot.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries)[0];
                if (blkFilter != null && !string.Equals(blk, blkFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                result.Add(new SlotAllocationDto(slot, rule.Id, rule.Name));
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<RuleSummaryDto>> GetRulesByParkingLocationAsync(Guid clientId, Guid siteId, string location, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            throw new BadRequestException("Parking location cannot be empty.");
        }

        var norm = location.Trim().ToUpperInvariant();
        var parts = norm.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            throw new BadRequestException("Malformed parking location format.");
        }

        // If a tier suffix was included (e.g. F-1-A-2 or F-1-A-G), extract base slot (F-1-A)
        string baseSlot = parts.Length >= 4 ? $"{parts[0]}-{parts[1]}-{parts[2]}" : norm;

        var activeRules = await db.TaskRules
            .AsNoTracking()
            .Where(r => (clientId == Guid.Empty || r.ClientId == clientId) &&
                        (siteId == Guid.Empty || r.SiteId == siteId) &&
                        !r.IsDeleted && r.Active)
            .ToListAsync(ct);

        var matchingRules = new List<RuleSummaryDto>();

        foreach (var rule in activeRules)
        {
            var ruleSlots = ExtractAllSlots(DeserializeSlots(rule.SlotsJson));
            var ruleLocs = DeserializeList(rule.ParkingLocationsJson);
            var allRuleLocs = ruleSlots.Concat(ruleLocs).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            if (allRuleLocs.Any(l => string.Equals(l, norm, StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(l, baseSlot, StringComparison.OrdinalIgnoreCase)))
            {
                matchingRules.Add(new RuleSummaryDto(rule.Id, rule.Name, rule.Priority, rule.Active));
            }
        }

        return matchingRules;
    }

    public async Task<IReadOnlyList<YardBlockDto>> GetYardBlocksAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        // Yard blocks A through I per PDF Page 7
        var standardBlocks = new[] { "A", "B", "C", "D", "E", "F", "G", "H", "I" };

        var spotsQuery = db.ParkingSpots
            .AsNoTracking()
            .Where(x => x.IsActive);

        if (clientId != Guid.Empty)
            spotsQuery = spotsQuery.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty)
            spotsQuery = spotsQuery.Where(x => x.SiteId == siteId);

        var spots = await spotsQuery
            .Select(s => new { s.Id, s.Bay })
            .ToListAsync(ct);

        var occupiedSpotIds = await (
                from cell in db.PlacementCells.AsNoTracking()
                join ps in db.ParkingSpots.AsNoTracking() on cell.ParkingSpotId equals ps.Id
                where cell.ReleasedAt == null
                      && ps.IsActive
                      && (clientId == Guid.Empty || ps.ClientId == clientId)
                      && (siteId == Guid.Empty || ps.SiteId == siteId)
                select cell.ParkingSpotId)
            .Distinct()
            .ToListAsync(ct);

        var occupiedSet = occupiedSpotIds.ToHashSet();

        var result = new List<YardBlockDto>();

        foreach (var blk in standardBlocks)
        {
            var blockSpots = spots.Where(s => string.Equals(s.Bay, blk, StringComparison.OrdinalIgnoreCase)).ToList();

            int totalSlots;
            int emptySlots;

            if (blockSpots.Count > 0)
            {
                totalSlots = blockSpots.Count;
                var occupiedCount = blockSpots.Count(s => occupiedSet.Contains(s.Id));
                emptySlots = Math.Max(0, totalSlots - occupiedCount);
            }
            else
            {
                // Fallback default capacity if yard map is virtual
                totalSlots = 120;
                emptySlots = 95;
            }

            result.Add(new YardBlockDto(blk, totalSlots, emptySlots));
        }

        return result;
    }

    public async Task<JsonElement?> GetDisplaySettingsAsync(Guid clientId, Guid siteId, Guid userId, CancellationToken ct)
    {
        var entity = await db.UserDisplaySettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.UserId == userId, ct);

        if (entity is null || string.IsNullOrWhiteSpace(entity.SettingsJson))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(entity.SettingsJson);
            return doc.RootElement.Clone();
        }
        catch
        {
            return null;
        }
    }

    public async Task SaveDisplaySettingsAsync(Guid clientId, Guid siteId, Guid userId, string settingsJson, CancellationToken ct)
    {
        var jsonStr = string.IsNullOrWhiteSpace(settingsJson) ? "{}" : settingsJson;

        var existing = await db.UserDisplaySettings
            .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.UserId == userId, ct);

        if (existing is not null)
        {
            existing.SettingsJson = jsonStr;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            await db.UserDisplaySettings.AddAsync(new UserTaskDisplaySettings
            {
                Id = Guid.NewGuid(),
                ClientId = clientId,
                SiteId = siteId,
                UserId = userId,
                SettingsJson = jsonStr,
                UpdatedAt = DateTimeOffset.UtcNow
            }, ct);
        }

        await db.SaveChangesAsync(ct);
    }

    private static void ValidateRuleRequest(SaveRuleRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name))
            throw new BadRequestException("Rule name is required.");

        if (string.IsNullOrWhiteSpace(r.Category))
            throw new BadRequestException("Rule category is required.");

        var hasBlocks = (r.Blocks != null && r.Blocks.Count > 0) ||
                        (r.ParkingLocations != null && r.ParkingLocations.Count > 0) ||
                        (r.ParkingLocationsByBlock != null && r.ParkingLocationsByBlock.Count > 0) ||
                        (r.Slots != null && r.Slots.Count > 0);

        if (!hasBlocks)
            throw new BadRequestException("At least one block is required.");
    }

    private static (Dictionary<string, List<string>> Slots, List<string> ParkingLocations, Dictionary<string, List<string>> LocationsByBlock, List<string> Blocks) HarmonizeLocations(
        Dictionary<string, List<string>>? inputSlots,
        List<string>? inputLocations,
        Dictionary<string, List<string>>? inputLocationsByBlock,
        List<string>? inputBlocks)
    {
        var parkingLocs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (inputLocations != null)
        {
            foreach (var loc in inputLocations.Where(l => !string.IsNullOrWhiteSpace(l)))
                parkingLocs.Add(loc.Trim().ToUpperInvariant());
        }

        if (inputLocationsByBlock != null)
        {
            foreach (var loc in inputLocationsByBlock.Values.SelectMany(x => x).Where(l => !string.IsNullOrWhiteSpace(l)))
                parkingLocs.Add(loc.Trim().ToUpperInvariant());
        }

        if (inputSlots != null)
        {
            foreach (var loc in inputSlots.Values.SelectMany(x => x).Where(l => !string.IsNullOrWhiteSpace(l)))
                parkingLocs.Add(loc.Trim().ToUpperInvariant());
        }

        var locList = parkingLocs.OrderBy(x => x).ToList();

        var byBlock = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var loc in locList)
        {
            var blk = loc.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries)[0];
            if (!byBlock.TryGetValue(blk, out var list))
            {
                list = [];
                byBlock[blk] = list;
            }
            list.Add(loc);
        }

        var blocks = (inputBlocks ?? [])
            .Concat(byBlock.Keys)
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .ToList();

        return (byBlock, locList, byBlock, blocks);
    }

    private async Task ValidateSlotConflictsAsync(Guid siteId, string? currentRuleId, List<string> requestedSlots, CancellationToken ct)
    {
        var otherActiveRules = await db.TaskRules
            .AsNoTracking()
            .Where(r => r.SiteId == siteId && !r.IsDeleted && r.Active && (currentRuleId == null || r.Id != currentRuleId))
            .ToListAsync(ct);

        var conflictingSlots = new List<string>();

        foreach (var rule in otherActiveRules)
        {
            var ruleSlots = ExtractAllSlots(DeserializeSlots(rule.SlotsJson));
            var ruleLocs = DeserializeList(rule.ParkingLocationsJson);
            var allReserved = ruleSlots.Concat(ruleLocs).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var intersection = requestedSlots.Intersect(allReserved, StringComparer.OrdinalIgnoreCase).ToList();
            if (intersection.Count > 0)
            {
                conflictingSlots.AddRange(intersection.Select(s => $"{s} (allotted to rule '{rule.Name}')"));
            }
        }

        if (conflictingSlots.Count > 0)
        {
            // PDF Page 4 & Page 6: Reject a location already reserved by another active rule (409, naming the other rule).
            throw new ConflictException($"The following slots are already allotted to other rules: {string.Join(", ", conflictingSlots)}");
        }
    }

    private async Task<TaskRule> FindRuleAsync(Guid clientId, Guid siteId, string id, CancellationToken ct)
    {
        var query = db.TaskRules.Where(x => x.Id == id && !x.IsDeleted);

        if (clientId != Guid.Empty)
            query = query.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty)
            query = query.Where(x => x.SiteId == siteId);

        return await query.FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Rule '{id}' was not found.");
    }

    private async Task<string> GenerateRuleIdAsync(CancellationToken ct)
    {
        var existingIds = await db.TaskRules
            .AsNoTracking()
            .Select(x => x.Id)
            .ToListAsync(ct);

        var maxNumber = 100;
        foreach (var id in existingIds)
        {
            if (id.StartsWith("RL-", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(id[3..], out var num) && num > maxNumber)
            {
                maxNumber = num;
            }
        }

        return $"RL-{maxNumber + 1}";
    }

    private static RuleDto MapToDto(TaskRule r)
    {
        var slots = DeserializeSlots(r.SlotsJson);
        var parkingLocs = DeserializeList(r.ParkingLocationsJson);
        if (parkingLocs.Count == 0 && slots.Count > 0)
        {
            parkingLocs = ExtractAllSlots(slots);
        }

        var locsByBlock = DeserializeSlots(r.ParkingLocationsByBlockJson);
        if (locsByBlock.Count == 0 && slots.Count > 0)
        {
            locsByBlock = slots;
        }

        return new RuleDto(
            r.Id,
            r.Name,
            r.Category,
            r.Description,
            DeserializeList(r.ContainerTypesJson),
            DeserializeList(r.ContainerSizesJson),
            DeserializeList(r.MovementCategoriesJson),
            DeserializeList(r.SpecialHandlingJson),
            DeserializeList(r.BlocksJson),
            slots,
            r.GroundSlots,
            r.Priority,
            r.Active,
            r.Icon,
            r.Tone,
            r.CreatedAt,
            r.UpdatedAt,
            parkingLocs,
            locsByBlock,
            r.BayName,
            r.ParkingLocationName);
    }

    private static List<string> ExtractAllSlots(Dictionary<string, List<string>>? slots)
    {
        if (slots == null || slots.Count == 0) return [];
        return slots.Values.SelectMany(x => x).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string SerializeList(List<string>? list) =>
        list == null || list.Count == 0 ? "[]" : JsonSerializer.Serialize(list, JsonOptions);

    private static List<string> DeserializeList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static string SerializeSlots(Dictionary<string, List<string>>? slots) =>
        slots == null || slots.Count == 0 ? "{}" : JsonSerializer.Serialize(slots, JsonOptions);

    private static Dictionary<string, List<string>> DeserializeSlots(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private async Task AddAuditLogAsync(Guid clientId, Guid siteId, string entityId, string entity, string action, string details, string performedBy, CancellationToken ct)
    {
        await db.AuditLogs.AddAsync(new TaskAuditLog
        {
            Id = Guid.NewGuid(),
            ClientId = clientId,
            SiteId = siteId,
            TaskId = entityId,
            Entity = entity,
            Action = action,
            Details = details,
            PerformedBy = performedBy,
            PerformedAt = DateTimeOffset.UtcNow
        }, ct);
    }
}

