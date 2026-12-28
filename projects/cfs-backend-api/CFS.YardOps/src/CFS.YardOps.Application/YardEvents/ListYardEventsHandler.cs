using System.Text.Json;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.YardEvents;

public sealed class ListYardEventsHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor ctx,
    global::CFS.YardOps.Application.Abstractions.IGateOutStatusReader? gateOutReader = null)
    : IRequestHandler<ListYardEventsQuery, IReadOnlyList<YardEventDto>>,
      IRequestHandler<ListYardEventsPagedQuery, ListYardEventsPagedResult>
{
    private const int MaxPageSize = 100;
    private sealed record LivePlacementOverride(
        Guid PlacementId,
        Guid ParkingSpotId,
        string ParkingLocation,
        string Tier,
        ContainerSize Size,
        DateTimeOffset PlacedAt,
        double? Latitude,
        double? Longitude);

    private sealed record CandidateEventRow(
        Guid Id,
        string? ContainerNumber,
        string? VisitId,
        DateTimeOffset EventTimestamp,
        DateTimeOffset CreatedAt,
        Guid? ParkingSpotId,
        string? ParkingSpotName,
        string? Tier,
        Guid? PlacementId,
        string? TaskId);

    private sealed record OverallEventRow(
        Guid Id,
        string ContainerKey,
        YardEventStatus EventStatus,
        DateTimeOffset EventTimestamp,
        DateTimeOffset CreatedAt,
        string? ParkingSpotName);

    private sealed record PlacementSnapshot(
        Guid Id,
        string ContainerKey,
        ContainerSize Size,
        Guid ParkingSpotId,
        string ParkingSpotName,
        string ParkingLocation,
        int Tier,
        DateTimeOffset PlacedAt,
        DateTimeOffset? RemovedAt,
        double? Latitude,
        double? Longitude,
        bool HasActiveCells);

    private sealed record CompletedTaskSnapshot(
        string Id,
        TaskType Type,
        string ContainerKey,
        string Destination,
        DateTimeOffset CompletedAt);

    private static async Task<(List<global::CFS.YardOps.Domain.Entities.YardEvent> Events, Dictionary<Guid, LivePlacementOverride> Overrides)> FilterPostQueryEventsAsync(
        IYardOpsDbContext db,
        IQueryable<global::CFS.YardOps.Domain.Entities.YardEvent> orderedCandidateQuery,
        Guid clientId,
        Guid siteId,
        int? limit,
        global::CFS.YardOps.Application.Abstractions.IGateOutStatusReader? gateOutReader,
        bool excludeGateOut,
        bool distinctByContainer,
        bool onlyLiveInYard,
        bool includeImages,
        CancellationToken ct)
    {
        if (limit is <= 0)
        {
            return ([], []);
        }

        var batchSize = limit is > 0 ? Math.Clamp(limit.Value * 3, 100, 1000) : 500;
        var keptIds = new List<Guid>(limit is > 0 ? limit.Value : 64);
        var gatedOutIdsToMark = new List<Guid>();
        var stalePlacementIdsToHeal = new Dictionary<Guid, DateTimeOffset>();
        var placementOverrides = new Dictionary<Guid, LivePlacementOverride>();
        var seenContainers = distinctByContainer || onlyLiveInYard
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : null;
        var checkGateOut = excludeGateOut && gateOutReader is not null;
        var offset = 0;

        while (true)
        {
            var candidates = await orderedCandidateQuery
                .Skip(offset)
                .Take(batchSize)
                .Select(x => new CandidateEventRow(
                    x.Id,
                    x.ContainerNumber,
                    x.VisitId,
                    x.EventTimestamp,
                    x.CreatedAt,
                    x.ParkingSpotId,
                    x.ParkingSpotName,
                    x.Tier,
                    x.PlacementId,
                    x.TaskId))
                .ToListAsync(ct);

            if (candidates.Count == 0)
            {
                break;
            }

            offset += candidates.Count;

            GateOutStatusResult? gateOutStatus = null;
            if (checkGateOut)
            {
                var containerNumbers = candidates
                    .Select(x => x.ContainerNumber)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .ToArray();

                var visitIds = candidates
                    .Select(x => x.VisitId)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x!)
                    .ToArray();

                gateOutStatus = await gateOutReader!.GetGateOutStatusAsync(
                    clientId,
                    siteId,
                    containerNumbers,
                    visitIds,
                    ct);
            }

            Dictionary<string, OverallEventRow>? latestOverallByContainer = null;
            Dictionary<string, DateTimeOffset>? latestPickTimeByContainer = null;
            Dictionary<string, List<PlacementSnapshot>>? placementsByContainer = null;
            Dictionary<(Guid SpotId, int Tier), HashSet<string>>? activeCellOccupants = null;
            Dictionary<string, List<CompletedTaskSnapshot>>? completedTasksByContainer = null;

            if (onlyLiveInYard)
            {
                var batchContainerKeys = candidates
                    .Select(x => YardEventGateOutHelper.NormalizeContainerNo(x.ContainerNumber))
                    .Where(k => k.Length > 0 && (seenContainers is null || !seenContainers.Contains(k)))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var batchPlacementIds = candidates
                    .Where(x => x.PlacementId.HasValue)
                    .Select(x => x.PlacementId!.Value)
                    .Distinct()
                    .ToList();

                if (batchContainerKeys.Count > 0 || batchPlacementIds.Count > 0)
                {
                    (latestOverallByContainer, latestPickTimeByContainer, placementsByContainer, activeCellOccupants, completedTasksByContainer) =
                        await LoadLiveYardContextAsync(
                            db,
                            clientId,
                            siteId,
                            candidates,
                            batchContainerKeys,
                            batchPlacementIds,
                            ct);
                }
            }

            foreach (var item in candidates)
            {
                var normalizedContainer = YardEventGateOutHelper.NormalizeContainerNo(item.ContainerNumber);
                if (seenContainers is not null && !string.IsNullOrEmpty(normalizedContainer) && seenContainers.Contains(normalizedContainer))
                {
                    continue;
                }

                if (gateOutStatus is not null &&
                    YardEventGateOutHelper.IsGatedOut(item.ContainerNumber, item.VisitId, item.EventTimestamp, item.CreatedAt, gateOutStatus))
                {
                    gatedOutIdsToMark.Add(item.Id);
                    continue;
                }

                if (onlyLiveInYard)
                {
                    if (!TryValidateLiveCandidate(
                            item,
                            normalizedContainer,
                            gateOutStatus,
                            latestOverallByContainer,
                            latestPickTimeByContainer,
                            placementsByContainer,
                            activeCellOccupants,
                            completedTasksByContainer,
                            stalePlacementIdsToHeal,
                            out var isGatedOutFromActivePlacement,
                            out var placementOverride))
                    {
                        if (isGatedOutFromActivePlacement)
                        {
                            gatedOutIdsToMark.Add(item.Id);
                        }

                        if (seenContainers is not null && !string.IsNullOrEmpty(normalizedContainer))
                        {
                            seenContainers.Add(normalizedContainer);
                        }
                        continue;
                    }

                    if (placementOverride is not null)
                    {
                        placementOverrides[item.Id] = placementOverride;
                    }
                }

                if (seenContainers is not null && !string.IsNullOrEmpty(normalizedContainer))
                {
                    seenContainers.Add(normalizedContainer);
                }

                if (limit is null or <= 0 || keptIds.Count < limit.Value)
                {
                    keptIds.Add(item.Id);
                }

                if (limit is > 0 && keptIds.Count >= limit.Value)
                {
                    break;
                }
            }

            if ((limit is > 0 && keptIds.Count >= limit.Value) || candidates.Count < batchSize)
            {
                break;
            }
        }

        if (gatedOutIdsToMark.Count > 0)
        {
            try
            {
                await db.YardEvents
                    .Where(x => gatedOutIdsToMark.Contains(x.Id) && !x.IsGateOut)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsGateOut, true), ct);
            }
            catch
            {
                // Best-effort self-heal for missed cross-database Gate-Out updates.
            }
        }

        if (stalePlacementIdsToHeal.Count > 0)
        {
            try
            {
                var staleIds = stalePlacementIdsToHeal.Keys.ToList();
                var stalePlacements = await db.ContainerPlacements
                    .Include(x => x.Cells)
                    .Where(x => staleIds.Contains(x.Id) && x.RemovedAt == null)
                    .ToListAsync(ct);

                foreach (var sp in stalePlacements)
                {
                    if (!stalePlacementIdsToHeal.TryGetValue(sp.Id, out var gateOutAt))
                    {
                        continue;
                    }

                    sp.RemovedAt = gateOutAt;
                    sp.RemovedByEventId ??= "GATE_OUT";
                    foreach (var cell in sp.Cells.Where(c => c.ReleasedAt == null))
                    {
                        cell.ReleasedAt = gateOutAt;
                    }
                }

                if (stalePlacements.Count > 0)
                {
                    await db.SaveChangesAsync(ct);
                }
            }
            catch
            {
                // Best-effort self-heal for missed Gate-Out placement release.
            }
        }

        if (gatedOutIdsToMark.Count > 0 || stalePlacementIdsToHeal.Count > 0)
        {
            YardOpsSiteReadCache.InvalidateSite(clientId, siteId);
        }

        if (keptIds.Count == 0)
        {
            return ([], placementOverrides);
        }

        var keptEvents = await db.YardEvents
            .AsNoTracking()
            .Where(x => keptIds.Contains(x.Id))
            .OrderByDescending(x => x.EventTimestamp)
            .ThenByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(ct);

        if (includeImages)
        {
            await HydrateEventImagesAsync(db, keptEvents, ct);
        }

        return (keptEvents, placementOverrides);
    }

    private static async Task HydrateEventImagesAsync(
        IYardOpsDbContext db,
        IReadOnlyList<global::CFS.YardOps.Domain.Entities.YardEvent> events,
        CancellationToken ct)
    {
        if (events.Count == 0) return;

        var eventIds = events.Select(e => e.Id).Distinct().ToList();
        var images = await db.YardEventImages
            .AsNoTracking()
            .Where(img => eventIds.Contains(img.YardEventId))
            .ToListAsync(ct);

        var byEvent = images
            .GroupBy(img => img.YardEventId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var ev in events)
        {
            if (byEvent.TryGetValue(ev.Id, out var evImages))
            {
                ev.Images = evImages;
            }
        }
    }

    private static async Task<(
        Dictionary<string, OverallEventRow> LatestOverallByContainer,
        Dictionary<string, DateTimeOffset> LatestPickTimeByContainer,
        Dictionary<string, List<PlacementSnapshot>> PlacementsByContainer,
        Dictionary<(Guid SpotId, int Tier), HashSet<string>> ActiveCellOccupants,
        Dictionary<string, List<CompletedTaskSnapshot>> CompletedTasksByContainer)> LoadLiveYardContextAsync(
        IYardOpsDbContext db,
        Guid clientId,
        Guid siteId,
        IReadOnlyList<CandidateEventRow> candidates,
        List<string> batchContainerKeys,
        List<Guid> batchPlacementIds,
        CancellationToken ct)
    {
        var keySet = batchContainerKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var latestOverallByContainer = new Dictionary<string, OverallEventRow>(StringComparer.OrdinalIgnoreCase);
        var latestPickTimeByContainer = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

        if (batchContainerKeys.Count > 0)
        {
            var evQuery = db.YardEvents
                .AsNoTracking()
                .Where(x => x.ContainerNumber != null && x.ContainerNumber.Trim() != "");

            if (clientId != Guid.Empty) evQuery = evQuery.Where(x => x.ClientId == clientId);
            if (siteId != Guid.Empty) evQuery = evQuery.Where(x => x.SiteId == siteId);

            var allContainerEvents = await evQuery
                .Where(x => batchContainerKeys.Contains(x.ContainerNumber.Replace(" ", "").Trim().ToUpper()))
                .Select(x => new
                {
                    x.Id,
                    x.ContainerNumber,
                    x.EventStatus,
                    x.EventTimestamp,
                    x.CreatedAt,
                    x.ParkingSpotName
                })
                .ToListAsync(ct);

            foreach (var raw in allContainerEvents)
            {
                var key = YardEventGateOutHelper.NormalizeContainerNo(raw.ContainerNumber);
                if (key.Length == 0 || !keySet.Contains(key)) continue;

                var row = new OverallEventRow(raw.Id, key, raw.EventStatus, raw.EventTimestamp, raw.CreatedAt, raw.ParkingSpotName);
                if (!latestOverallByContainer.TryGetValue(key, out var existingLatest) ||
                    CompareEventOrder(row.EventTimestamp, row.CreatedAt, row.Id, existingLatest.EventTimestamp, existingLatest.CreatedAt, existingLatest.Id) > 0)
                {
                    latestOverallByContainer[key] = row;
                }

                if (raw.EventStatus == YardEventStatus.Pick)
                {
                    if (!latestPickTimeByContainer.TryGetValue(key, out var prevPick) || raw.EventTimestamp > prevPick)
                    {
                        latestPickTimeByContainer[key] = raw.EventTimestamp;
                    }
                }
            }
        }

        var placementQuery = db.ContainerPlacements.AsNoTracking();
        if (clientId != Guid.Empty) placementQuery = placementQuery.Where(x => x.ClientId == clientId);
        if (siteId != Guid.Empty) placementQuery = placementQuery.Where(x => x.SiteId == siteId);

        if (batchContainerKeys.Count > 0 && batchPlacementIds.Count > 0)
        {
            placementQuery = placementQuery.Where(x =>
                batchPlacementIds.Contains(x.Id) ||
                (x.ContainerNumber != null && batchContainerKeys.Contains(x.ContainerNumber.Replace(" ", "").Trim().ToUpper())));
        }
        else if (batchContainerKeys.Count > 0)
        {
            placementQuery = placementQuery.Where(x =>
                x.ContainerNumber != null && batchContainerKeys.Contains(x.ContainerNumber.Replace(" ", "").Trim().ToUpper()));
        }
        else
        {
            placementQuery = placementQuery.Where(x => batchPlacementIds.Contains(x.Id));
        }

        var rawPlacements = await placementQuery
            .Select(x => new
            {
                x.Id,
                x.ContainerNumber,
                x.Size,
                x.ParkingSpotId,
                x.ParkingSpotName,
                x.ParkingLocation,
                x.Tier,
                x.PlacementPoint,
                x.PlacedAt,
                x.RemovedAt,
                HasActiveCells = db.PlacementCells.Any(c => c.PlacementId == x.Id && c.ReleasedAt == null)
            })
            .ToListAsync(ct);

        var placementsByContainer = new Dictionary<string, List<PlacementSnapshot>>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in rawPlacements)
        {
            var key = YardEventGateOutHelper.NormalizeContainerNo(p.ContainerNumber);
            var snapshot = new PlacementSnapshot(
                p.Id,
                key,
                p.Size,
                p.ParkingSpotId,
                p.ParkingSpotName,
                p.ParkingLocation,
                p.Tier,
                p.PlacedAt,
                p.RemovedAt,
                p.PlacementPoint?.Y,
                p.PlacementPoint?.X,
                p.HasActiveCells);

            if (key.Length > 0)
            {
                if (!placementsByContainer.TryGetValue(key, out var list))
                {
                    list = [];
                    placementsByContainer[key] = list;
                }
                list.Add(snapshot);
            }
        }

        var activeCellOccupants = new Dictionary<(Guid SpotId, int Tier), HashSet<string>>();
        var unlinkedSpotIds = candidates
            .Where(x => !x.PlacementId.HasValue && x.ParkingSpotId.HasValue)
            .Select(x => x.ParkingSpotId!.Value)
            .Distinct()
            .ToList();

        if (unlinkedSpotIds.Count > 0)
        {
            var activeSpotOccupancyQuery =
                from cell in db.PlacementCells.AsNoTracking()
                join pl in db.ContainerPlacements.AsNoTracking() on cell.PlacementId equals pl.Id
                where cell.ReleasedAt == null
                      && pl.RemovedAt == null
                      && unlinkedSpotIds.Contains(cell.ParkingSpotId)
                      && (clientId == Guid.Empty || pl.ClientId == clientId)
                      && (siteId == Guid.Empty || pl.SiteId == siteId)
                select new
                {
                    cell.ParkingSpotId,
                    cell.Tier,
                    pl.ContainerNumber
                };

            var occupiedCells = await activeSpotOccupancyQuery.ToListAsync(ct);
            foreach (var oc in occupiedCells)
            {
                var occupant = YardEventGateOutHelper.NormalizeContainerNo(oc.ContainerNumber);
                if (occupant.Length == 0) continue;

                var cellKey = (oc.ParkingSpotId, oc.Tier);
                if (!activeCellOccupants.TryGetValue(cellKey, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    activeCellOccupants[cellKey] = set;
                }
                set.Add(occupant);
            }
        }

        var completedTasksByContainer = new Dictionary<string, List<CompletedTaskSnapshot>>(StringComparer.OrdinalIgnoreCase);
        if (batchContainerKeys.Count > 0)
        {
            var tasksQuery = db.Tasks
                .AsNoTracking()
                .Where(x => !x.IsDeleted && x.Status == YardTaskStatus.COMPLETED && x.ContainerNo != null && x.ContainerNo.Trim() != "");

            if (clientId != Guid.Empty) tasksQuery = tasksQuery.Where(x => x.ClientId == clientId);
            if (siteId != Guid.Empty) tasksQuery = tasksQuery.Where(x => x.SiteId == siteId);

            var rawTasks = await tasksQuery
                .Where(x => batchContainerKeys.Contains(x.ContainerNo.Replace(" ", "").Trim().ToUpper()))
                .Select(x => new
                {
                    x.Id,
                    x.Type,
                    x.ContainerNo,
                    x.Destination,
                    CompletedAt = x.CompletedAt ?? x.UpdatedAt
                })
                .ToListAsync(ct);

            foreach (var t in rawTasks)
            {
                var key = YardEventGateOutHelper.NormalizeContainerNo(t.ContainerNo);
                if (key.Length == 0 || !keySet.Contains(key)) continue;

                if (!completedTasksByContainer.TryGetValue(key, out var list))
                {
                    list = [];
                    completedTasksByContainer[key] = list;
                }
                list.Add(new CompletedTaskSnapshot(t.Id, t.Type, key, t.Destination, t.CompletedAt));
            }
        }

        return (latestOverallByContainer, latestPickTimeByContainer, placementsByContainer, activeCellOccupants, completedTasksByContainer);
    }

    private static bool TryValidateLiveCandidate(
        CandidateEventRow item,
        string normalizedContainer,
        GateOutStatusResult? gateOutStatus,
        Dictionary<string, OverallEventRow>? latestOverallByContainer,
        Dictionary<string, DateTimeOffset>? latestPickTimeByContainer,
        Dictionary<string, List<PlacementSnapshot>>? placementsByContainer,
        Dictionary<(Guid SpotId, int Tier), HashSet<string>>? activeCellOccupants,
        Dictionary<string, List<CompletedTaskSnapshot>>? completedTasksByContainer,
        Dictionary<Guid, DateTimeOffset> stalePlacementIdsToHeal,
        out bool isGatedOutFromActivePlacement,
        out LivePlacementOverride? placementOverride)
    {
        isGatedOutFromActivePlacement = false;
        placementOverride = null;

        if (string.IsNullOrEmpty(normalizedContainer))
        {
            return false;
        }

        List<PlacementSnapshot>? containerPlacements = null;
        if (placementsByContainer is not null)
        {
            placementsByContainer.TryGetValue(normalizedContainer, out containerPlacements);
        }

        var activePlacement = containerPlacements?
            .Where(p => p.RemovedAt is null && (p.ParkingSpotId == Guid.Empty || p.HasActiveCells))
            .OrderByDescending(p => p.PlacedAt)
            .FirstOrDefault();

        DateTimeOffset? latestPickAt = null;
        if (latestPickTimeByContainer is not null && latestPickTimeByContainer.TryGetValue(normalizedContainer, out var pickTs))
        {
            latestPickAt = pickTs;
        }

        if (activePlacement is not null)
        {
            if (activePlacement.ParkingSpotId == Guid.Empty ||
                IsUnknownText(activePlacement.ParkingLocation) ||
                IsUnknownText(activePlacement.ParkingSpotName))
            {
                return false;
            }

            if (gateOutStatus is not null &&
                YardEventGateOutHelper.IsGatedOut(normalizedContainer, item.VisitId, activePlacement.PlacedAt, activePlacement.PlacedAt, gateOutStatus))
            {
                if (YardEventGateOutHelper.TryGetLatestGateOut(normalizedContainer, gateOutStatus.LatestGateOutByContainer, out var gateOutAt))
                {
                    stalePlacementIdsToHeal[activePlacement.Id] = gateOutAt;
                }
                isGatedOutFromActivePlacement = true;
                return false;
            }

            if (latestPickAt.HasValue && latestPickAt.Value > activePlacement.PlacedAt)
            {
                return false;
            }

            if (HasDisqualifyingCompletedTaskAfter(
                    completedTasksByContainer,
                    normalizedContainer,
                    activePlacement.PlacedAt,
                    item.TaskId,
                    activePlacement.ParkingLocation,
                    ParkingTierRules.FormatTier(activePlacement.Tier),
                    strictPickupOrExitOnly: true))
            {
                return false;
            }

            if ((!item.PlacementId.HasValue || item.PlacementId.Value != activePlacement.Id) &&
                activePlacement.PlacedAt >= item.EventTimestamp)
            {
                placementOverride = new LivePlacementOverride(
                    activePlacement.Id,
                    activePlacement.ParkingSpotId,
                    activePlacement.ParkingLocation,
                    ParkingTierRules.FormatTier(activePlacement.Tier),
                    activePlacement.Size,
                    activePlacement.PlacedAt,
                    activePlacement.Latitude,
                    activePlacement.Longitude);
            }

            return true;
        }

        // No active ContainerPlacement exists for this container.
        if (item.PlacementId.HasValue)
        {
            // This DROP event created/linked a placement that has since been removed/closed
            // (picked up, moved away, Gate-Out released, or overwritten by another container).
            return false;
        }

        if (containerPlacements is { Count: > 0 } &&
            containerPlacements.Any(p => p.RemovedAt.HasValue && (p.PlacedAt >= item.EventTimestamp || p.RemovedAt.Value >= item.EventTimestamp)))
        {
            return false;
        }

        if (latestOverallByContainer is not null &&
            latestOverallByContainer.TryGetValue(normalizedContainer, out var latestOverall) &&
            latestOverall.Id != item.Id &&
            CompareEventOrder(latestOverall.EventTimestamp, latestOverall.CreatedAt, latestOverall.Id, item.EventTimestamp, item.CreatedAt, item.Id) > 0)
        {
            // A newer event exists for this container (a PICK, a DROP at UNKNOWN, or a newer valid DROP).
            return false;
        }

        if (HasDisqualifyingCompletedTaskAfter(
                completedTasksByContainer,
                normalizedContainer,
                item.EventTimestamp,
                item.TaskId,
                item.ParkingSpotName,
                item.Tier,
                strictPickupOrExitOnly: false))
        {
            return false;
        }

        if (item.ParkingSpotId.HasValue && activeCellOccupants is not null)
        {
            var eventTierLevel = ResolveCandidateTierLevel(item.ParkingSpotName, item.Tier);
            if (activeCellOccupants.TryGetValue((item.ParkingSpotId.Value, eventTierLevel), out var occupants) &&
                occupants.Any(occ => !string.Equals(occ, normalizedContainer, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasDisqualifyingCompletedTaskAfter(
        Dictionary<string, List<CompletedTaskSnapshot>>? completedTasksByContainer,
        string normalizedContainer,
        DateTimeOffset referenceTimestamp,
        string? linkedTaskId,
        string? currentSpotName,
        string? currentTier,
        bool strictPickupOrExitOnly)
    {
        if (completedTasksByContainer is null || !completedTasksByContainer.TryGetValue(normalizedContainer, out var tasks))
        {
            return false;
        }

        foreach (var t in tasks)
        {
            if (t.CompletedAt <= referenceTimestamp)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(linkedTaskId) &&
                string.Equals(t.Id, linkedTaskId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (t.Type == TaskType.PICKUP || IsExitOrNonSpotDestination(t.Destination))
            {
                return true;
            }

            if (!strictPickupOrExitOnly &&
                t.Type is TaskType.DROP or TaskType.REHANDLE or TaskType.EMPTY &&
                !LocationsEquivalent(t.Destination, currentSpotName, currentTier))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsExitOrNonSpotDestination(string? destination)
    {
        if (string.IsNullOrWhiteSpace(destination))
        {
            return true;
        }

        var d = destination.Trim().ToUpperInvariant();
        return d.StartsWith("GATE", StringComparison.Ordinal) ||
               d.StartsWith("OUT", StringComparison.Ordinal) ||
               d.StartsWith("TEMP", StringComparison.Ordinal) ||
               d.StartsWith("BUFFER", StringComparison.Ordinal) ||
               d.StartsWith("WORKSHOP", StringComparison.Ordinal) ||
               d.StartsWith("VESSEL", StringComparison.Ordinal) ||
               d.StartsWith("RAIL", StringComparison.Ordinal) ||
               d.StartsWith("TRUCK", StringComparison.Ordinal) ||
               d.StartsWith("UNKNOWN", StringComparison.Ordinal);
    }

    private static bool IsUnknownText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return value.Trim().StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase);
    }

    private static int ResolveCandidateTierLevel(string? spotName, string? tier)
    {
        if (ParkingLocationName.TryParse(spotName, out _, out _, out _, out var parsedSpotTier))
        {
            var parts = spotName!.Split(['-', '/', ' '], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 4)
            {
                return parsedSpotTier;
            }
        }

        return string.IsNullOrWhiteSpace(tier) ? ParkingTierRules.GroundLevel : ParkingTierRules.ParseTier(tier);
    }

    private static bool LocationsEquivalent(string? destination, string? spotName, string? tier)
    {
        if (string.IsNullOrWhiteSpace(destination) || string.IsNullOrWhiteSpace(spotName))
        {
            return false;
        }

        if (ParkingLocationName.TryParse(destination, out var dBay, out var dStack, out var dRow, out var dTier) &&
            ParkingLocationName.TryParse(spotName, out var sBay, out var sStack, out var sRow, out _))
        {
            var sTier = ResolveCandidateTierLevel(spotName, tier);
            return string.Equals(dBay, sBay, StringComparison.OrdinalIgnoreCase) &&
                   dStack == sStack &&
                   string.Equals(dRow, sRow, StringComparison.OrdinalIgnoreCase) &&
                   dTier == sTier;
        }

        return string.Equals(destination.Trim(), spotName.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static int CompareEventOrder(
        DateTimeOffset aEventTimestamp,
        DateTimeOffset aCreatedAt,
        Guid aId,
        DateTimeOffset bEventTimestamp,
        DateTimeOffset bCreatedAt,
        Guid bId)
    {
        var cmp = aEventTimestamp.CompareTo(bEventTimestamp);
        if (cmp != 0) return cmp;
        cmp = aCreatedAt.CompareTo(bCreatedAt);
        if (cmp != 0) return cmp;
        return aId.CompareTo(bId);
    }

    private IQueryable<global::CFS.YardOps.Domain.Entities.YardEvent> BuildFilteredQuery(
        Guid clientId,
        Guid siteId,
        string? containerNumber,
        string? visitId,
        string? eventType,
        YardEventStatus? eventStatus,
        bool excludeUnknown,
        bool excludeGateOut,
        string? search = null,
        string? detected = null,
        string? containerNo = null,
        string? size = null,
        string? spot = null,
        string? tier = null,
        string? confidence = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null)
    {
        var query = db.YardEvents
            .AsNoTracking()
            .AsQueryable();

        if (clientId != Guid.Empty)
        {
            query = query.Where(x => x.ClientId == clientId);
        }

        if (siteId != Guid.Empty)
        {
            query = query.Where(x => x.SiteId == siteId);
        }

        if (!string.IsNullOrWhiteSpace(containerNumber))
        {
            var normalizedContainer = containerNumber.Trim().ToUpperInvariant();
            query = query.Where(x => x.ContainerNumber == normalizedContainer);
        }

        if (!string.IsNullOrWhiteSpace(visitId))
        {
            var normalizedVisit = visitId.Trim();
            query = query.Where(x => x.VisitId == normalizedVisit);
        }

        if (!string.IsNullOrWhiteSpace(eventType))
        {
            var normalizedType = eventType.Trim().ToUpperInvariant();
            query = query.Where(x => x.EventType.ToUpper() == normalizedType);
        }

        if (eventStatus.HasValue)
        {
            query = query.Where(x => x.EventStatus == eventStatus.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(x =>
                (x.ContainerNumber != null && x.ContainerNumber.ToUpper().Contains(term)) ||
                (x.ParkingSpotName != null && x.ParkingSpotName.ToUpper().Contains(term)) ||
                x.EventType.ToUpper().Contains(term) ||
                x.DeviceId.ToUpper().Contains(term) ||
                (x.TaskId != null && x.TaskId.ToUpper().Contains(term)) ||
                (x.VisitId != null && x.VisitId.ToUpper().Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(detected))
        {
            var det = detected.Trim().ToLowerInvariant();
            if (det == "pick")
            {
                query = query.Where(x => x.PickupDetected == true || x.EventStatus == YardEventStatus.Pick);
            }
            else if (det == "drop")
            {
                query = query.Where(x => x.DropDetected == true || x.EventStatus == YardEventStatus.Drop);
            }
            else if (det is "none" or "neither")
            {
                query = query.Where(x => x.PickupDetected != true && x.DropDetected != true);
            }
        }

        if (!string.IsNullOrWhiteSpace(containerNo))
        {
            var normalizedContainerNo = containerNo.Replace(" ", string.Empty).Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(normalizedContainerNo))
            {
                query = query.Where(x =>
                    x.ContainerNumber != null &&
                    x.ContainerNumber.Replace(" ", string.Empty).ToUpper().Contains(normalizedContainerNo));
            }
        }

        if (!string.IsNullOrWhiteSpace(size))
        {
            var normalizedSize = size.Trim().ToUpperInvariant();
            if (normalizedSize.EndsWith("FT", StringComparison.Ordinal))
            {
                normalizedSize = normalizedSize[..^2].Trim();
            }

            if (normalizedSize == "20")
            {
                query = query.Where(x => x.ContainerSize == ContainerSize.Ft20);
            }
            else if (normalizedSize == "40")
            {
                query = query.Where(x => x.ContainerSize == ContainerSize.Ft40);
            }
            else if (int.TryParse(normalizedSize, out var numericSize))
            {
                query = query.Where(x => (int)x.ContainerSize == numericSize);
            }
            else
            {
                query = query.Where(_ => false);
            }
        }

        if (!string.IsNullOrWhiteSpace(spot))
        {
            var spotTerm = spot.Trim().ToUpperInvariant();
            query = query.Where(x => x.ParkingSpotName != null && x.ParkingSpotName.ToUpper().Contains(spotTerm));
        }

        if (!string.IsNullOrWhiteSpace(tier))
        {
            var normalizedTier = tier.Trim().ToUpperInvariant();
            query = query.Where(x => x.Tier != null && x.Tier.Trim().ToUpper() == normalizedTier);
        }

        if (!string.IsNullOrWhiteSpace(confidence))
        {
            var conf = confidence.Trim().ToLowerInvariant();
            if (conf == "high")
            {
                query = query.Where(x => x.ContainerConfidence >= 0.95);
            }
            else if (conf == "medium")
            {
                query = query.Where(x => x.ContainerConfidence >= 0.90 && x.ContainerConfidence < 0.95);
            }
            else if (conf == "low")
            {
                query = query.Where(x => x.ContainerConfidence > 0 && x.ContainerConfidence < 0.90);
            }
            else if (conf == "unknown")
            {
                query = query.Where(x =>
                    x.ContainerConfidence <= 0 ||
                    x.ContainerNumber == null ||
                    x.ContainerNumber.Trim() == string.Empty ||
                    x.ContainerNumber.ToUpper() == "UNKNOWN");
            }
            else
            {
                query = query.Where(_ => false);
            }
        }

        if (from.HasValue)
        {
            var fromUtc = from.Value.ToUniversalTime();
            query = query.Where(x => x.EventTimestamp >= fromUtc);
        }

        if (to.HasValue)
        {
            var toUtc = to.Value.ToUniversalTime();
            query = query.Where(x => x.EventTimestamp <= toUtc);
        }

        if (excludeUnknown)
        {
            query = query.Where(x =>
                x.ContainerNumber != null &&
                x.ContainerNumber.Trim() != "" &&
                !x.ContainerNumber.Trim().ToUpper().StartsWith("UNKNOWN") &&
                x.ParkingSpotName != null &&
                x.ParkingSpotName.Trim() != "" &&
                !x.ParkingSpotName.Trim().ToUpper().StartsWith("UNKNOWN"));
        }

        if (excludeGateOut)
        {
            query = query.Where(x => !x.IsGateOut);
        }

        return query;
    }

    public async Task<IReadOnlyList<YardEventDto>> Handle(ListYardEventsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();

        var canCacheLiveRecent = request.OnlyLiveInYard && c.ClientId != Guid.Empty && c.SiteId != Guid.Empty;
        var cacheKey = canCacheLiveRecent
            ? $"{request.Limit?.ToString() ?? "_"}|{request.ContainerNumber ?? "_"}|{request.VisitId ?? "_"}|{request.EventType ?? "_"}|{request.IncludeImages}"
            : string.Empty;
        if (canCacheLiveRecent
            && YardOpsSiteReadCache.TryGet<IReadOnlyList<YardEventDto>>(c.ClientId, c.SiteId, "recentLiveDrops", cacheKey, out var cachedLive)
            && cachedLive is not null)
        {
            return cachedLive;
        }

        var query = BuildFilteredQuery(
            c.ClientId,
            c.SiteId,
            request.ContainerNumber,
            request.VisitId,
            request.EventType,
            request.EventStatus,
            request.ExcludeUnknown,
            request.ExcludeGateOut);

        List<global::CFS.YardOps.Domain.Entities.YardEvent> events;
        Dictionary<Guid, LivePlacementOverride>? placementOverrides = null;
        if ((request.ExcludeGateOut && gateOutReader is not null) || request.DistinctByContainer || request.OnlyLiveInYard)
        {
            var orderedCandidateQuery = query
                .OrderByDescending(x => x.EventTimestamp)
                .ThenByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.Id);

            (events, placementOverrides) = await FilterPostQueryEventsAsync(
                db,
                orderedCandidateQuery,
                c.ClientId,
                c.SiteId,
                request.Limit,
                gateOutReader,
                request.ExcludeGateOut,
                request.DistinctByContainer,
                request.OnlyLiveInYard,
                request.IncludeImages,
                ct);
        }
        else
        {
            var orderedQuery = query
                .OrderByDescending(x => x.EventTimestamp)
                .ThenByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.Id);

            var limitedQuery = request.Limit is > 0
                ? orderedQuery.Take(request.Limit.Value)
                : orderedQuery;

            events = await limitedQuery.ToListAsync(ct);
            if (request.IncludeImages)
            {
                if (request.IncludeImages)
        {
            await HydrateEventImagesAsync(db, events, ct);
        }
            }
        }

        var dtos = events.Select(YardEventDtoMapper.MapToDto).ToList();
        if (placementOverrides is { Count: > 0 })
        {
            for (var i = 0; i < dtos.Count; i++)
            {
                var dto = dtos[i];
                if (!placementOverrides.TryGetValue(dto.Id, out var ov))
                {
                    continue;
                }

                var lat = ov.Latitude ?? dto.Latitude;
                var lng = ov.Longitude ?? dto.Longitude;
                dtos[i] = dto with
                {
                    ParkingSpotId = ov.ParkingSpotId,
                    ParkingSpotName = ov.ParkingLocation,
                    PlacementId = ov.PlacementId,
                    Tier = ov.Tier,
                    ContainerSize = ov.Size == ContainerSize.Ft40 ? "40FT" : "20FT",
                    EventTimestamp = ov.PlacedAt,
                    Latitude = lat,
                    Longitude = lng,
                    Gps = dto.Gps with { Latitude = lat, Longitude = lng }
                };
            }

            dtos = dtos
                .OrderByDescending(x => x.EventTimestamp)
                .ThenByDescending(x => x.CreatedAt)
                .ThenByDescending(x => x.Id)
                .ToList();
        }

        if (canCacheLiveRecent)
        {
            YardOpsSiteReadCache.Set<IReadOnlyList<YardEventDto>>(c.ClientId, c.SiteId, "recentLiveDrops", cacheKey, dtos, TimeSpan.FromSeconds(10));
        }

        return dtos;
    }

    public async Task<ListYardEventsPagedResult> Handle(ListYardEventsPagedQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var page = request.Page > 0 ? request.Page : 1;
        var pageSize = Math.Clamp(request.PageSize > 0 ? request.PageSize : 25, 1, MaxPageSize);

        var filtered = BuildFilteredQuery(
            c.ClientId,
            c.SiteId,
            request.ContainerNumber,
            request.VisitId,
            request.EventType,
            eventStatus: null,
            excludeUnknown: false,
            excludeGateOut: false,
            search: request.Search,
            detected: request.Detected,
            containerNo: request.ContainerNo,
            size: request.Size,
            spot: request.Spot,
            tier: request.Tier,
            confidence: request.Confidence,
            from: request.From,
            to: request.To);

        var totalCount = await filtered.CountAsync(ct);
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);

        var events = await filtered
            .OrderByDescending(x => x.EventTimestamp)
            .ThenByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        if (request.IncludeImages)
        {
            await HydrateEventImagesAsync(db, events, ct);
        }

        var items = events.Select(YardEventDtoMapper.MapToDto).ToList();
        return new ListYardEventsPagedResult(items, page, pageSize, totalCount, totalPages);
    }
}
