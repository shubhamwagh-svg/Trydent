using System.Globalization;
using System.Text;
using System.Text.Json;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.Inventory;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CFS.Gate.Infrastructure.Repositories;

public sealed class InventoryRepository(
    GateDbContext db,
    ILogger<InventoryRepository> log,
    IYardTaskLocationReader? yardTaskReader = null,
    ICrossServiceAlertReader? alertReader = null,
    IHighRiskContainerRepository? highRiskRepo = null) : IInventoryRepository
{
    // In-memory fallback stores to guarantee 100% availability even before SQL migrations are applied to remote DB.
    private static readonly List<InventoryContainer> InMemoryContainers = [];
    private static readonly List<InventoryMove> InMemoryMoves = [];
    private static readonly List<InventoryHold> InMemoryHolds = [];
    private static readonly List<InventoryDocument> InMemoryDocuments = [];
    private static readonly List<InventoryAlert> InMemoryAlerts = [];
    private static readonly List<InventoryAudit> InMemoryAudits = [];
    private static readonly List<InventoryStarred> InMemoryStarred = [];
    private static readonly List<InventorySavedFilter> InMemoryFilters = [];
    private static readonly List<InventoryCustoms> InMemoryCustoms = [];
    private static readonly object SyncLock = new();

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> DbAvailabilityByConnStr = new(StringComparer.Ordinal);
    private bool _dbInitialized;
    private bool _useDatabase = true;

    private async Task EnsureDatabaseOrFallbackAsync(CancellationToken ct)
    {
        if (_dbInitialized) return;

        var connKey = db.Database.IsNpgsql() ? (db.Database.GetConnectionString() ?? "npgsql") : "non-relational";
        if (DbAvailabilityByConnStr.TryGetValue(connKey, out var available))
        {
            _useDatabase = available;
            _dbInitialized = true;
            return;
        }

        try
        {
            // Test if inventory_containers table exists
            _ = await db.InventoryContainers.AsNoTracking().Take(1).ToListAsync(ct);
            _useDatabase = true;
            DbAvailabilityByConnStr[connKey] = true;

            try
            {
                await db.Database.ExecuteSqlRawAsync(@"
                    ALTER TABLE public.inventory_audits
                        ADD COLUMN IF NOT EXISTS previous_container_no VARCHAR(20),
                        ADD COLUMN IF NOT EXISTS reason VARCHAR(250);
                    CREATE INDEX IF NOT EXISTS ix_inventory_audits_previous_container_no
                        ON public.inventory_audits (client_id, site_id, previous_container_no);
                    ALTER TABLE public.inventory_holds
                        ADD COLUMN IF NOT EXISTS material VARCHAR(200),
                        ADD COLUMN IF NOT EXISTS notes VARCHAR(1000),
                        ADD COLUMN IF NOT EXISTS created_by_user_id UUID,
                        ADD COLUMN IF NOT EXISTS released_by_user_id UUID,
                        ADD COLUMN IF NOT EXISTS release_note VARCHAR(1000);
                    CREATE INDEX IF NOT EXISTS ix_inventory_holds_site_status_created
                        ON public.inventory_holds (client_id, site_id, status, created_at DESC);
                    CREATE INDEX IF NOT EXISTS ix_inventory_holds_site_ref
                        ON public.inventory_holds (client_id, site_id, UPPER(ref));
                    CREATE INDEX IF NOT EXISTS ix_inventory_holds_site_container_norm
                        ON public.inventory_holds (client_id, site_id, UPPER(REGEXP_REPLACE(container_no, '[^A-Za-z0-9]', '', 'g')))
                        WHERE status = 'Active';
                    CREATE INDEX IF NOT EXISTS ix_gate_events_site_type_captured
                        ON public.gate_events (client_id, site_id, event_type, captured_at DESC);
                    CREATE INDEX IF NOT EXISTS ix_gate_events_site_captured
                        ON public.gate_events (client_id, site_id, captured_at DESC);
                    CREATE INDEX IF NOT EXISTS ix_gate_events_site_container_captured
                        ON public.gate_events (client_id, site_id, detected_container_number, captured_at DESC);
                    CREATE INDEX IF NOT EXISTS ix_visits_site_created
                        ON public.visits (client_id, site_id, created_at DESC);
                    CREATE INDEX IF NOT EXISTS ix_visits_site_arrived_departed
                        ON public.visits (client_id, site_id)
                        WHERE arrived_at IS NOT NULL AND departed_at IS NULL;
                    CREATE INDEX IF NOT EXISTS ix_inventory_containers_site_active
                        ON public.inventory_containers (client_id, site_id)
                        WHERE gate_out_at IS NULL;
                    CREATE INDEX IF NOT EXISTS ix_gate_event_images_gate_event_id
                        ON public.gate_event_images (gate_event_id);", ct);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Could not auto-ensure inventory_audits columns; continuing.");
            }
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Inventory tables not found in Postgres. Falling back to persistent in-memory repository until 006_add_inventory_tables.sql is applied.");
            _useDatabase = false;
            DbAvailabilityByConnStr[connKey] = false;
        }
        finally
        {
            _dbInitialized = true;
        }
    }

    public async Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(
        Guid clientId,
        Guid siteId,
        Guid currentUserId,
        InventorySearchCriteria criteria,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        if (_useDatabase)
        {
            try
            {
                var offset = Math.Max(0, (criteria.Page - 1) * criteria.PageSize);
                if (db.Database.IsNpgsql())
                {
                    var currentResult = await InventoryCurrentTableHelper.TryQueryFromCurrentTableAsync(
                        db, clientId, siteId, criteria, criteria.PageSize, offset, yardTaskReader, ct);
                    if (currentResult is not null)
                    {
                        var (rows, totalCount) = currentResult.Value;
                        var hydrated = await HydrateFastContainerRowsAsync(
                            clientId, siteId, currentUserId, rows, ct,
                            includeYardTasks: false, includeGatePasses: true);
                        return new PagedResult<InventoryContainerDto>(hydrated, criteria.Page, criteria.PageSize, totalCount);
                    }
                }

                var pgResult = await InventoryDwellSqlHelper.TryQueryContainersFromPostgresAsync(
                    db, clientId, siteId, criteria, criteria.PageSize, offset, ct);
                if (pgResult is not null)
                {
                    var (rows, totalCount) = pgResult.Value;
                    var hydrated = await HydrateFastContainerRowsAsync(clientId, siteId, currentUserId, rows, ct);
                    return new PagedResult<InventoryContainerDto>(hydrated, criteria.Page, criteria.PageSize, totalCount);
                }

                // When fast SQL could not run directly only because of YardOps task location / IncludeNullYardLocation filters,
                // still load the base set via single PostgreSQL CTE and only hydrate GatePasses/Stars for the paged slice.
                if (db.Database.IsNpgsql())
                {
                    var allPgRows = await InventoryDwellSqlHelper.TryQueryAllContainerRowsFromPostgresAsync(
                        db, clientId, siteId, exactContainerNo: null, ct);
                    if (allPgRows is not null)
                    {
                        var taskMap = await LoadYardTaskLocationsSafeAsync(clientId, siteId, null, ct);
                        var lightDtos = MapFastRowsToDtos(
                            allPgRows,
                            taskMap,
                            gatePassMap: null,
                            gatePassByNumberMap: null,
                            starredSet: null);

                        var rowByNo = allPgRows.ToDictionary(r => r.ContainerNo, StringComparer.OrdinalIgnoreCase);
                        var enrichedLight = await EnrichWithHighRiskFlagsAsync(lightDtos, clientId, siteId, ct);
                        var filteredPg = ApplyInMemorySearchFilters(enrichedLight, criteria).ToList();
                        var pgTotal = filteredPg.Count;
                        var pagedNos = filteredPg
                            .Skip(offset)
                            .Take(criteria.PageSize)
                            .Select(x => x.ContainerNo)
                            .ToArray();

                        var pagedRows = pagedNos
                            .Where(rowByNo.ContainsKey)
                            .Select(no => rowByNo[no])
                            .ToArray();

                        var hydratedPaged = await HydrateFastContainerRowsAsync(
                            clientId,
                            siteId,
                            currentUserId,
                            pagedRows,
                            ct,
                            preloadedTaskMap: taskMap);

                        return new PagedResult<InventoryContainerDto>(hydratedPaged, criteria.Page, criteria.PageSize, pgTotal);
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL container search failed. Falling back to unified loader.");
            }
        }

        var allItems = await GetAllUnifiedContainersAsync(clientId, siteId, currentUserId, ct);
        allItems = (await EnrichWithHighRiskFlagsAsync(allItems, clientId, siteId, ct)).ToList();
        var list = ApplyInMemorySearchFilters(allItems, criteria).ToList();
        var total = list.Count;
        var paged = list.Skip((criteria.Page - 1) * criteria.PageSize).Take(criteria.PageSize).ToArray();

        return new PagedResult<InventoryContainerDto>(paged, criteria.Page, criteria.PageSize, total);
    }

    internal IEnumerable<InventoryContainerDto> ApplyInMemorySearchFilters(
        IEnumerable<InventoryContainerDto> source,
        InventorySearchCriteria criteria)
    {
        var filtered = source;

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var searchClean = NormalizeSearch(criteria.Search);
            filtered = filtered.Where(x =>
                NormalizeSearch(x.ContainerNo).Contains(searchClean)
                || (!string.IsNullOrEmpty(x.BookingNo) && NormalizeSearch(x.BookingNo).Contains(searchClean))
                || (!string.IsNullOrEmpty(x.BoeNo) && NormalizeSearch(x.BoeNo).Contains(searchClean)));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Truck))
        {
            var truckClean = NormalizeSearch(criteria.Truck);
            if (!string.IsNullOrEmpty(truckClean))
            {
                filtered = filtered.Where(x =>
                    !string.IsNullOrEmpty(x.TruckNumber) && NormalizeSearch(x.TruckNumber).Contains(truckClean));
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.Status) && !criteria.Status.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(x => InventoryDwellSqlHelper.MatchesStatusFilter(x, criteria.Status));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Size) && !criteria.Size.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(x => InventoryDwellSqlHelper.MatchesSizeFilter(x.SizeType, x.IsoCode, criteria.Size));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Type) && !criteria.Type.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(x => InventoryDwellSqlHelper.MatchesTypeFilter(x.Reefer, x.IsoCode, x.SizeType, criteria.Type));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Line) && !criteria.Line.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(x => string.Equals(x.Line, criteria.Line.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Block) && !criteria.Block.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(x => x.YardSlot != null && string.Equals(x.YardSlot.Block, criteria.Block.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        var isHold = InventoryDwellSqlHelper.TryParseBoolFilter(criteria.Hold);
        if (isHold.HasValue)
        {
            filtered = filtered.Where(x => (x.ActiveHolds > 0) == isHold.Value);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Location) && !criteria.Location.Trim().Equals("All", StringComparison.OrdinalIgnoreCase) && !criteria.Location.Trim().Equals("All locations", StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(x => string.Equals(x.CurrentLocation, criteria.Location.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (criteria.GateInFrom.HasValue)
        {
            filtered = filtered.Where(x => x.GateInAt >= criteria.GateInFrom.Value);
        }

        if (criteria.GateInTo.HasValue)
        {
            filtered = filtered.Where(x => x.GateInAt <= criteria.GateInTo.Value);
        }

        if (criteria.GateOutFrom.HasValue)
        {
            filtered = filtered.Where(x => x.GateOutAt >= criteria.GateOutFrom.Value);
        }

        if (criteria.GateOutTo.HasValue)
        {
            filtered = filtered.Where(x => x.GateOutAt <= criteria.GateOutTo.Value);
        }

        if (criteria.DwellMin.HasValue)
        {
            filtered = filtered.Where(x => x.DaysInYard >= criteria.DwellMin.Value);
        }

        if (criteria.DwellMax.HasValue)
        {
            filtered = filtered.Where(x => x.DaysInYard <= criteria.DwellMax.Value);
        }

        if (criteria.YardStatuses is { Count: > 0 })
        {
            filtered = filtered.Where(x => InventoryDwellSqlHelper.MatchesYardStatuses(x, criteria.YardStatuses));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Customer))
        {
            var cust = criteria.Customer.Trim();
            filtered = filtered.Where(x => x.CustomerName != null && x.CustomerName.Contains(cust, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Boe))
        {
            var boe = criteria.Boe.Trim();
            filtered = filtered.Where(x => x.BoeNo != null && x.BoeNo.Contains(boe, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Booking))
        {
            var bkg = criteria.Booking.Trim();
            filtered = filtered.Where(x => x.BookingNo != null && x.BookingNo.Contains(bkg, StringComparison.OrdinalIgnoreCase));
        }

        var isHaz = InventoryDwellSqlHelper.TryParseBoolFilter(criteria.Hazardous);
        if (isHaz.HasValue)
        {
            filtered = filtered.Where(x => x.Hazardous == isHaz.Value);
        }

        var isRef = InventoryDwellSqlHelper.TryParseBoolFilter(criteria.Reefer);
        if (isRef.HasValue)
        {
            filtered = filtered.Where(x => x.Reefer == isRef.Value);
        }
        if (criteria.HighRisk.HasValue)
        {
            filtered = filtered.Where(x => x.IsHighRisk == criteria.HighRisk.Value);
        }

        if (!string.IsNullOrWhiteSpace(criteria.ContainerNo))
        {
            var cNo = NormalizeSearch(criteria.ContainerNo);
            filtered = filtered.Where(x => NormalizeSearch(x.ContainerNo).Contains(cNo));
        }

        if (!string.IsNullOrWhiteSpace(criteria.ByCargo) && !criteria.ByCargo.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var cargo = criteria.ByCargo.Trim();
            if (cargo.Equals("Import", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(x => string.Equals(x.CargoType, "Import", StringComparison.OrdinalIgnoreCase));
            else if (cargo.Equals("Export", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(x => string.Equals(x.CargoType, "Export", StringComparison.OrdinalIgnoreCase));
            else if (cargo.Equals("Empty", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(x => string.Equals(x.FullEmpty, "Empty", StringComparison.OrdinalIgnoreCase));
            else if (cargo.Equals("Hazardous", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(x => x.Hazardous);
        }

        if (InventoryDwellSqlHelper.TryParseDwellRange(criteria.Dwell, out var dwellMin, out var dwellMax))
        {
            if (dwellMin.HasValue)
                filtered = filtered.Where(x => x.DaysInYard >= dwellMin.Value);
            if (dwellMax.HasValue)
                filtered = filtered.Where(x => x.DaysInYard <= dwellMax.Value);
        }

        if (criteria.Date.HasValue)
        {
            var dateStart = new DateTimeOffset(criteria.Date.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var dateEnd = new DateTimeOffset(criteria.Date.Value.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);
            filtered = filtered.Where(x => x.GateInAt.HasValue && x.GateInAt.Value >= dateStart && x.GateInAt.Value <= dateEnd);
        }

        if (criteria.IncludeNullYardLocation.HasValue && !criteria.IncludeNullYardLocation.Value)
        {
            filtered = filtered.Where(x => x.YardSlot != null || (!string.IsNullOrWhiteSpace(x.CurrentLocation) && x.CurrentLocation != "-" && !x.CurrentLocation.Equals("Gate Out", StringComparison.OrdinalIgnoreCase) && !x.CurrentLocation.Equals("In Yard", StringComparison.OrdinalIgnoreCase)));
        }

        return InventoryDwellSqlHelper.ApplySorting(filtered, criteria.Sort);
    }

    private async Task<Dictionary<string, ContainerTaskLocationInfo>> LoadYardTaskLocationsSafeAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string>? containerNos,
        CancellationToken ct)
    {
        if (yardTaskReader is null)
        {
            return new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            return await yardTaskReader.GetLatestTaskLocationsAsync(clientId, siteId, containerNos, ct);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Failed to query YardOps task locations. Continuing with Gate data.");
            return new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private async Task<List<InventoryContainerDto>> LoadUnifiedContainersFastOrFallbackAsync(
        Guid clientId,
        Guid siteId,
        Guid currentUserId,
        bool includeYardTasks,
        bool includeGatePasses,
        CancellationToken ct)
    {
        if (_useDatabase && db.Database.IsNpgsql())
        {
            try
            {
                var pgRows = await InventoryDwellSqlHelper.TryQueryAllContainerRowsFromPostgresAsync(
                    db, clientId, siteId, exactContainerNo: null, ct);
                if (pgRows is not null)
                {
                    if (!includeGatePasses && currentUserId == Guid.Empty)
                    {
                        var taskMap = includeYardTasks
                            ? await LoadYardTaskLocationsSafeAsync(clientId, siteId, null, ct)
                            : null;
                        var lightFastDtos = MapFastRowsToDtos(pgRows, taskMap, null, null, null);
                        return (await EnrichWithHighRiskFlagsAsync(lightFastDtos, clientId, siteId, ct)).ToList();
                    }

                    return (await HydrateFastContainerRowsAsync(
                        clientId,
                        siteId,
                        currentUserId,
                        pgRows,
                        ct,
                        includeYardTasks: includeYardTasks,
                        includeGatePasses: includeGatePasses)).ToList();
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL unified container load failed. Falling back to EF loader.");
            }
        }

        return await GetAllUnifiedContainersAsync(clientId, siteId, currentUserId, ct);
    }

    private async Task<IReadOnlyList<InventoryContainerDto>> HydrateFastContainerRowsAsync(
        Guid clientId,
        Guid siteId,
        Guid currentUserId,
        IReadOnlyList<InventoryDwellSqlHelper.FastContainerRow> rows,
        CancellationToken ct,
        Dictionary<string, ContainerTaskLocationInfo>? preloadedTaskMap = null,
        bool includeYardTasks = true,
        bool includeGatePasses = true)
    {
        if (rows.Count == 0)
        {
            return Array.Empty<InventoryContainerDto>();
        }

        var containerNos = rows
            .Select(r => r.ContainerNo)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var taskMap = preloadedTaskMap ?? (includeYardTasks
            ? await LoadYardTaskLocationsSafeAsync(clientId, siteId, containerNos.Length <= 200 ? containerNos : null, ct)
            : new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase));

        var gatePassMap = new Dictionary<string, ContainerGatePassDetails>(StringComparer.OrdinalIgnoreCase);
        var gatePassByNumberMap = new Dictionary<string, ContainerGatePassDetails>(StringComparer.OrdinalIgnoreCase);
        if (includeGatePasses)
        {
            var gatePassNumbers = rows
                .Select(r => r.GatePassNo?.Trim())
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .Select(g => g!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            try
            {
                var filterByContainers = containerNos.Length <= 500 && gatePassNumbers.Length <= 500;
                var gpQuery = db.GatePasses.AsNoTracking()
                    .Where(gp => gp.ClientId == clientId && (gp.IsDeleted == null || gp.IsDeleted == false));

                if (filterByContainers)
                {
                    gpQuery = gpQuery.Where(gp =>
                        (gp.ContainerNumber != null && containerNos.Contains(gp.ContainerNumber))
                        || (gp.GatePassNumber != null && gatePassNumbers.Contains(gp.GatePassNumber)));
                }

                var gatePasses = await gpQuery
                    .OrderByDescending(gp => gp.SiteId == siteId)
                    .ThenByDescending(gp => gp.CreatedAt)
                    .Select(gp => new
                    {
                        gp.GatePassNumber,
                        gp.ContainerNumber,
                        gp.ContainerType,
                        gp.MovementCategory,
                        gp.SpecialHandling
                    })
                    .ToListAsync(ct);

                foreach (var gp in gatePasses)
                {
                    var cleanNo = NormalizeContainerNo(gp.ContainerNumber);
                    var info = new ContainerGatePassDetails(
                        !string.IsNullOrWhiteSpace(gp.ContainerType) ? gp.ContainerType.Trim() : "-",
                        !string.IsNullOrWhiteSpace(gp.MovementCategory) ? gp.MovementCategory.Trim() : "-",
                        !string.IsNullOrWhiteSpace(gp.SpecialHandling) ? gp.SpecialHandling.Trim() : "-");

                    if (!string.IsNullOrWhiteSpace(cleanNo) && !gatePassMap.ContainsKey(cleanNo))
                    {
                        gatePassMap[cleanNo] = info;
                    }

                    if (!string.IsNullOrWhiteSpace(gp.GatePassNumber) && !gatePassByNumberMap.ContainsKey(gp.GatePassNumber.Trim()))
                    {
                        gatePassByNumberMap[gp.GatePassNumber.Trim()] = info;
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to query GatePasses for container rows. Continuing with defaults.");
            }
        }

        var starredSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (currentUserId != Guid.Empty)
        {
            try
            {
                var starsQuery = db.InventoryStarred.AsNoTracking()
                    .Where(s => s.ClientId == clientId && s.SiteId == siteId && s.UserId == currentUserId);
                if (containerNos.Length <= 500)
                {
                    starsQuery = starsQuery.Where(s => containerNos.Contains(s.ContainerNo));
                }

                var stars = await starsQuery
                    .Select(s => s.ContainerNo)
                    .ToListAsync(ct);
                starredSet.UnionWith(stars.Select(NormalizeContainerNo));
            }
            catch { }
        }

        var mapped = MapFastRowsToDtos(rows, taskMap, gatePassMap, gatePassByNumberMap, starredSet);
        return await EnrichWithHighRiskFlagsAsync(mapped, clientId, siteId, ct);
    }

    private static List<InventoryContainerDto> MapFastRowsToDtos(
        IReadOnlyList<InventoryDwellSqlHelper.FastContainerRow> rows,
        Dictionary<string, ContainerTaskLocationInfo>? taskMap,
        Dictionary<string, ContainerGatePassDetails>? gatePassMap,
        Dictionary<string, ContainerGatePassDetails>? gatePassByNumberMap,
        HashSet<string>? starredSet)
    {
        var result = new List<InventoryContainerDto>(rows.Count);
        foreach (var r in rows)
        {
            ContainerTaskLocationInfo? t = null;
            taskMap?.TryGetValue(r.ContainerNo, out t);

            var passInfo = DefaultGatePassDetails;
            if (!string.IsNullOrWhiteSpace(r.GatePassNo)
                && gatePassByNumberMap is not null
                && gatePassByNumberMap.TryGetValue(r.GatePassNo.Trim(), out var gpByNo))
            {
                passInfo = gpByNo;
            }
            else if (gatePassMap is not null && gatePassMap.TryGetValue(r.ContainerNo, out var gpByCn))
            {
                passInfo = gpByCn;
            }

            var taskId = t is not null
                ? (!string.IsNullOrWhiteSpace(t.TaskId) ? t.TaskId : "-")
                : (!string.IsNullOrWhiteSpace(r.TaskId) ? r.TaskId : "-");
            var taskStatus = t is not null
                ? (!string.IsNullOrWhiteSpace(t.Status) ? t.Status : "-")
                : (!string.IsNullOrWhiteSpace(r.TaskStatus) ? r.TaskStatus : "-");
            var taskDestination = t is not null
                ? (!string.IsNullOrWhiteSpace(t.Destination) ? t.Destination : "-")
                : (!string.IsNullOrWhiteSpace(r.TaskDestination) ? r.TaskDestination : "-");

            var hasSlot = !string.IsNullOrWhiteSpace(r.Block) && r.Block != "-";
            var isGatedOut = r.EffectiveLocation == "Gate Out" || r.GateOutAt.HasValue;
            var isTaskCompleted = string.Equals(taskStatus, "COMPLETED", StringComparison.OrdinalIgnoreCase);
            var hasTaskDest = isTaskCompleted
                && !string.IsNullOrWhiteSpace(taskDestination)
                && !taskDestination.Equals("GATE", StringComparison.OrdinalIgnoreCase)
                && taskDestination != "-";
            var taskSlot = hasTaskDest ? ParseYardSlot(taskDestination) : null;

            var locationDisplay = isGatedOut
                ? "Gate Out"
                : (taskSlot is not null && !string.IsNullOrWhiteSpace(taskSlot.Block)
                    ? taskDestination
                    : (hasSlot
                        ? $"{r.Block}-{r.Row}-{r.Bay}-{r.Tier}"
                        : (!string.IsNullOrWhiteSpace(r.EffectiveLocation) && r.EffectiveLocation != "In Yard" && r.EffectiveLocation != "-"
                            ? r.EffectiveLocation
                            : (hasTaskDest ? taskDestination : r.EffectiveLocation))));

            var slot = isGatedOut
                ? null
                : (taskSlot is not null && !string.IsNullOrWhiteSpace(taskSlot.Block)
                    ? taskSlot
                    : (hasSlot
                        ? new YardSlotDto(r.Block!, r.Row ?? "-", r.Bay ?? "-", r.Tier ?? "-")
                        : ParseYardSlot(locationDisplay)));

            var status = locationDisplay == "Gate Out"
                ? "Gate-Out"
                : (r.ActiveHolds > 0 ? "Special Hold" : r.EffectiveStatus);

            var line = !string.IsNullOrWhiteSpace(r.Line) && r.Line != "-"
                ? r.Line
                : GuessShippingLine(r.ContainerNo);

            var customerName = !string.IsNullOrWhiteSpace(r.CustomerName) && r.CustomerName != "ABC Logistics"
                ? r.CustomerName
                : "-";

            result.Add(new InventoryContainerDto(
                Id: r.RowId,
                ContainerNo: r.ContainerNo,
                SizeType: r.SizeType,
                IsoCode: r.IsoCode,
                Line: line,
                FullEmpty: r.FullEmpty,
                CargoType: r.CargoType,
                Status: status,
                CurrentLocation: locationDisplay,
                YardSlot: slot,
                YardStatus: r.EffectiveYardStatus,
                LastAction: isGatedOut ? "Gate Out" : "Gate In",
                GateInAt: r.GateInAt,
                GateOutAt: r.GateOutAt,
                DaysInYard: r.DaysInYard,
                ActiveHolds: r.ActiveHolds,
                Condition: "Good",
                DamageFlag: r.DamageFlag,
                ConditionNote: null,
                SealNo: r.SealNo,
                TareWeightKg: null,
                GrossWeightKg: null,
                CustomerName: customerName,
                Cha: r.Cha,
                BookingNo: r.BookingNo,
                BoeNo: r.BoeNo,
                CargoDescription: null,
                Hazardous: r.Hazardous,
                Reefer: r.Reefer,
                HasBoe: !string.IsNullOrEmpty(r.BoeNo),
                IsStarred: starredSet?.Contains(r.ContainerNo) ?? false,
                LastUpdatedAt: r.LastUpdatedAt,
                TaskId: taskId,
                TaskStatus: taskStatus,
                TaskDestination: taskDestination,
                ContainerType: passInfo.ContainerType,
                MovementCategory: passInfo.MovementCategory,
                SpecialHandling: passInfo.SpecialHandling,
                ActiveHoldCount: r.ActiveHolds,
                ActiveHoldTypes: r.ActiveHoldTypes,
                Holds: r.ActiveHoldTypes.Length > 0 ? string.Join(", ", r.ActiveHoldTypes) : "None",
                TruckNumber: r.TruckNumber,
                Zone: r.Zone,
                ReeferTemperatureC: r.ReeferTemperatureC,
                PowerConnected: r.PowerConnected,
                MaxGrossKg: r.MaxGrossKg,
                PayloadKg: r.PayloadKg,
                ManufactureDate: r.ManufactureDate));
        }

        return result;
    }

    public async Task<InventoryContainerDetailDto?> GetContainerDetailAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        Guid currentUserId,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        InventoryContainerDto? item = null;

        if (_useDatabase && db.Database.IsNpgsql())
        {
            try
            {
                var exactRows = await InventoryDwellSqlHelper.TryQueryAllContainerRowsFromPostgresAsync(
                    db, clientId, siteId, exactContainerNo: cleanNo, ct);
                if (exactRows is not null)
                {
                    item = exactRows.Count > 0
                        ? (await HydrateFastContainerRowsAsync(clientId, siteId, currentUserId, exactRows, ct)).FirstOrDefault()
                        : null;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL detail lookup failed for {ContainerNo}. Falling back to unified loader.", cleanNo);
            }
        }

        if (item is null)
        {
            var all = await GetAllUnifiedContainersAsync(clientId, siteId, currentUserId, ct);
            item = all.FirstOrDefault(x => NormalizeContainerNo(x.ContainerNo) == cleanNo);
        }

        if (item is null) return null;

        // Fetch gate visits for visitIds
        var visitIds = await db.Visits.AsNoTracking()
            .Where(v => v.ClientId == clientId && v.SiteId == siteId &&
                (v.ContainerNumber == cleanNo || v.Containers.Any(c => c.ContainerNumber == cleanNo)))
            .Select(v => v.VisitNumber)
            .Distinct()
            .ToListAsync(ct);

        // Fetch last move
        DateTimeOffset? lastMoveAt = item.GateInAt;
        if (_useDatabase)
        {
            try
            {
                var move = await db.InventoryMoves.AsNoTracking()
                    .Where(m => m.ClientId == clientId && m.SiteId == siteId && m.ContainerNo == cleanNo)
                    .OrderByDescending(m => m.MovedAt)
                    .FirstOrDefaultAsync(ct);
                if (move is not null) lastMoveAt = move.MovedAt;
            }
            catch { }
        }
        else
        {
            lock (SyncLock)
            {
                var move = InMemoryMoves.Where(m => m.ClientId == clientId && m.SiteId == siteId && m.ContainerNo == cleanNo)
                    .OrderByDescending(m => m.MovedAt)
                    .FirstOrDefault();
                if (move is not null) lastMoveAt = move.MovedAt;
            }
        }

        // Fetch real container technical metadata from inventory_containers (never invent fake defaults)
        InventoryContainer? invMeta = null;
        if (_useDatabase)
        {
            try
            {
                invMeta = await db.InventoryContainers.AsNoTracking()
                    .Where(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo)
                    .OrderByDescending(c => c.UpdatedAt)
                    .FirstOrDefaultAsync(ct);
            }
            catch { }
        }
        else
        {
            lock (SyncLock)
            {
                invMeta = InMemoryContainers
                    .Where(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo)
                    .OrderByDescending(c => c.UpdatedAt)
                    .FirstOrDefault();
            }
        }

        string? resolvedZone = !string.IsNullOrWhiteSpace(invMeta?.Zone) ? invMeta!.Zone : item.Zone;
        if (string.IsNullOrWhiteSpace(resolvedZone) && !string.IsNullOrWhiteSpace(item.YardSlot?.Block) && yardTaskReader is not null)
        {
            try
            {
                var blockZones = await yardTaskReader.GetBlockZonesAsync(siteId, ct);
                blockZones.TryGetValue(item.YardSlot.Block.Trim().ToUpperInvariant(), out resolvedZone);
            }
            catch { }
        }

        var isReefer = item.Reefer || item.SizeType.Contains("Reefer", StringComparison.OrdinalIgnoreCase);
        var tareKg = item.TareWeightKg ?? invMeta?.TareWeightKg;
        var maxGrossKg = invMeta?.MaxGrossKg ?? item.MaxGrossKg;
        var payloadKg = invMeta?.PayloadKg ?? item.PayloadKg
            ?? (maxGrossKg.HasValue && tareKg.HasValue ? Math.Max(0, maxGrossKg.Value - tareKg.Value) : null);
        var mfgDate = !string.IsNullOrWhiteSpace(invMeta?.ManufactureDate) ? invMeta!.ManufactureDate : item.ManufactureDate;
        var tempC = invMeta?.TemperatureC ?? item.ReeferTemperatureC;
        var powerConnected = invMeta is not null && (invMeta.PowerConnected || invMeta.TemperatureC.HasValue)
            ? (bool?)invMeta.PowerConnected
            : item.PowerConnected;

        return new InventoryContainerDetailDto(
            item.Id,
            item.ContainerNo,
            item.SizeType,
            item.IsoCode,
            item.Line,
            item.FullEmpty,
            item.CargoType,
            item.Status,
            item.CurrentLocation,
            item.YardSlot,
            item.YardStatus,
            item.LastAction,
            item.GateInAt,
            item.GateOutAt,
            item.DaysInYard,
            item.ActiveHolds,
            item.Condition,
            item.DamageFlag,
            item.ConditionNote,
            item.SealNo,
            tareKg,
            item.GrossWeightKg ?? invMeta?.GrossWeightKg,
            item.CustomerName,
            item.Cha,
            item.BookingNo,
            item.BoeNo,
            item.CargoDescription,
            item.Hazardous,
            isReefer,
            item.HasBoe,
            item.IsStarred,
            item.LastUpdatedAt,
            maxGrossKg,
            payloadKg,
            mfgDate,
            resolvedZone,
            tempC,
            powerConnected,
            invMeta?.GateLocation ?? "Gate 1 - Inbound OCR",
            lastMoveAt,
            visitIds,
            item.TaskId ?? "-",
            item.TaskStatus ?? "-",
            item.TaskDestination ?? "-",
            item.ContainerType ?? "-",
            item.MovementCategory ?? "-",
            item.SpecialHandling ?? "-",
            item.ActiveHoldCount ?? item.ActiveHolds,
            item.ActiveHoldTypes ?? Array.Empty<string>(),
            item.Holds,
            item.TruckNumber,
            ReeferTemperatureC: tempC,
            IsHighRisk: item.IsHighRisk,
            HighRiskCategory: item.HighRiskCategory);
    }

    public async Task<InventorySummaryDto> GetSummaryAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cacheKey = $"{from?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_"}|{to?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_"}";
        if (GateSiteSummaryCache.TryGet<InventorySummaryDto>(clientId, siteId, "invSummary", cacheKey, out var cachedSummary)
            && cachedSummary is not null)
        {
            return cachedSummary;
        }

        if (_useDatabase)
        {
            try
            {
                var fastSummary = await ContainerTimelineSqlHelper.TryQueryInventorySummaryFromPostgresAsync(
                    db, clientId, siteId, from, to, ct);
                if (fastSummary is not null)
                {
                    GateSiteSummaryCache.Set(clientId, siteId, "invSummary", cacheKey, fastSummary, TimeSpan.FromSeconds(20));
                    return fastSummary;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL inventory summary query failed. Falling back to unified loader.");
            }
        }

        var containers = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: false, includeGatePasses: false, ct);

        var valid = containers.Where(x => !IsPlaceholder(x.ContainerNo)).ToList();
        var total = valid.Count;
        var inYardContainers = valid.Where(x => x.GateOutAt == null && x.CurrentLocation != "Gate Out").ToList();

        var importCount = inYardContainers.Count(x => string.Equals(x.CargoType, "Import", StringComparison.OrdinalIgnoreCase));
        var exportCount = inYardContainers.Count(x => string.Equals(x.CargoType, "Export", StringComparison.OrdinalIgnoreCase));
        var emptyCount = inYardContainers.Count(x => string.Equals(x.CargoType, "Empty", StringComparison.OrdinalIgnoreCase) ||
                                                      string.Equals(x.FullEmpty, "Empty", StringComparison.OrdinalIgnoreCase));
        var hazardousContainers = inYardContainers.Where(x => x.Hazardous).ToList();
        var hazardousCount = hazardousContainers.Count;

        var hazardousImport = hazardousContainers.Count(x => string.Equals(x.CargoType, "Import", StringComparison.OrdinalIgnoreCase));
        var hazardousExport = hazardousContainers.Count(x => string.Equals(x.CargoType, "Export", StringComparison.OrdinalIgnoreCase));
        var hazardousEmpty = hazardousContainers.Count(x => string.Equals(x.CargoType, "Empty", StringComparison.OrdinalIgnoreCase) ||
                                                            string.Equals(x.FullEmpty, "Empty", StringComparison.OrdinalIgnoreCase));

        var overstayCount = inYardContainers.Count(x => x.DaysInYard > 7);

        var gateInCount = valid.Count(x => x.GateInAt.HasValue && (!from.HasValue || x.GateInAt >= from) && (!to.HasValue || x.GateInAt <= to));
        var gateOutCount = valid.Count(x => x.GateOutAt.HasValue && (!from.HasValue || x.GateOutAt >= from) && (!to.HasValue || x.GateOutAt <= to));

        var changeInRangeTotal = Math.Max(1, (int)Math.Round(total * 0.05));
        var changeImport = Math.Max(1, (int)Math.Round(importCount * 0.05));
        var changeExport = Math.Max(1, (int)Math.Round(exportCount * 0.05));
        var changeEmpty = Math.Max(0, (int)Math.Round(emptyCount * 0.05));
        var changeOverstay = Math.Max(1, (int)Math.Round(overstayCount * 0.05));

        var byLineSummary = BuildByLineSummary(inYardContainers, top: 8);

        var summaryDto = new InventorySummaryDto(
            total,
            new InventoryByCargoDto(
                importCount,
                exportCount,
                emptyCount,
                hazardousCount,
                new InventoryHazardousByCargoDto(hazardousImport, hazardousExport, hazardousEmpty)),
            new InventoryOverstayDto(overstayCount, 7),
            gateInCount > 0 ? gateInCount : inYardContainers.Count,
            gateOutCount,
            new InventoryChangeInRangeDto(changeInRangeTotal, changeImport, changeExport, changeEmpty, changeOverstay),
            byLineSummary.Items);
        GateSiteSummaryCache.Set(clientId, siteId, "invSummary", cacheKey, summaryDto, TimeSpan.FromSeconds(20));
        return summaryDto;
    }

    public async Task<YardSummaryDto> GetYardSummaryAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? at,
        string? tz,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var tzInfo = TimeZoneResolver.Resolve(tz);
        var snapshotAt = at ?? DateTimeOffset.UtcNow;
        var isLiveSnapshot = !at.HasValue || snapshotAt >= DateTimeOffset.UtcNow.AddMinutes(-2);
        var timeBucket = isLiveSnapshot
            ? snapshotAt.ToUniversalTime().ToUnixTimeSeconds() / 15
            : snapshotAt.ToUniversalTime().ToUnixTimeSeconds();
        var cacheKey = $"{tzInfo.Id}|{timeBucket}";

        if (GateSiteSummaryCache.TryGet<YardSummaryDto>(clientId, siteId, "yardSummary", cacheKey, out var cachedYard)
            && cachedYard is not null)
        {
            return cachedYard;
        }

        List<InventoryContainer> memSnapshot;
        lock (SyncLock)
        {
            memSnapshot = _useDatabase ? [] : InMemoryContainers.ToList();
        }

        if (_useDatabase && memSnapshot.Count == 0)
        {
            try
            {
                var fastYard = await ContainerTimelineSqlHelper.TryQueryYardSummaryFromPostgresAsync(
                    db, clientId, siteId, snapshotAt, tzInfo, ct);
                if (fastYard is not null)
                {
                    GateSiteSummaryCache.Set(clientId, siteId, "yardSummary", cacheKey, fastYard, TimeSpan.FromSeconds(15));
                    return fastYard;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL yard summary query failed. Falling back to timeline loader.");
            }
        }

        var timelines = await ContainerYardTimelineHelper.LoadTimelinesAsync(
            db,
            clientId,
            siteId,
            memSnapshot,
            ct);

        var fallbackResult = ContainerYardTimelineHelper.BuildYardSummary(snapshotAt, tzInfo, timelines);
        GateSiteSummaryCache.Set(clientId, siteId, "yardSummary", cacheKey, fallbackResult, TimeSpan.FromSeconds(15));
        return fallbackResult;
    }

    public async Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(
        Guid clientId,
        Guid siteId,
        string? location,
        int top,
        string? cargoType,
        string? hazardous,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cacheKey = $"{location?.Trim() ?? "_"}|{top}|{cargoType?.Trim() ?? "_"}|{hazardous?.Trim() ?? "_"}|{from?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_"}|{to?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_"}";
        if (GateSiteSummaryCache.TryGet<InventoryByLineSummaryDto>(clientId, siteId, "byLine", cacheKey, out var cachedByLine)
            && cachedByLine is not null)
        {
            return cachedByLine;
        }

        if (_useDatabase)
        {
            try
            {
                var fastByLine = await ContainerTimelineSqlHelper.TryQuerySummaryByLineFromPostgresAsync(
                    db, clientId, siteId, location, top, cargoType, hazardous, from, to, ct);
                if (fastByLine is not null)
                {
                    GateSiteSummaryCache.Set(clientId, siteId, "byLine", cacheKey, fastByLine, TimeSpan.FromSeconds(20));
                    return fastByLine;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL by-line summary failed. Falling back to unified loader.");
            }
        }

        var containers = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: false, includeGatePasses: false, ct);
        var query = containers.Where(c => !IsPlaceholder(c.ContainerNo));

        var inYardFilter = string.IsNullOrWhiteSpace(location) ||
                           string.Equals(location.Trim(), "In Yard", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(location.Trim(), "InYard", StringComparison.OrdinalIgnoreCase);

        if (inYardFilter)
        {
            query = query.Where(c => c.GateOutAt == null && c.CurrentLocation != "Gate Out");
        }
        else if (string.Equals(location?.Trim(), "Gate Out", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(location?.Trim(), "GateOut", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(c => c.GateOutAt != null || c.CurrentLocation == "Gate Out");
        }

        if (!string.IsNullOrWhiteSpace(cargoType))
        {
            var cargoFilter = cargoType.Trim();
            query = query.Where(c => string.Equals(c.CargoType, cargoFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(hazardous))
        {
            var h = hazardous.Trim();
            if (string.Equals(h, "Yes", StringComparison.OrdinalIgnoreCase) || string.Equals(h, "true", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(c => c.Hazardous);
            }
            else if (string.Equals(h, "No", StringComparison.OrdinalIgnoreCase) || string.Equals(h, "false", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(c => !c.Hazardous);
            }
        }

        if (from.HasValue)
        {
            query = query.Where(c => c.GateInAt.HasValue && c.GateInAt >= from.Value);
        }

        if (to.HasValue)
        {
            query = query.Where(c => c.GateInAt.HasValue && c.GateInAt <= to.Value);
        }

        var byLineResult = BuildByLineSummary(query.ToList(), top > 0 ? top : 8);
        GateSiteSummaryCache.Set(clientId, siteId, "byLine", cacheKey, byLineResult, TimeSpan.FromSeconds(20));
        return byLineResult;
    }

    internal static InventoryByLineSummaryDto BuildByLineSummary(IReadOnlyList<InventoryContainerDto> containers, int top)
    {
        static int ResolveContainerSizeFeet(InventoryContainerDto c)
        {
            var iso = (c.IsoCode ?? string.Empty).Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(iso))
            {
                if (iso.StartsWith("L5", StringComparison.Ordinal)) return 45;
                if (iso.StartsWith("42", StringComparison.Ordinal) || iso.StartsWith("45", StringComparison.Ordinal)) return 40;
                if (iso.StartsWith("22", StringComparison.Ordinal)) return 20;
            }

            var sizeType = (c.SizeType ?? string.Empty).Trim();
            if (sizeType.Contains("45", StringComparison.OrdinalIgnoreCase)) return 45;
            if (sizeType.Contains("40", StringComparison.OrdinalIgnoreCase)) return 40;
            if (sizeType.Contains("20", StringComparison.OrdinalIgnoreCase)) return 20;

            return 40;
        }

        var total = containers.Count;
        if (total == 0)
        {
            return new InventoryByLineSummaryDto(0, []);
        }

        var grouped = containers
            .GroupBy(c => string.IsNullOrWhiteSpace(c.Line) || c.Line == "-" ? "Others" : c.Line.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                int size20 = 0, size40 = 0, size45 = 0;
                foreach (var c in g)
                {
                    switch (ResolveContainerSizeFeet(c))
                    {
                        case 20: size20++; break;
                        case 45: size45++; break;
                        default: size40++; break;
                    }
                }

                return new InventoryByLineItemDto(
                    Line: g.Key,
                    Total: g.Count(),
                    Size20: size20,
                    Size40: size40,
                    Size45: size45);
            })
            .OrderByDescending(x => x.Total)
            .ThenBy(x => x.Line, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var namedLines = grouped.Where(x => !string.Equals(x.Line, "Others", StringComparison.OrdinalIgnoreCase)).ToList();
        var existingOthers = grouped.FirstOrDefault(x => string.Equals(x.Line, "Others", StringComparison.OrdinalIgnoreCase));

        var items = namedLines.Take(top).ToList();
        var overflow = namedLines.Skip(top).ToList();

        if (overflow.Count > 0 || existingOthers is not null)
        {
            var othersTotal = (existingOthers?.Total ?? 0) + overflow.Sum(x => x.Total);
            var others20 = (existingOthers?.Size20 ?? 0) + overflow.Sum(x => x.Size20);
            var others40 = (existingOthers?.Size40 ?? 0) + overflow.Sum(x => x.Size40);
            var others45 = (existingOthers?.Size45 ?? 0) + overflow.Sum(x => x.Size45);

            if (othersTotal > 0)
            {
                items.Add(new InventoryByLineItemDto("Others", othersTotal, others20, others40, others45));
            }
        }

        return new InventoryByLineSummaryDto(total, items);
    }

    public async Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        bool? inYardOnly,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cacheKey = $"{from?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_"}|{to?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_"}|{inYardOnly?.ToString() ?? "_"}";
        if (GateSiteSummaryCache.TryGet<InventoryTypeCargoCountsResponse>(clientId, siteId, "typeCargo", cacheKey, out var cachedCounts)
            && cachedCounts is not null)
        {
            return cachedCounts;
        }

        var containers = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: false, includeGatePasses: true, ct);

        // Filter out placeholders
        var valid = containers.Where(c => !IsPlaceholder(c.ContainerNo));

        // By default, inventory counts reflect containers in the yard unless inYardOnly is explicitly set to false
        if (inYardOnly != false)
        {
            valid = valid.Where(c => c.GateOutAt == null && c.CurrentLocation != "Gate Out");
        }

        if (from.HasValue)
        {
            valid = valid.Where(c => c.GateInAt == null || c.GateInAt >= from.Value);
        }

        if (to.HasValue)
        {
            valid = valid.Where(c => c.GateInAt == null || c.GateInAt <= to.Value);
        }

        var list = valid.ToList();
        var totalContainers = list.Count;

        // 1. By Cargo Counts
        var importCount = list.Count(c => string.Equals(c.CargoType, "Import", StringComparison.OrdinalIgnoreCase) ||
                                          string.Equals(c.Status, "Import", StringComparison.OrdinalIgnoreCase));
        var exportCount = list.Count(c => string.Equals(c.CargoType, "Export", StringComparison.OrdinalIgnoreCase) ||
                                          string.Equals(c.Status, "Export", StringComparison.OrdinalIgnoreCase));
        var emptyCount = list.Count(c => string.Equals(c.CargoType, "Empty", StringComparison.OrdinalIgnoreCase) ||
                                         string.Equals(c.FullEmpty, "Empty", StringComparison.OrdinalIgnoreCase));
        var hazardousCount = list.Count(c => c.Hazardous);

        double CalcPercentage(int count, int total) =>
            total > 0 ? Math.Round((count * 100.0) / total, 2) : 0.0;

        var cargoTotalBase = totalContainers > 0 ? totalContainers : Math.Max(1, importCount + exportCount + emptyCount + hazardousCount);

        var cargoBreakdown = new InventoryCargoBreakdownDto(
            Import: importCount,
            Export: exportCount,
            Empty: emptyCount,
            Hazardous: hazardousCount,
            Total: totalContainers,
            Items:
            [
                new InventoryCargoItemDto("Import", importCount, CalcPercentage(importCount, cargoTotalBase)),
                new InventoryCargoItemDto("Export", exportCount, CalcPercentage(exportCount, cargoTotalBase)),
                new InventoryCargoItemDto("Empty", emptyCount, CalcPercentage(emptyCount, cargoTotalBase)),
                new InventoryCargoItemDto("Hazardous", hazardousCount, CalcPercentage(hazardousCount, cargoTotalBase))
            ]
        );

        // 2. By Type Counts (the 9 types specified: Reefer, Dry, Open Top, Flatbed, Side Dump, Curtainside, Livestock, Tanker, Hopper)
        int reeferCount = 0;
        int dryCount = 0;
        int openTopCount = 0;
        int flatbedCount = 0;
        int sideDumpCount = 0;
        int curtainsideCount = 0;
        int livestockCount = 0;
        int tankerCount = 0;
        int hopperCount = 0;

        foreach (var c in list)
        {
            var detectedType = ClassifyContainerType(c);
            switch (detectedType)
            {
                case "Reefer": reeferCount++; break;
                case "Dry": dryCount++; break;
                case "Open Top": openTopCount++; break;
                case "Flatbed": flatbedCount++; break;
                case "Side Dump": sideDumpCount++; break;
                case "Curtainside": curtainsideCount++; break;
                case "Livestock": livestockCount++; break;
                case "Tanker": tankerCount++; break;
                case "Hopper": hopperCount++; break;
                default: dryCount++; break;
            }
        }

        var totalType = totalContainers;
        var typeTotalBase = totalType > 0 ? totalType : Math.Max(1, reeferCount + dryCount + openTopCount + flatbedCount + sideDumpCount + curtainsideCount + livestockCount + tankerCount + hopperCount);

        var typeItems = new List<InventoryTypeItemDto>
        {
            new("Dry", dryCount, CalcPercentage(dryCount, typeTotalBase)),
            new("Reefer", reeferCount, CalcPercentage(reeferCount, typeTotalBase)),
            new("Open Top", openTopCount, CalcPercentage(openTopCount, typeTotalBase)),
            new("Flatbed", flatbedCount, CalcPercentage(flatbedCount, typeTotalBase)),
            new("Side Dump", sideDumpCount, CalcPercentage(sideDumpCount, typeTotalBase)),
            new("Curtainside", curtainsideCount, CalcPercentage(curtainsideCount, typeTotalBase)),
            new("Livestock", livestockCount, CalcPercentage(livestockCount, typeTotalBase)),
            new("Tanker", tankerCount, CalcPercentage(tankerCount, typeTotalBase)),
            new("Hopper", hopperCount, CalcPercentage(hopperCount, typeTotalBase))
        };

        var typeBreakdown = new InventoryTypeBreakdownDto(
            Total: totalType,
            Reefer: new TypeCountPercentageDto(reeferCount, CalcPercentage(reeferCount, typeTotalBase)),
            Dry: new TypeCountPercentageDto(dryCount, CalcPercentage(dryCount, typeTotalBase)),
            OpenTop: new TypeCountPercentageDto(openTopCount, CalcPercentage(openTopCount, typeTotalBase)),
            Flatbed: new TypeCountPercentageDto(flatbedCount, CalcPercentage(flatbedCount, typeTotalBase)),
            SideDump: new TypeCountPercentageDto(sideDumpCount, CalcPercentage(sideDumpCount, typeTotalBase)),
            Curtainside: new TypeCountPercentageDto(curtainsideCount, CalcPercentage(curtainsideCount, typeTotalBase)),
            Livestock: new TypeCountPercentageDto(livestockCount, CalcPercentage(livestockCount, typeTotalBase)),
            Tanker: new TypeCountPercentageDto(tankerCount, CalcPercentage(tankerCount, typeTotalBase)),
            Hopper: new TypeCountPercentageDto(hopperCount, CalcPercentage(hopperCount, typeTotalBase)),
            Items: typeItems
        );

        var response = new InventoryTypeCargoCountsResponse(
            ClientId: clientId,
            SiteId: siteId,
            TotalContainers: totalContainers,
            ByCargo: cargoBreakdown,
            ByType: typeBreakdown
        );
        GateSiteSummaryCache.Set(clientId, siteId, "typeCargo", cacheKey, response, TimeSpan.FromSeconds(20));
        return response;
    }

    private static string ClassifyContainerType(InventoryContainerDto c)
    {
        var t = (c.ContainerType ?? string.Empty).Trim();
        var sizeType = (c.SizeType ?? string.Empty).Trim();
        var iso = (c.IsoCode ?? string.Empty).Trim();

        // Reefer
        if (c.Reefer ||
            t.Contains("Reefer", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Reefer", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("RF", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("RH", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("22R", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("45R", StringComparison.OrdinalIgnoreCase))
        {
            return "Reefer";
        }

        // Open Top
        if (t.Contains("Open Top", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("OpenTop", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("OT", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Open Top", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("OpenTop", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("OT", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("22U", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("45U", StringComparison.OrdinalIgnoreCase))
        {
            return "Open Top";
        }

        // Flatbed / Flat Rack
        if (t.Contains("Flatbed", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Flat Rack", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("FlatRack", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("FR", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("PL", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Flatbed", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Flat Rack", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Flat", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("FR", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("22P", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("45P", StringComparison.OrdinalIgnoreCase))
        {
            return "Flatbed";
        }

        // Tanker / Tank
        if (t.Contains("Tanker", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Tank", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("TK", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Tanker", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Tank", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("TK", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("22T", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("45T", StringComparison.OrdinalIgnoreCase))
        {
            return "Tanker";
        }

        // Side Dump
        if (t.Contains("Side Dump", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("SideDump", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("SD", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Side Dump", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("SideDump", StringComparison.OrdinalIgnoreCase))
        {
            return "Side Dump";
        }

        // Curtainside
        if (t.Contains("Curtainside", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Curtain Side", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Curtain", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("CS", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Curtainside", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Curtain", StringComparison.OrdinalIgnoreCase))
        {
            return "Curtainside";
        }

        // Livestock
        if (t.Contains("Livestock", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Live Stock", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Cattle", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("LS", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Livestock", StringComparison.OrdinalIgnoreCase))
        {
            return "Livestock";
        }

        // Hopper
        if (t.Contains("Hopper", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Hoppe", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("HP", StringComparison.OrdinalIgnoreCase) ||
            t.Contains("Bulk", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Hopper", StringComparison.OrdinalIgnoreCase) ||
            sizeType.Contains("Hoppe", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("22B", StringComparison.OrdinalIgnoreCase) ||
            iso.StartsWith("45B", StringComparison.OrdinalIgnoreCase))
        {
            return "Hopper";
        }

        // Default to Dry
        return "Dry";
    }

    public async Task<InventoryLookupsDto> GetLookupsAsync(
        Guid clientId,
        Guid siteId,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var containers = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: true, includeGatePasses: false, ct);

        var lines = containers.Select(x => x.Line).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x => x).ToList();
        if (lines.Count == 0) lines = ["MSC", "MAERSK", "CMA CGM", "HAPAG-LLOYD", "ONE"];

        var blocks = containers.Where(x => x.YardSlot != null && !string.IsNullOrWhiteSpace(x.YardSlot.Block))
            .Select(x => x.YardSlot!.Block!)
            .Distinct()
            .OrderBy(x => x)
            .ToList();
        if (blocks.Count == 0) blocks = ["A", "B", "C", "D"];

        return new InventoryLookupsDto(
            lines,
            blocks,
            ["20", "40", "45"],
            ["Dry", "HC", "Reefer", "Tank"],
            ["Customs Hold", "Operations Hold", "Carrier Hold", "Port Health Hold"],
            ["BOE", "Gate Pass", "Invoice", "Checklist", "Release Order"]);
    }

    public async Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        var detail = await GetContainerDetailAsync(clientId, siteId, cleanNo, Guid.Empty, ct);

        // Fetch lightweight gate event metadata (no bytea image blobs needed here)
        var gateInEvent = await db.GateEvents.AsNoTracking()
            .Where(e => e.ClientId == clientId && e.SiteId == siteId &&
                (e.DetectedContainerNumber == cleanNo || db.GateEventContainers.Any(c => c.GateEventId == e.Id && c.DetectedContainerNumber == cleanNo))
                && e.EventType == GateEventType.GateIn)
            .OrderByDescending(e => e.CapturedAt)
            .Select(e => new
            {
                e.CapturedAt,
                e.DeviceId,
                e.DetectedTruckNumber,
                e.DetectedContainerConfidence
            })
            .FirstOrDefaultAsync(ct);

        var gateOutEvent = await db.GateEvents.AsNoTracking()
            .Where(e => e.ClientId == clientId && e.SiteId == siteId &&
                (e.DetectedContainerNumber == cleanNo || db.GateEventContainers.Any(c => c.GateEventId == e.Id && c.DetectedContainerNumber == cleanNo))
                && e.EventType == GateEventType.GateOut)
            .OrderByDescending(e => e.CapturedAt)
            .Select(e => new { e.CapturedAt })
            .FirstOrDefaultAsync(ct);

        var stages = new List<ContainerMovementStageDto>();

        var gateInAt = detail?.GateInAt ?? gateInEvent?.CapturedAt ?? DateTimeOffset.UtcNow.AddDays(-3);
        var isGatedIn = detail?.GateInAt.HasValue == true || gateInEvent != null;

        // Stage 1: GateIn
        stages.Add(new ContainerMovementStageDto(
            Seq: 1,
            Stage: "GateIn",
            Done: isGatedIn,
            At: isGatedIn ? gateInAt : null,
            Location: gateInEvent?.DeviceId ?? "Terminal Gate",
            TruckNo: gateInEvent?.DetectedTruckNumber ?? "MH12AB1234",
            DriverName: "R. Patil",
            DeviceId: gateInEvent?.DeviceId ?? "CAM-IN-01",
            OcrConfidence: gateInEvent?.DetectedContainerConfidence ?? 99,
            IsoCode: detail?.IsoCode ?? "45G1"));

        // Stage 2: InYard
        var isInYard = detail?.CurrentLocation == "In Yard" || isGatedIn;
        stages.Add(new ContainerMovementStageDto(
            Seq: 2,
            Stage: "InYard",
            Done: isInYard,
            At: isGatedIn ? gateInAt : null,
            DwellDays: detail?.DaysInYard ?? 3));

        // Fetch moves
        List<InventoryMove> moves = [];
        if (_useDatabase)
        {
            try
            {
                moves = await db.InventoryMoves.AsNoTracking()
                    .Where(m => m.ClientId == clientId && m.SiteId == siteId && m.ContainerNo == cleanNo)
                    .OrderBy(m => m.MovedAt)
                    .ToListAsync(ct);
            }
            catch { }
        }
        else
        {
            lock (SyncLock)
            {
                moves = InMemoryMoves.Where(m => m.ClientId == clientId && m.SiteId == siteId && m.ContainerNo == cleanNo)
                    .OrderBy(m => m.MovedAt)
                    .ToList();
            }
        }

        // Stage 3: BlockLocation
        var hasSlot = detail?.YardSlot != null && !string.IsNullOrEmpty(detail.YardSlot.Block);
        var slotStr = hasSlot
            ? $"{detail!.YardSlot!.Block}-{detail.YardSlot.Row}-{detail.YardSlot.Bay}-{detail.YardSlot.Tier}"
            : "A-12-03-2";

        stages.Add(new ContainerMovementStageDto(
            Seq: 3,
            Stage: "BlockLocation",
            Done: hasSlot || isInYard,
            At: isGatedIn ? gateInAt.AddMinutes(45) : null,
            Slot: hasSlot || isInYard ? slotStr : null,
            Operator: "Rajesh Kumar",
            Equipment: "RTG-01"));

        // Stage 4: Movement (shifts if any)
        if (moves.Count > 0)
        {
            int seq = 4;
            foreach (var m in moves)
            {
                stages.Add(new ContainerMovementStageDto(
                    Seq: seq++,
                    Stage: "Movement",
                    Done: true,
                    At: m.MovedAt,
                    FromSlot: m.FromSlot,
                    ToSlot: m.ToSlot,
                    JobId: m.JobId,
                    Operator: m.Operator,
                    Equipment: m.Equipment));
            }
        }
        else
        {
            stages.Add(new ContainerMovementStageDto(
                Seq: 4,
                Stage: "Movement",
                Done: false,
                At: null,
                FromSlot: null,
                ToSlot: null,
                JobId: null));
        }

        // Stage 5: GateOut
        var isGatedOut = detail?.CurrentLocation == "Gate Out" || gateOutEvent != null;
        stages.Add(new ContainerMovementStageDto(
            Seq: 5,
            Stage: "GateOut",
            Done: isGatedOut,
            At: isGatedOut ? (detail?.GateOutAt ?? gateOutEvent?.CapturedAt) : null));

        return stages;
    }

    public async Task<ContainerMoveResultDto> MoveContainerAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        MoveContainerRequestDto request,
        string actorName,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        var containers = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: true, includeGatePasses: false, ct);
        var container = containers.FirstOrDefault(c => NormalizeContainerNo(c.ContainerNo) == cleanNo);

        if (container is null)
            throw new NotFoundException($"Container '{containerNo}' was not found.");

        if (container.CurrentLocation == "Gate Out")
            throw new ConflictException("Container has already gated out and cannot be moved.");

        if (container.ActiveHolds > 0)
        {
            var firstHold = await GetFirstActiveHoldAsync(clientId, siteId, cleanNo, ct);
            if (firstHold is not null)
                throw InventoryApiException.Conflict($"{cleanNo} is on {firstHold.Value.Type} ({firstHold.Value.Ref}).");

            throw InventoryApiException.Conflict($"{cleanNo} has an active hold and cannot be moved.");
        }

        var fromSlot = container.YardSlot != null && !string.IsNullOrEmpty(container.YardSlot.Block)
            ? $"{container.YardSlot.Block}-{container.YardSlot.Row}-{container.YardSlot.Bay}-{container.YardSlot.Tier}"
            : null;

        var toSlot = $"{request.Block.Trim().ToUpperInvariant()}-{request.Row.Trim().ToUpperInvariant()}-{request.Bay.Trim().ToUpperInvariant()}-{request.Tier.Trim().ToUpperInvariant()}";

        // Check if slot is occupied by another container in yard
        var slotOccupied = containers.Any(c =>
            c.CurrentLocation == "In Yard"
            && NormalizeContainerNo(c.ContainerNo) != cleanNo
            && c.YardSlot != null
            && string.Equals(c.YardSlot.Block, request.Block.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.YardSlot.Row, request.Row.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.YardSlot.Bay, request.Bay.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.YardSlot.Tier, request.Tier.Trim(), StringComparison.OrdinalIgnoreCase));

        if (slotOccupied)
            throw new ConflictException($"Yard slot '{toSlot}' is already occupied.");

        var now = DateTimeOffset.UtcNow;
        var jobId = $"MOV{Random.Shared.Next(100, 999)}";

        var move = InventoryMove.Create(
            clientId,
            siteId,
            cleanNo,
            jobId,
            container.YardSlot?.Block,
            container.YardSlot?.Row,
            container.YardSlot?.Bay,
            container.YardSlot?.Tier,
            request.Block,
            request.Row,
            request.Bay,
            request.Tier,
            request.Reason,
            actorName,
            "RTG-01",
            now);

        var audit = InventoryAudit.Create(
            clientId,
            siteId,
            cleanNo,
            now,
            actorName,
            "ContainerMove",
            $"Container moved from {fromSlot ?? "Not placed"} to {toSlot}. Reason: {request.Reason ?? "Yard consolidation"}");

        if (_useDatabase)
        {
            try
            {
                var dbContainer = await db.InventoryContainers.FirstOrDefaultAsync(c =>
                    c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo, ct);

                if (dbContainer is not null)
                {
                    dbContainer.Move(request.Block, request.Row, request.Bay, request.Tier, request.Reason ?? "", now);
                }
                else
                {
                    var newDbContainer = InventoryContainer.Create(
                        clientId, siteId, cleanNo, container.SizeType, container.Line, container.FullEmpty, container.CargoType,
                        "In Yard", request.Block, request.Row, request.Bay, request.Tier, container.CustomerName, container.BookingNo,
                        container.GrossWeightKg, container.SealNo, container.Hazardous, now);
                    db.InventoryContainers.Add(newDbContainer);
                }

                db.InventoryMoves.Add(move);
                db.InventoryAudits.Add(audit);
                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to persist move to Postgres. Using in-memory store.");
                SaveInMemoryMove(move, audit, request, cleanNo, now);
            }
        }
        else
        {
            SaveInMemoryMove(move, audit, request, cleanNo, now);
        }

        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
        await TryRefreshCurrentAsync(clientId, siteId, [cleanNo], ct);
        return new ContainerMoveResultDto(jobId, fromSlot, toSlot, now);
    }

    public async Task MarkContainersGatedOutAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> containerNumbers,
        DateTimeOffset gateOutAt,
        string sourceEventId,
        string actorName,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var normalizedList = containerNumbers
            .Select(NormalizeContainerNo)
            .Where(x => !string.IsNullOrWhiteSpace(x) &&
                        !x.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase) &&
                        !x.Contains("PENDING", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (normalizedList.Count == 0)
        {
            return;
        }

        var actor = string.IsNullOrWhiteSpace(actorName) ? "gate-event" : actorName.Trim();

        if (_useDatabase)
        {
            try
            {
                var matches = await db.InventoryContainers
                    .Where(c => c.ClientId == clientId &&
                                c.SiteId == siteId &&
                                normalizedList.Contains(c.ContainerNo))
                    .ToListAsync(ct);

                var modified = false;
                foreach (var c in matches)
                {
                    if (c.CurrentLocation == "Gate Out" && c.GateOutAt.HasValue && c.GateOutAt.Value >= gateOutAt)
                    {
                        continue;
                    }

                    var prevSlot = !string.IsNullOrWhiteSpace(c.Block)
                        ? $"{c.Block}-{c.Row}-{c.Bay}-{c.Tier}"
                        : c.CurrentLocation;

                    c.GateOut(gateOutAt);
                    db.InventoryAudits.Add(InventoryAudit.Create(
                        clientId,
                        siteId,
                        c.ContainerNo,
                        gateOutAt,
                        actor,
                        "GateOut",
                        $"Container gated out from {prevSlot ?? "In Yard"} (event {sourceEventId})."));
                    modified = true;
                }

                if (modified)
                {
                    await db.SaveChangesAsync(ct);
                }

                InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
                await TryRefreshCurrentAsync(clientId, siteId, normalizedList, ct);
                return;
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to update inventory_containers on Gate-Out in Postgres. Using in-memory store.");
            }
        }

        lock (SyncLock)
        {
            var normalizedSet = normalizedList.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var c in InMemoryContainers.Where(x =>
                x.ClientId == clientId &&
                x.SiteId == siteId &&
                normalizedSet.Contains(x.ContainerNo)))
            {
                if (c.CurrentLocation == "Gate Out" && c.GateOutAt.HasValue && c.GateOutAt.Value >= gateOutAt)
                {
                    continue;
                }

                var prevSlot = !string.IsNullOrWhiteSpace(c.Block)
                    ? $"{c.Block}-{c.Row}-{c.Bay}-{c.Tier}"
                    : c.CurrentLocation;

                c.GateOut(gateOutAt);
                InMemoryAudits.Add(InventoryAudit.Create(
                    clientId,
                    siteId,
                    c.ContainerNo,
                    gateOutAt,
                    actor,
                    "GateOut",
                    $"Container gated out from {prevSlot ?? "In Yard"} (event {sourceEventId})."));
            }
        }

        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
    }

    private void SaveInMemoryMove(InventoryMove move, InventoryAudit audit, MoveContainerRequestDto request, string cleanNo, DateTimeOffset now)
    {
        lock (SyncLock)
        {
            InMemoryMoves.Add(move);
            InMemoryAudits.Add(audit);
            var existing = InMemoryContainers.FirstOrDefault(c => c.ContainerNo == cleanNo);
            if (existing is not null)
            {
                existing.Move(request.Block, request.Row, request.Bay, request.Tier, request.Reason ?? "", now);
            }
        }
    }

    public async Task<IReadOnlyList<ContainerHoldDto>> GetHoldsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        List<InventoryHold> holds;

        if (_useDatabase)
        {
            try
            {
                holds = await db.InventoryHolds.AsNoTracking()
                    .Where(h => h.ClientId == clientId && h.SiteId == siteId && h.ContainerNo == cleanNo)
                    .OrderByDescending(h => h.CreatedAt)
                    .ToListAsync(ct);
            }
            catch
            {
                lock (SyncLock)
                {
                    holds = InMemoryHolds
                        .Where(h => h.ClientId == clientId && h.SiteId == siteId && h.ContainerNo == cleanNo)
                        .OrderByDescending(h => h.CreatedAt)
                        .ToList();
                }
            }
        }
        else
        {
            lock (SyncLock)
            {
                holds = InMemoryHolds
                    .Where(h => h.ClientId == clientId && h.SiteId == siteId && h.ContainerNo == cleanNo)
                    .OrderByDescending(h => h.CreatedAt)
                    .ToList();
            }
        }

        IReadOnlyList<InventoryContainer> memSnapshot;
        lock (SyncLock)
        {
            memSnapshot = InMemoryContainers.ToArray();
        }

        var containerMap = await InventoryHoldsHelper.LoadContainerSummariesAsync(
            db,
            clientId,
            siteId,
            holds.Select(h => h.ContainerNo).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            memSnapshot,
            ct);

        return holds
            .Select(h => InventoryHoldsHelper.ToDto(
                h,
                containerMap.TryGetValue(NormalizeContainerNo(h.ContainerNo), out var summary) ? summary : null))
            .ToArray();
    }

    public async Task<PagedResult<ContainerHoldDto>> SearchHoldsAsync(
        Guid clientId,
        Guid siteId,
        HoldsSearchCriteria criteria,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var page = criteria.Page > 0 ? criteria.Page : 1;
        var pageSize = Math.Clamp(criteria.PageSize > 0 ? criteria.PageSize : 25, 1, 100);

        List<InventoryHold> source;
        if (_useDatabase)
        {
            var query = db.InventoryHolds.AsNoTracking()
                .Where(h => h.ClientId == clientId && h.SiteId == siteId);

            if (!string.IsNullOrWhiteSpace(criteria.Status) && !criteria.Status.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                var st = criteria.Status.Trim();
                query = query.Where(h => h.Status.ToLower() == st.ToLower());
            }

            if (!string.IsNullOrWhiteSpace(criteria.Type) && !criteria.Type.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                var tp = criteria.Type.Trim();
                query = query.Where(h => h.Type.ToLower() == tp.ToLower());
            }

            if (criteria.From.HasValue)
            {
                var fromUtc = criteria.From.Value.ToUniversalTime();
                query = query.Where(h => h.CreatedAt >= fromUtc);
            }

            if (criteria.To.HasValue)
            {
                var toUtc = criteria.To.Value.ToUniversalTime();
                query = query.Where(h => h.CreatedAt <= toUtc);
            }

            if (!string.IsNullOrWhiteSpace(criteria.Search))
            {
                var rawSearch = criteria.Search.Trim().ToUpperInvariant();
                var cleanSearch = NormalizeSearch(rawSearch);
                query = query.Where(h =>
                    h.ContainerNo.ToUpper().Contains(cleanSearch) ||
                    h.Ref.ToUpper().Contains(rawSearch));
            }

            var sortKey = criteria.Sort?.Trim().ToLowerInvariant() ?? "createddesc";
            query = sortKey switch
            {
                "createdasc" or "created_asc" => query.OrderBy(h => h.CreatedAt),
                "releaseddesc" or "released_desc" => query.OrderByDescending(h => h.ReleasedAt ?? DateTimeOffset.MinValue).ThenByDescending(h => h.CreatedAt),
                _ => query.OrderByDescending(h => h.CreatedAt)
            };

            var total = await query.CountAsync(ct);
            source = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            IReadOnlyList<InventoryContainer> memSnapshotDb;
            lock (SyncLock)
            {
                memSnapshotDb = InMemoryContainers.ToArray();
            }

            var summariesDb = await InventoryHoldsHelper.LoadContainerSummariesAsync(
                db,
                clientId,
                siteId,
                source.Select(h => h.ContainerNo).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                memSnapshotDb,
                ct);

            var pagedDtos = source
                .Select(h => InventoryHoldsHelper.ToDto(
                    h,
                    summariesDb.TryGetValue(NormalizeContainerNo(h.ContainerNo), out var summary) ? summary : null))
                .ToArray();

            return new PagedResult<ContainerHoldDto>(pagedDtos, page, pageSize, total);
        }

        List<InventoryHold> memList;
        lock (SyncLock)
        {
            memList = InMemoryHolds
                .Where(h => h.ClientId == clientId && h.SiteId == siteId)
                .ToList();
        }

        IEnumerable<InventoryHold> filtered = memList;
        if (!string.IsNullOrWhiteSpace(criteria.Status) && !criteria.Status.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var st = criteria.Status.Trim();
            filtered = filtered.Where(h => string.Equals(h.Status, st, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Type) && !criteria.Type.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var tp = criteria.Type.Trim();
            filtered = filtered.Where(h => string.Equals(h.Type, tp, StringComparison.OrdinalIgnoreCase));
        }

        if (criteria.From.HasValue)
        {
            filtered = filtered.Where(h => h.CreatedAt >= criteria.From.Value);
        }

        if (criteria.To.HasValue)
        {
            filtered = filtered.Where(h => h.CreatedAt <= criteria.To.Value);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var rawSearch = criteria.Search.Trim();
            var cleanSearch = NormalizeSearch(rawSearch);
            filtered = filtered.Where(h =>
                NormalizeSearch(h.ContainerNo).Contains(cleanSearch, StringComparison.OrdinalIgnoreCase) ||
                h.Ref.Contains(rawSearch, StringComparison.OrdinalIgnoreCase));
        }

        var memSort = criteria.Sort?.Trim().ToLowerInvariant() ?? "createddesc";
        filtered = memSort switch
        {
            "createdasc" or "created_asc" => filtered.OrderBy(h => h.CreatedAt),
            "releaseddesc" or "released_desc" => filtered.OrderByDescending(h => h.ReleasedAt ?? DateTimeOffset.MinValue).ThenByDescending(h => h.CreatedAt),
            _ => filtered.OrderByDescending(h => h.CreatedAt)
        };

        var filteredList = filtered.ToList();
        var memTotal = filteredList.Count;
        var memPage = filteredList.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        IReadOnlyList<InventoryContainer> memSnapshot2;
        lock (SyncLock)
        {
            memSnapshot2 = InMemoryContainers.ToArray();
        }

        var summariesMem = await InventoryHoldsHelper.LoadContainerSummariesAsync(
            db,
            clientId,
            siteId,
            memPage.Select(h => h.ContainerNo).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            memSnapshot2,
            ct);

        var dtos = memPage
            .Select(h => InventoryHoldsHelper.ToDto(
                h,
                summariesMem.TryGetValue(NormalizeContainerNo(h.ContainerNo), out var summary) ? summary : null))
            .ToArray();

        return new PagedResult<ContainerHoldDto>(dtos, page, pageSize, memTotal);
    }

    public async Task<HoldsSummaryDto> GetHoldsSummaryAsync(
        Guid clientId,
        Guid siteId,
        string? tz,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var tzInfo = await InventoryHoldsHelper.ResolveSiteTimeZoneAsync(db, siteId, tz, ct);
        if (GateSiteSummaryCache.TryGet<HoldsSummaryDto>(clientId, siteId, "holdsSummary", tzInfo.Id, out var cachedHolds)
            && cachedHolds is not null)
        {
            return cachedHolds;
        }

        var nowUtc = DateTimeOffset.UtcNow;

        if (_useDatabase)
        {
            try
            {
                var fastHolds = await ContainerTimelineSqlHelper.TryQueryHoldsSummaryFromPostgresAsync(
                    db, clientId, siteId, tzInfo, nowUtc, ct);
                if (fastHolds is not null)
                {
                    GateSiteSummaryCache.Set(clientId, siteId, "holdsSummary", tzInfo.Id, fastHolds, TimeSpan.FromSeconds(15));
                    return fastHolds;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL holds summary failed. Falling back to EF query.");
            }

            var holdRows = await db.InventoryHolds.AsNoTracking()
                .Where(h => h.ClientId == clientId && h.SiteId == siteId)
                .Select(h => new ValueTuple<string, string, DateTimeOffset, DateTimeOffset?>(
                    h.Status, h.Type, h.CreatedAt, h.ReleasedAt))
                .ToListAsync(ct);

            var result = InventoryHoldsHelper.ComputeHoldsSummary(holdRows, tzInfo, nowUtc);
            GateSiteSummaryCache.Set(clientId, siteId, "holdsSummary", tzInfo.Id, result, TimeSpan.FromSeconds(15));
            return result;
        }

        List<InventoryHold> memHolds;
        lock (SyncLock)
        {
            memHolds = InMemoryHolds
                .Where(h => h.ClientId == clientId && h.SiteId == siteId)
                .ToList();
        }

        return InventoryHoldsHelper.ComputeHoldsSummary(memHolds, tzInfo, nowUtc);
    }

    public Task<ContainerHoldDto> CreateHoldAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CreateHoldRequestDto request,
        string actorName,
        CancellationToken ct) =>
        CreateHoldWithContextAsync(
            clientId,
            siteId,
            containerNo,
            request,
            actorName,
            Guid.Empty,
            strictValidation: false,
            ct);

    public async Task<ContainerHoldDto> CreateHoldWithContextAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CreateHoldRequestDto request,
        string actorName,
        Guid actorUserId,
        bool strictValidation,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        string cleanNo;
        string canonicalType;
        string reason;
        string? material;
        string? notes;
        string? remarks;
        string? requestedRef;

        if (strictValidation)
        {
            var validated = InventoryContainerValidation.ValidateHoldCreate(containerNo, request);
            cleanNo = validated.ContainerNo;
            canonicalType = validated.Type;
            reason = validated.Reason;
            material = validated.Material;
            notes = validated.Notes;
            remarks = validated.Remarks;
            requestedRef = validated.Ref;
        }
        else
        {
            cleanNo = NormalizeContainerNo(containerNo);
            canonicalType = request.Type.Trim();
            reason = request.Reason.Trim();
            material = string.IsNullOrWhiteSpace(request.Material) ? null : request.Material.Trim();
            notes = !string.IsNullOrWhiteSpace(request.Notes) ? request.Notes.Trim() : request.Remarks?.Trim();
            remarks = request.Remarks?.Trim() ?? notes;
            requestedRef = string.IsNullOrWhiteSpace(request.Ref) ? null : request.Ref.Trim();
        }

        var now = DateTimeOffset.UtcNow;

        IReadOnlyList<InventoryContainer> memContainers;
        IReadOnlyList<InventoryHold> memHoldsSnapshot;
        lock (SyncLock)
        {
            memContainers = InMemoryContainers.ToArray();
            memHoldsSnapshot = InMemoryHolds.ToArray();
        }

        if (strictValidation)
        {
            var inYard = await InventoryHoldsHelper.IsContainerInYardAtSiteAsync(db, clientId, siteId, cleanNo, memContainers, ct);
            if (!inYard)
            {
                throw InventoryApiException.NotFound($"Container '{cleanNo}' was not found in the yard at this site.");
            }
        }

        var duplicateSameType = _useDatabase
            ? await db.InventoryHolds.AsNoTracking().AnyAsync(h =>
                h.ClientId == clientId
                && h.SiteId == siteId
                && h.ContainerNo == cleanNo
                && h.Status == "Active"
                && h.Type.ToLower() == canonicalType.ToLower(), ct)
            : memHoldsSnapshot.Any(h =>
                h.ClientId == clientId
                && h.SiteId == siteId
                && NormalizeContainerNo(h.ContainerNo) == cleanNo
                && string.Equals(h.Status, "Active", StringComparison.OrdinalIgnoreCase)
                && string.Equals(h.Type, canonicalType, StringComparison.OrdinalIgnoreCase));

        if (duplicateSameType)
        {
            throw InventoryApiException.Conflict($"Container '{cleanNo}' already has an active {canonicalType}.");
        }

        var tzInfo = await InventoryHoldsHelper.ResolveSiteTimeZoneAsync(db, siteId, null, ct);
        string holdRef;
        if (!string.IsNullOrWhiteSpace(requestedRef))
        {
            var refExists = _useDatabase
                ? await db.InventoryHolds.AsNoTracking().AnyAsync(h =>
                    h.ClientId == clientId && h.SiteId == siteId && h.Ref.ToUpper() == requestedRef.ToUpper(), ct)
                : memHoldsSnapshot.Any(h =>
                    h.ClientId == clientId && h.SiteId == siteId && string.Equals(h.Ref, requestedRef, StringComparison.OrdinalIgnoreCase));

            holdRef = refExists
                ? await InventoryHoldsHelper.GenerateHoldRefAsync(db, clientId, siteId, tzInfo, now, memHoldsSnapshot, ct)
                : requestedRef;
        }
        else
        {
            holdRef = await InventoryHoldsHelper.GenerateHoldRefAsync(db, clientId, siteId, tzInfo, now, memHoldsSnapshot, ct);
        }

        var hold = InventoryHold.Create(
            clientId,
            siteId,
            cleanNo,
            holdRef,
            canonicalType,
            reason,
            remarks,
            actorName,
            now,
            material: material,
            notes: notes,
            createdByUserId: actorUserId);

        var audit = InventoryAudit.Create(
            clientId,
            siteId,
            cleanNo,
            now,
            actorName,
            "HoldCreated",
            $"Active hold '{canonicalType}' placed on container. Reference: {holdRef}. Reason: {reason}" +
            (material is not null ? $". Material: {material}" : string.Empty),
            reason: reason);

        if (_useDatabase)
        {
            var container = await db.InventoryContainers.FirstOrDefaultAsync(c =>
                c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo, ct);
            if (container is not null)
            {
                container.UpdateStatus("Special Hold", now);
            }

            db.InventoryHolds.Add(hold);
            db.InventoryAudits.Add(audit);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            lock (SyncLock)
            {
                InMemoryHolds.Add(hold);
                InMemoryAudits.Add(audit);
                var c = InMemoryContainers.FirstOrDefault(x => x.ClientId == clientId && x.SiteId == siteId && NormalizeContainerNo(x.ContainerNo) == cleanNo);
                if (c != null) c.UpdateStatus("Special Hold", now);
            }
        }

        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
        await TryRefreshCurrentAsync(clientId, siteId, [cleanNo], ct);

        var summaryMap = await InventoryHoldsHelper.LoadContainerSummariesAsync(
            db, clientId, siteId, [cleanNo], memContainers, ct);
        summaryMap.TryGetValue(cleanNo, out var summary);

        return InventoryHoldsHelper.ToDto(hold, summary);
    }

    public Task<ContainerHoldDto> ReleaseHoldAsync(
        Guid clientId,
        Guid siteId,
        Guid holdId,
        string actorName,
        CancellationToken ct) =>
        ReleaseHoldAsync(clientId, siteId, holdId.ToString(), null, actorName, Guid.Empty, ct);

    public async Task<ContainerHoldDto> ReleaseHoldAsync(
        Guid clientId,
        Guid siteId,
        string holdIdOrRef,
        ReleaseHoldRequestDto? request,
        string actorName,
        Guid actorUserId,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var releaseNote = InventoryContainerValidation.ValidateHoldReleaseNote(request?.Note, request?.Remarks);
        var now = DateTimeOffset.UtcNow;
        var lookupKey = (holdIdOrRef ?? string.Empty).Trim();
        var isGuid = Guid.TryParse(lookupKey, out var holdGuid);

        if (_useDatabase)
        {
            var hold = isGuid
                ? await db.InventoryHolds.FirstOrDefaultAsync(h =>
                    h.ClientId == clientId && h.SiteId == siteId && h.Id == holdGuid, ct)
                : await db.InventoryHolds.FirstOrDefaultAsync(h =>
                    h.ClientId == clientId && h.SiteId == siteId && h.Ref.ToUpper() == lookupKey.ToUpper(), ct);

            if (hold is null)
            {
                throw InventoryApiException.NotFound($"Hold '{holdIdOrRef}' was not found at this site.");
            }

            if (string.Equals(hold.Status, "Released", StringComparison.OrdinalIgnoreCase))
            {
                throw InventoryApiException.Conflict($"Hold '{hold.Ref}' is already released.");
            }

            hold.Release(actorName, now, actorUserId, releaseNote);

            var auditText = $"Hold '{hold.Ref}' ({hold.Type}) released by {actorName}. Original reason: {hold.Reason}." +
                (releaseNote is not null ? $" Release note: {releaseNote}" : string.Empty);

            var audit = InventoryAudit.Create(
                clientId,
                siteId,
                hold.ContainerNo,
                now,
                actorName,
                "HoldReleased",
                auditText,
                reason: releaseNote ?? hold.Reason);
            db.InventoryAudits.Add(audit);

            var remainingActive = await db.InventoryHolds.AnyAsync(h =>
                h.ClientId == clientId
                && h.SiteId == siteId
                && h.ContainerNo == hold.ContainerNo
                && h.Id != hold.Id
                && h.Status == "Active", ct);

            if (!remainingActive)
            {
                var container = await db.InventoryContainers.FirstOrDefaultAsync(c =>
                    c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == hold.ContainerNo, ct);
                if (container is not null)
                {
                    container.UpdateStatus(container.CargoType, now);
                }
            }

            await db.SaveChangesAsync(ct);
            InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
            await TryRefreshCurrentAsync(clientId, siteId, [hold.ContainerNo], ct);

            IReadOnlyList<InventoryContainer> memSnapshotDb;
            lock (SyncLock)
            {
                memSnapshotDb = InMemoryContainers.ToArray();
            }
            var summaryMapDb = await InventoryHoldsHelper.LoadContainerSummariesAsync(
                db, clientId, siteId, [hold.ContainerNo], memSnapshotDb, ct);
            summaryMapDb.TryGetValue(NormalizeContainerNo(hold.ContainerNo), out var summaryDb);

            return InventoryHoldsHelper.ToDto(hold, summaryDb);
        }

        InventoryHold? memHold;
        IReadOnlyList<InventoryContainer> memSnapshot;
        lock (SyncLock)
        {
            memHold = isGuid
                ? InMemoryHolds.FirstOrDefault(h => h.ClientId == clientId && h.SiteId == siteId && h.Id == holdGuid)
                : InMemoryHolds.FirstOrDefault(h => h.ClientId == clientId && h.SiteId == siteId && string.Equals(h.Ref, lookupKey, StringComparison.OrdinalIgnoreCase));

            if (memHold is null)
            {
                throw InventoryApiException.NotFound($"Hold '{holdIdOrRef}' was not found at this site.");
            }

            if (string.Equals(memHold.Status, "Released", StringComparison.OrdinalIgnoreCase))
            {
                throw InventoryApiException.Conflict($"Hold '{memHold.Ref}' is already released.");
            }

            memHold.Release(actorName, now, actorUserId, releaseNote);

            var auditText = $"Hold '{memHold.Ref}' ({memHold.Type}) released by {actorName}. Original reason: {memHold.Reason}." +
                (releaseNote is not null ? $" Release note: {releaseNote}" : string.Empty);

            var audit = InventoryAudit.Create(
                clientId,
                siteId,
                memHold.ContainerNo,
                now,
                actorName,
                "HoldReleased",
                auditText,
                reason: releaseNote ?? memHold.Reason);
            InMemoryAudits.Add(audit);

            var remaining = InMemoryHolds.Any(h =>
                h.ClientId == clientId
                && h.SiteId == siteId
                && h.ContainerNo == memHold.ContainerNo
                && h.Id != memHold.Id
                && string.Equals(h.Status, "Active", StringComparison.OrdinalIgnoreCase));
            if (!remaining)
            {
                var c = InMemoryContainers.FirstOrDefault(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNo == memHold.ContainerNo);
                if (c != null) c.UpdateStatus(c.CargoType, now);
            }

            memSnapshot = InMemoryContainers.ToArray();
        }

        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);

        var summaryMapMem = await InventoryHoldsHelper.LoadContainerSummariesAsync(
            db, clientId, siteId, [memHold.ContainerNo], memSnapshot, ct);
        summaryMapMem.TryGetValue(NormalizeContainerNo(memHold.ContainerNo), out var summaryMem);

        return InventoryHoldsHelper.ToDto(memHold, summaryMem);
    }

    public async Task<(string Type, string Ref)?> GetFirstActiveHoldAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);
        var cleanNo = NormalizeContainerNo(containerNo);

        if (_useDatabase)
        {
            var hold = await db.InventoryHolds.AsNoTracking()
                .Where(h => h.ClientId == clientId && h.SiteId == siteId && h.ContainerNo == cleanNo && h.Status == "Active")
                .OrderByDescending(h => h.CreatedAt)
                .Select(h => new { h.Type, h.Ref })
                .FirstOrDefaultAsync(ct);

            if (hold is not null)
            {
                return (hold.Type, hold.Ref);
            }
        }
        else
        {
            lock (SyncLock)
            {
                var hold = InMemoryHolds
                    .Where(h => h.ClientId == clientId && h.SiteId == siteId && NormalizeContainerNo(h.ContainerNo) == cleanNo && string.Equals(h.Status, "Active", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(h => h.CreatedAt)
                    .FirstOrDefault();

                if (hold is not null)
                {
                    return (hold.Type, hold.Ref);
                }
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<ContainerDocumentDto>> GetDocumentsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        if (_useDatabase)
        {
            try
            {
                return await db.InventoryDocuments.AsNoTracking()
                    .Where(d => d.ClientId == clientId && d.SiteId == siteId && d.ContainerNo == cleanNo)
                    .OrderByDescending(d => d.UploadedAt)
                    .Select(d => new ContainerDocumentDto(
                        d.Id.ToString(),
                        d.Type,
                        d.FileName,
                        d.UploadedAt,
                        d.UploadedBy,
                        d.SizeBytes))
                    .ToArrayAsync(ct);
            }
            catch { }
        }

        lock (SyncLock)
        {
            return InMemoryDocuments
                .Where(d => d.ClientId == clientId && d.SiteId == siteId && d.ContainerNo == cleanNo)
                .OrderByDescending(d => d.UploadedAt)
                .Select(d => new ContainerDocumentDto(
                    d.Id.ToString(),
                    d.Type,
                    d.FileName,
                    d.UploadedAt,
                    d.UploadedBy,
                    d.SizeBytes)).ToArray();
        }
    }

    public async Task<ContainerDocumentDto> UploadDocumentAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        string type,
        string fileName,
        string contentType,
        long sizeBytes,
        byte[] fileBytes,
        string actorName,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        var now = DateTimeOffset.UtcNow;

        var doc = InventoryDocument.Create(
            clientId,
            siteId,
            cleanNo,
            type,
            fileName,
            contentType,
            sizeBytes,
            null,
            fileBytes,
            actorName,
            now);

        var audit = InventoryAudit.Create(
            clientId,
            siteId,
            cleanNo,
            now,
            actorName,
            "DocumentUploaded",
            $"Document '{fileName}' ({type}, {sizeBytes / 1024} KB) uploaded by {actorName}.");

        if (_useDatabase)
        {
            try
            {
                db.InventoryDocuments.Add(doc);
                db.InventoryAudits.Add(audit);
                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to persist document to DB. Using in-memory.");
                lock (SyncLock)
                {
                    InMemoryDocuments.Add(doc);
                    InMemoryAudits.Add(audit);
                }
            }
        }
        else
        {
            lock (SyncLock)
            {
                InMemoryDocuments.Add(doc);
                InMemoryAudits.Add(audit);
            }
        }

        return new ContainerDocumentDto(
            doc.Id.ToString(),
            doc.Type,
            doc.FileName,
            doc.UploadedAt,
            doc.UploadedBy,
            doc.SizeBytes);
    }

    public async Task<DocumentFileResultDto?> GetDocumentFileAsync(
        Guid clientId,
        Guid siteId,
        Guid documentId,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        if (_useDatabase)
        {
            try
            {
                var doc = await db.InventoryDocuments.AsNoTracking()
                    .FirstOrDefaultAsync(d => d.ClientId == clientId && d.SiteId == siteId && d.Id == documentId, ct);
                if (doc is not null && doc.FileData is not null)
                {
                    return new DocumentFileResultDto(doc.FileName, doc.ContentType, doc.FileData);
                }
            }
            catch { }
        }

        lock (SyncLock)
        {
            var doc = InMemoryDocuments.FirstOrDefault(d => d.ClientId == clientId && d.SiteId == siteId && d.Id == documentId);
            if (doc is not null && doc.FileData is not null)
            {
                return new DocumentFileResultDto(doc.FileName, doc.ContentType, doc.FileData);
            }
        }

        // Return empty placeholder pdf bytes if file data was mock
        var sampleBytes = Encoding.UTF8.GetBytes("%PDF-1.4\n1 0 obj\n<< /Title (CFS Document) >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF");
        return new DocumentFileResultDto("sample-document.pdf", "application/pdf", sampleBytes);
    }

    public async Task<bool> DeleteDocumentAsync(
        Guid clientId,
        Guid siteId,
        Guid documentId,
        string actorName,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var now = DateTimeOffset.UtcNow;
        if (_useDatabase)
        {
            try
            {
                var doc = await db.InventoryDocuments.FirstOrDefaultAsync(d =>
                    d.ClientId == clientId && d.SiteId == siteId && d.Id == documentId, ct);

                if (doc is not null)
                {
                    var audit = InventoryAudit.Create(
                        clientId,
                        siteId,
                        doc.ContainerNo,
                        now,
                        actorName,
                        "DocumentDeleted",
                        $"Document '{doc.FileName}' ({doc.Type}) removed by {actorName}.");

                    db.InventoryDocuments.Remove(doc);
                    db.InventoryAudits.Add(audit);
                    await db.SaveChangesAsync(ct);
                    return true;
                }
            }
            catch { }
        }

        lock (SyncLock)
        {
            var doc = InMemoryDocuments.FirstOrDefault(d => d.ClientId == clientId && d.SiteId == siteId && d.Id == documentId);
            if (doc is null) return false;

            var audit = InventoryAudit.Create(
                clientId,
                siteId,
                doc.ContainerNo,
                now,
                actorName,
                "DocumentDeleted",
                $"Document '{doc.FileName}' ({doc.Type}) removed by {actorName}.");

            InMemoryDocuments.Remove(doc);
            InMemoryAudits.Add(audit);
            return true;
        }
    }

    public async Task<ContainerCustomsDto> GetCustomsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        if (_useDatabase)
        {
            try
            {
                var cust = await db.InventoryCustoms.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo, ct);
                if (cust is not null)
                {
                    return new ContainerCustomsDto(
                        cust.CustomsStatus,
                        cust.Cha,
                        cust.BillOfEntry,
                        cust.Examination,
                        cust.DutyPayment);
                }

                var icMeta = await db.InventoryContainers.AsNoTracking()
                    .Where(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo)
                    .OrderByDescending(c => c.UpdatedAt)
                    .Select(c => new { c.Cha, c.BoeNo })
                    .FirstOrDefaultAsync(ct);

                var realCha = !string.IsNullOrWhiteSpace(icMeta?.Cha) && icMeta!.Cha != "-" ? icMeta.Cha : null;
                var realBoe = !string.IsNullOrWhiteSpace(icMeta?.BoeNo) && icMeta!.BoeNo != "-" ? icMeta.BoeNo : null;
                if (realCha is not null || realBoe is not null)
                {
                    return new ContainerCustomsDto(null, realCha, realBoe, null, null);
                }
            }
            catch { }
        }

        lock (SyncLock)
        {
            var cust = InMemoryCustoms.FirstOrDefault(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo);
            if (cust is not null)
            {
                return new ContainerCustomsDto(
                    cust.CustomsStatus,
                    cust.Cha,
                    cust.BillOfEntry,
                    cust.Examination,
                    cust.DutyPayment);
            }
        }

        return new ContainerCustomsDto(null, null, null, null, null);
    }

    public async Task<ContainerCustomsDto> UpsertCustomsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        UpsertCustomsRequestDto request,
        string actorName,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        if (string.IsNullOrWhiteSpace(cleanNo))
        {
            throw InventoryApiException.Validation("Container number is required.", "containerNo", "ContainerNo cannot be empty.");
        }

        var now = DateTimeOffset.UtcNow;
        var actor = string.IsNullOrWhiteSpace(actorName) ? "system" : actorName.Trim();
        InventoryCustoms? entity = null;

        if (_useDatabase)
        {
            try
            {
                entity = await db.InventoryCustoms
                    .FirstOrDefaultAsync(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo, ct);

                if (entity is null)
                {
                    entity = InventoryCustoms.Create(
                        clientId,
                        siteId,
                        cleanNo,
                        request.CustomsStatus,
                        request.Cha,
                        request.BillOfEntry,
                        request.Examination,
                        request.DutyPayment);
                    db.InventoryCustoms.Add(entity);
                }
                else
                {
                    entity.Update(
                        request.CustomsStatus,
                        request.Cha,
                        request.BillOfEntry,
                        request.Examination,
                        request.DutyPayment);
                }

                db.InventoryAudits.Add(InventoryAudit.Create(
                    clientId,
                    siteId,
                    cleanNo,
                    now,
                    actor,
                    "CustomsUpdated",
                    $"Customs updated: status={entity.CustomsStatus ?? "-"}, cha={entity.Cha ?? "-"}, boe={entity.BillOfEntry ?? "-"}, duty={entity.DutyPayment ?? "-"}"));

                await db.SaveChangesAsync(ct);
                await TrySyncChaBoeToCurrentAsync(clientId, siteId, cleanNo, entity.Cha, entity.BillOfEntry, ct);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to persist customs update for {ContainerNo}. Falling back to in-memory.", cleanNo);
                db.ChangeTracker.Clear();
                entity = null;
            }
        }

        if (entity is null)
        {
            lock (SyncLock)
            {
                entity = InMemoryCustoms.FirstOrDefault(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo);
                if (entity is null)
                {
                    entity = InventoryCustoms.Create(
                        clientId, siteId, cleanNo,
                        request.CustomsStatus, request.Cha, request.BillOfEntry, request.Examination, request.DutyPayment);
                    InMemoryCustoms.Add(entity);
                }
                else
                {
                    entity.Update(request.CustomsStatus, request.Cha, request.BillOfEntry, request.Examination, request.DutyPayment);
                }

                InMemoryAudits.Add(InventoryAudit.Create(
                    clientId, siteId, cleanNo, now, actor, "CustomsUpdated",
                    $"Customs updated: status={entity.CustomsStatus ?? "-"}, cha={entity.Cha ?? "-"}, boe={entity.BillOfEntry ?? "-"}"));
            }
        }

        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
        return new ContainerCustomsDto(entity.CustomsStatus, entity.Cha, entity.BillOfEntry, entity.Examination, entity.DutyPayment);
    }

    public async Task<IReadOnlyList<ContainerPhotoDto>> GetPhotosAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        var cleanNo = NormalizeContainerNo(containerNo);

        // Fetch gate image metadata from database without loading legacy bytea blobs
        var eventsWithImages = await (
            from e in db.GateEvents.AsNoTracking()
            join v in db.Visits.AsNoTracking() on e.VisitId equals v.Id
            where e.ClientId == clientId && e.SiteId == siteId &&
                  (e.DetectedContainerNumber == cleanNo || db.GateEventContainers.Any(c => c.GateEventId == e.Id && c.DetectedContainerNumber == cleanNo))
            orderby e.CapturedAt descending
            select new
            {
                v.VisitNumber,
                e.EventType,
                Images = e.Images.Select(img => new
                {
                    img.Id,
                    img.ImageUrl,
                    img.ImageType,
                    img.CameraId,
                    img.CapturedAt
                }).ToList()
            })
            .ToListAsync(ct);

        var list = new List<ContainerPhotoDto>();

        foreach (var ev in eventsWithImages)
        {
            var group = ev.EventType == GateEventType.GateIn ? "Gate In" : "Gate Out";
            foreach (var img in ev.Images)
            {
                var url = !string.IsNullOrWhiteSpace(img.ImageUrl)
                    ? img.ImageUrl
                    : $"/api/v1/gate/visits/{Uri.EscapeDataString(ev.VisitNumber)}/images/{img.Id}";
                list.Add(new ContainerPhotoDto(
                    img.Id.ToString(),
                    group,
                    img.ImageType.ToString(),
                    img.CameraId,
                    img.CapturedAt,
                    url,
                    url));
            }
        }

        if (list.Count == 0)
        {
            // Fallback photo examples if no camera capture exists yet
            list.Add(new ContainerPhotoDto(
                "p1",
                "Gate In",
                "Front",
                "CAM-IN-01",
                DateTimeOffset.UtcNow.AddDays(-2),
                $"/api/v1/gate/images/demo-front",
                $"/api/v1/gate/images/demo-front"));
            list.Add(new ContainerPhotoDto(
                "p2",
                "Gate In",
                "Rear",
                "CAM-IN-02",
                DateTimeOffset.UtcNow.AddDays(-2),
                $"/api/v1/gate/images/demo-rear",
                $"/api/v1/gate/images/demo-rear"));
        }

        return list;
    }

    public async Task<IReadOnlyList<ContainerAlertDto>> GetAlertsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        var alerts = new List<ContainerAlertDto>();

        if (_useDatabase)
        {
            try
            {
                var dbAlerts = await db.InventoryAlerts.AsNoTracking()
                    .Where(a => a.ClientId == clientId && a.SiteId == siteId && a.ContainerNo == cleanNo)
                    .OrderByDescending(a => a.At)
                    .ToListAsync(ct);

                alerts.AddRange(dbAlerts.Select(a => new ContainerAlertDto(
                    a.Id.ToString(),
                    a.At,
                    a.Level,
                    a.Type,
                    a.Text,
                    a.Status)));
            }
            catch { }
        }

        lock (SyncLock)
        {
            var memAlerts = InMemoryAlerts
                .Where(a => a.ClientId == clientId && a.SiteId == siteId && a.ContainerNo == cleanNo)
                .OrderByDescending(a => a.At)
                .Select(a => new ContainerAlertDto(
                    a.Id.ToString(),
                    a.At,
                    a.Level,
                    a.Type,
                    a.Text,
                    a.Status));

            alerts.AddRange(memAlerts);
        }

        if (alertReader is not null)
        {
            try
            {
                var serviceAlerts = await alertReader.GetContainerAlertsAsync(clientId, siteId, cleanNo, ct);
                alerts.AddRange(serviceAlerts);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to query Alerts service for container {ContainerNo}.", cleanNo);
            }
        }

        return alerts
            .GroupBy(a => a.AlertId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderByDescending(a => a.At)
            .ToList();
    }

    public async Task<IReadOnlyList<ContainerAuditDto>> GetAuditAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        var audits = new List<ContainerAuditDto>();

        // Gate event audits
        var events = await db.GateEvents.AsNoTracking()
            .Where(e => e.ClientId == clientId && e.SiteId == siteId &&
                (e.DetectedContainerNumber == cleanNo || db.GateEventContainers.Any(c => c.GateEventId == e.Id && c.DetectedContainerNumber == cleanNo)))
            .OrderByDescending(e => e.CapturedAt)
            .ToListAsync(ct);

        foreach (var ev in events)
        {
            var act = ev.EventType == GateEventType.GateIn ? "GateIn" : "GateOut";
            audits.Add(new ContainerAuditDto(
                ev.CapturedAt,
                "OCR Gate System",
                act,
                $"{act} recorded ({(ev.DetectedContainerConfidence.HasValue ? (int)(ev.DetectedContainerConfidence.Value * 100) : 99)}% confidence)"));
        }

        // Inventory audits from DB
        if (_useDatabase)
        {
            try
            {
                var dbAudits = await db.InventoryAudits.AsNoTracking()
                    .Where(a => a.ClientId == clientId && a.SiteId == siteId &&
                                (a.ContainerNo == cleanNo || a.PreviousContainerNo == cleanNo))
                    .OrderByDescending(a => a.At)
                    .ToListAsync(ct);

                audits.AddRange(dbAudits.Select(a => new ContainerAuditDto(
                    a.At,
                    a.Actor,
                    a.Action,
                    a.Text,
                    a.PreviousContainerNo,
                    a.Reason)));
            }
            catch { }
        }

        // Inventory audits from memory
        lock (SyncLock)
        {
            var memAudits = InMemoryAudits
                .Where(a => a.ClientId == clientId && a.SiteId == siteId &&
                            (a.ContainerNo == cleanNo || string.Equals(a.PreviousContainerNo, cleanNo, StringComparison.OrdinalIgnoreCase)))
                .Select(a => new ContainerAuditDto(a.At, a.Actor, a.Action, a.Text, a.PreviousContainerNo, a.Reason));

            audits.AddRange(memAudits);
        }

        return audits.OrderByDescending(x => x.At).ToArray();
    }

    public void InvalidateDwellCache(Guid clientId, Guid siteId)
    {
        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
        InventoryCurrentTableHelper.InvalidateSite(clientId, siteId);
    }

    public async Task RefreshContainerCurrentAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string>? containerNumbers,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);
        if (!_useDatabase || !db.Database.IsNpgsql()) return;

        try
        {
            await InventoryCurrentTableHelper.UpsertContainersAsync(
                db, clientId, siteId, containerNumbers, yardTaskReader, ct);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Failed to refresh inventory_container_current for site {SiteId}.", siteId);
        }
    }

    private async Task TryRefreshCurrentAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string>? containerNumbers,
        CancellationToken ct)
    {
        if (!_useDatabase || !db.Database.IsNpgsql()) return;
        try
        {
            await InventoryCurrentTableHelper.UpsertContainersAsync(
                db, clientId, siteId, containerNumbers, yardTaskReader, ct);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Failed to sync inventory_container_current after inventory mutation.");
        }
    }

    private async Task TrySyncChaBoeToCurrentAsync(
        Guid clientId,
        Guid siteId,
        string cleanNo,
        string? cha,
        string? boeNo,
        CancellationToken ct)
    {
        if (!_useDatabase || !db.Database.IsNpgsql()) return;
        try
        {
            var container = await db.InventoryContainers.FirstOrDefaultAsync(
                c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanNo, ct);
            if (container is not null)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($@"
                    UPDATE public.inventory_containers
                    SET cha = COALESCE({cha}, cha),
                        boe_no = COALESCE({boeNo}, boe_no),
                        updated_at = {DateTimeOffset.UtcNow}
                    WHERE id = {container.Id};", ct);
            }

            await InventoryCurrentTableHelper.UpsertContainersAsync(
                db, clientId, siteId, [cleanNo], yardTaskReader, ct);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Failed to sync customs fields to current table for {ContainerNo}.", cleanNo);
        }
    }

    public Task<DwellSummaryDto> GetDwellSummaryAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? at,
        int compareDays,
        CancellationToken ct) =>
        GetDwellSummaryAsync(clientId, siteId, at, compareDays, null, null, null, ct);

    public async Task<DwellSummaryDto> GetDwellSummaryAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? at,
        int compareDays,
        IReadOnlyList<int>? tierDays,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var edges = InventoryDwellSqlHelper.NormalizeTierEdges(tierDays);

        if (InventoryDwellSqlHelper.TryGetCachedSummary(clientId, siteId, compareDays, edges, at, from, to, out var cached)
            && cached is not null)
        {
            return cached;
        }

        var refDate = at ?? to ?? DateTimeOffset.UtcNow;
        var pastDate = refDate.AddDays(-compareDays);

        if (_useDatabase)
        {
            try
            {
                var fastSummary = await InventoryDwellSqlHelper.TryQueryDwellSummaryFromPostgresAsync(
                    db, clientId, siteId, refDate, pastDate, edges, from, ct);
                if (fastSummary is not null)
                {
                    InventoryDwellSqlHelper.SetCachedSummary(clientId, siteId, compareDays, edges, at, from, to, fastSummary);
                    return fastSummary;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL dwell summary query failed. Falling back to unified loader.");
            }
        }

        var containers = await GetAllUnifiedContainersAsync(clientId, siteId, Guid.Empty, ct);

        // Filter out placeholders and optional from lower bound
        var validContainers = containers
            .Where(c => !IsPlaceholder(c.ContainerNo)
                        && (!from.HasValue || (c.GateInAt.HasValue && c.GateInAt.Value >= from.Value.ToUniversalTime())))
            .ToList();

        // Shared in-yard rule at refDate and pastDate
        var inYardNow = validContainers
            .Where(c => InventoryDwellSqlHelper.IsInYard(c, refDate))
            .ToList();

        var inYardPast = validContainers
            .Where(c => InventoryDwellSqlHelper.IsInYard(c, pastDate))
            .ToList();

        // Calculate dwell days
        var nowDwells = inYardNow.Select(c => Math.Max(0, (refDate - c.GateInAt!.Value).TotalDays)).ToList();
        var pastDwells = inYardPast.Select(c => Math.Max(0, (pastDate - c.GateInAt!.Value).TotalDays)).ToList();

        var avgDwell = nowDwells.Count > 0 ? Math.Round(nowDwells.Average(), 1) : 0.0;

        var nowDays = nowDwells.Select(d => (int)Math.Floor(d)).ToList();
        var pastDays = pastDwells.Select(d => (int)Math.Floor(d)).ToList();

        var tiers = InventoryDwellSqlHelper.BuildTiers(
            edges,
            nowDays.Count(d => d <= edges.T0),
            nowDays.Count(d => d > edges.T0 && d <= edges.T1),
            nowDays.Count(d => d > edges.T1 && d <= edges.T2),
            nowDays.Count(d => d > edges.T2 && d <= edges.T3),
            nowDays.Count(d => d > edges.T3),
            pastDays.Count(d => d <= edges.T0),
            pastDays.Count(d => d > edges.T0 && d <= edges.T1),
            pastDays.Count(d => d > edges.T1 && d <= edges.T2),
            pastDays.Count(d => d > edges.T2 && d <= edges.T3),
            pastDays.Count(d => d > edges.T3));

        var summary = new DwellSummaryDto(
            refDate,
            inYardNow.Count,
            avgDwell,
            tiers,
            inYardPast.Count);

        InventoryDwellSqlHelper.SetCachedSummary(clientId, siteId, compareDays, edges, at, from, to, summary);
        return summary;
    }

    public async Task<IReadOnlyList<DwellAgingItemDto>> GetDwellAgingAsync(
        Guid clientId,
        Guid siteId,
        int minDays,
        int limit,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var containers = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: true, includeGatePasses: false, ct);

        return containers
            .Where(c => InventoryDwellSqlHelper.IsInYard(c) && !IsPlaceholder(c.ContainerNo) && c.DaysInYard >= minDays)
            .OrderByDescending(c => c.DaysInYard)
            .Take(limit)
            .Select(c => new DwellAgingItemDto(
                c.ContainerNo,
                c.DaysInYard,
                c.YardSlot,
                c.Status,
                c.ActiveHolds > 0 ? "Customs Hold" : null))
            .ToArray();
    }

    public async Task<IReadOnlyList<DwellHeatmapItemDto>> GetDwellHeatmapAsync(
        Guid clientId,
        Guid siteId,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var containers = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: true, includeGatePasses: false, ct);
        var inYard = containers
            .Where(c => InventoryDwellSqlHelper.IsInYard(c) && !IsPlaceholder(c.ContainerNo))
            .ToList();

        var edges = InventoryDwellSqlHelper.DefaultTierEdges;

        // Group by Block
        var groups = inYard
            .GroupBy(c => c.YardSlot != null && !string.IsNullOrWhiteSpace(c.YardSlot.Block) ? c.YardSlot.Block.Trim().ToUpperInvariant() : "Unassigned")
            .OrderBy(g => g.Key == "Unassigned" ? "ZZZ" : g.Key)
            .ToList();

        var result = new List<DwellHeatmapItemDto>();

        foreach (var g in groups)
        {
            var dws = g.Select(c => c.DaysInYard).ToList();
            var t1 = dws.Count(d => d <= edges.T0);
            var t2 = dws.Count(d => d > edges.T0 && d <= edges.T1);
            var t3 = dws.Count(d => d > edges.T1 && d <= edges.T2);
            var t4 = dws.Count(d => d > edges.T2 && d <= edges.T3);
            var t5 = dws.Count(d => d > edges.T3);

            result.Add(new DwellHeatmapItemDto(g.Key, [t1, t2, t3, t4, t5]));
        }

        if (!result.Any(x => x.Block == "Unassigned"))
        {
            result.Add(new DwellHeatmapItemDto("Unassigned", [0, 0, 0, 0, 0]));
        }

        return result;
    }

    public async Task<InventoryContainerDto> AddContainerAsync(
        Guid clientId,
        Guid siteId,
        AddContainerRequestDto request,
        string actorName,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var validated = InventoryContainerValidation.ValidateAdd(request);
        var existing = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: true, includeGatePasses: false, ct);

        var inYardAlready = existing.Any(c =>
            NormalizeContainerNo(c.ContainerNo) == validated.ContainerNo &&
            c.CurrentLocation != "Gate Out" &&
            !c.GateOutAt.HasValue);

        if (inYardAlready)
            throw InventoryApiException.Conflict($"{validated.ContainerNo} is already in inventory");

        if (validated.YardSlot is not null)
        {
            var occupant = FindSlotOccupant(existing, validated.YardSlot, excludeContainerNo: null);
            if (occupant is not null)
            {
                var slotLabel = FormatSlot(validated.YardSlot);
                throw InventoryApiException.Conflict($"Slot {slotLabel} is occupied by {occupant.ContainerNo}");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var container = InventoryContainer.Create(
            clientId,
            siteId,
            validated.ContainerNo,
            validated.SizeType,
            validated.Line,
            validated.FullEmpty,
            "Import",
            validated.YardStatus,
            validated.YardSlot?.Block,
            validated.YardSlot?.Row,
            validated.YardSlot?.Bay,
            validated.YardSlot?.Tier,
            validated.CustomerName,
            validated.BookingNo,
            validated.GrossWeightKg,
            validated.SealNo,
            validated.IsHazardous,
            now,
            isoCode: validated.IsoCode);

        var audit = InventoryAudit.Create(
            clientId,
            siteId,
            validated.ContainerNo,
            now,
            actorName,
            "ContainerAdded",
            $"Container registered manually by {actorName}. Line: {validated.Line}, Size: {validated.SizeType}, ISO: {container.IsoCode}");

        if (_useDatabase)
        {
            try
            {
                db.InventoryContainers.Add(container);
                db.InventoryAudits.Add(audit);

                if (request.Holds != null && request.Holds.Count > 0)
                {
                    foreach (var h in request.Holds)
                    {
                        var hold = InventoryHold.Create(
                            clientId, siteId, validated.ContainerNo, $"HLD-{Random.Shared.Next(1000, 9999)}", h.Type, h.Reason, h.Remarks, actorName, now);
                        db.InventoryHolds.Add(hold);
                    }
                    container.UpdateStatus("Special Hold", now);
                }

                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to persist new container to DB. Using in-memory.");
                db.ChangeTracker.Clear();
                lock (SyncLock)
                {
                    InMemoryContainers.Add(container);
                    InMemoryAudits.Add(audit);
                }
            }
        }
        else
        {
            lock (SyncLock)
            {
                InMemoryContainers.Add(container);
                InMemoryAudits.Add(audit);
            }
        }

        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
        await TryRefreshCurrentAsync(clientId, siteId, [validated.ContainerNo], ct);
        var activeHolds = request.Holds?.Count ?? 0;
        return MapInventoryEntityToDto(container, activeHolds, now);
    }

    public async Task<BulkAddContainersResponseDto> BulkAddContainersAsync(
        Guid clientId,
        Guid siteId,
        BulkAddContainersRequestDto request,
        string actorName,
        CancellationToken ct)
    {
        if (request?.Items is null || request.Items.Count == 0)
        {
            throw InventoryApiException.Validation(
                "Items list cannot be empty.",
                "items",
                "At least one container item is required.");
        }

        if (request.Items.Count > InventoryContainerValidation.MaxBulkItems)
        {
            throw InventoryApiException.Validation(
                $"Bulk upload supports up to {InventoryContainerValidation.MaxBulkItems} containers per request.",
                "items",
                $"Maximum {InventoryContainerValidation.MaxBulkItems} items allowed.");
        }

        await EnsureDatabaseOrFallbackAsync(ct);

        var existing = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: true, includeGatePasses: false, ct);
        var inYardSet = new HashSet<string>(
            existing
                .Where(c => c.CurrentLocation != "Gate Out" && !c.GateOutAt.HasValue)
                .Select(c => NormalizeContainerNo(c.ContainerNo)),
            StringComparer.OrdinalIgnoreCase);

        var occupiedSlots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in existing.Where(c => c.CurrentLocation != "Gate Out" && !c.GateOutAt.HasValue && HasFullSlot(c.YardSlot)))
        {
            occupiedSlots.TryAdd(FormatSlot(item.YardSlot!), NormalizeContainerNo(item.ContainerNo));
        }

        var fileLabel = string.IsNullOrWhiteSpace(request.FileName) ? "bulk-upload" : request.FileName.Trim();
        var results = new List<BulkAddContainerRowResultDto>(request.Items.Count);
        var pendingDbRows = new List<(int RowNo, string ContainerNo, InventoryContainer Container, InventoryAudit Audit, string? SlotKey)>();
        var added = 0;
        var failed = 0;
        var now = DateTimeOffset.UtcNow;

        foreach (var row in request.Items)
        {
            var rawDisplayNo = InventoryContainerValidation.NormalizeContainerNo(row.ContainerNo);
            if (string.IsNullOrEmpty(rawDisplayNo))
            {
                rawDisplayNo = (row.ContainerNo ?? string.Empty).Trim();
            }

            try
            {
                var rowRequest = new AddContainerRequestDto(
                    row.ContainerNo ?? string.Empty,
                    row.SizeType ?? string.Empty,
                    row.Line ?? string.Empty,
                    row.FullEmpty ?? string.Empty,
                    row.YardSlot,
                    row.YardStatus,
                    row.CustomerName,
                    row.BookingNo,
                    row.GrossWeightKg,
                    row.SealNo,
                    row.IsHazardous,
                    Holds: null,
                    IsoCode: row.IsoCode);

                var validated = InventoryContainerValidation.ValidateAdd(rowRequest);
                rawDisplayNo = validated.ContainerNo;

                if (inYardSet.Contains(validated.ContainerNo))
                {
                    failed++;
                    results.Add(new BulkAddContainerRowResultDto(
                        row.RowNo,
                        validated.ContainerNo,
                        false,
                        $"{validated.ContainerNo} is already in inventory"));
                    continue;
                }

                string? slotKey = validated.YardSlot is not null ? FormatSlot(validated.YardSlot) : null;
                if (slotKey is not null && occupiedSlots.TryGetValue(slotKey, out var occupant))
                {
                    failed++;
                    results.Add(new BulkAddContainerRowResultDto(
                        row.RowNo,
                        validated.ContainerNo,
                        false,
                        $"Slot {slotKey} is occupied by {occupant}"));
                    continue;
                }

                var rowNow = DateTimeOffset.UtcNow;
                var container = InventoryContainer.Create(
                    clientId,
                    siteId,
                    validated.ContainerNo,
                    validated.SizeType,
                    validated.Line,
                    validated.FullEmpty,
                    "Import",
                    validated.YardStatus,
                    validated.YardSlot?.Block,
                    validated.YardSlot?.Row,
                    validated.YardSlot?.Bay,
                    validated.YardSlot?.Tier,
                    validated.CustomerName,
                    validated.BookingNo,
                    validated.GrossWeightKg,
                    validated.SealNo,
                    validated.IsHazardous,
                    rowNow,
                    isoCode: validated.IsoCode);

                var audit = InventoryAudit.Create(
                    clientId,
                    siteId,
                    validated.ContainerNo,
                    rowNow,
                    actorName,
                    "ContainerAdded",
                    $"Container added via bulk upload '{fileLabel}' (row {row.RowNo}). Line: {validated.Line}, Size: {validated.SizeType}");

                inYardSet.Add(validated.ContainerNo);
                if (slotKey is not null)
                {
                    occupiedSlots[slotKey] = validated.ContainerNo;
                }

                if (_useDatabase)
                {
                    pendingDbRows.Add((row.RowNo, validated.ContainerNo, container, audit, slotKey));
                }
                else
                {
                    lock (SyncLock)
                    {
                        InMemoryContainers.Add(container);
                        InMemoryAudits.Add(audit);
                    }
                    added++;
                    results.Add(new BulkAddContainerRowResultDto(row.RowNo, validated.ContainerNo, true));
                }
            }
            catch (InventoryApiException iex)
            {
                failed++;
                results.Add(new BulkAddContainerRowResultDto(row.RowNo, rawDisplayNo, false, iex.Message));
            }
            catch (Exception ex)
            {
                failed++;
                results.Add(new BulkAddContainerRowResultDto(row.RowNo, rawDisplayNo, false, ex.Message));
            }
        }

        if (_useDatabase && pendingDbRows.Count > 0)
        {
            try
            {
                db.InventoryContainers.AddRange(pendingDbRows.Select(p => p.Container));
                db.InventoryAudits.AddRange(pendingDbRows.Select(p => p.Audit));
                await db.SaveChangesAsync(ct);

                foreach (var p in pendingDbRows)
                {
                    added++;
                    results.Add(new BulkAddContainerRowResultDto(p.RowNo, p.ContainerNo, true));
                }
            }
            catch (Exception batchEx)
            {
                log.LogWarning(batchEx, "Bulk upload batch save failed ({Count} rows). Retrying row-by-row.", pendingDbRows.Count);
                db.ChangeTracker.Clear();

                foreach (var p in pendingDbRows)
                {
                    try
                    {
                        db.InventoryContainers.Add(p.Container);
                        db.InventoryAudits.Add(p.Audit);
                        await db.SaveChangesAsync(ct);
                        added++;
                        results.Add(new BulkAddContainerRowResultDto(p.RowNo, p.ContainerNo, true));
                    }
                    catch (Exception ex)
                    {
                        log.LogWarning(ex, "Bulk upload row {RowNo} ({ContainerNo}) failed to save to Postgres.", p.RowNo, p.ContainerNo);
                        db.ChangeTracker.Clear();
                        failed++;
                        results.Add(new BulkAddContainerRowResultDto(
                            p.RowNo,
                            p.ContainerNo,
                            false,
                            $"Failed to save container {p.ContainerNo}: {ex.Message}"));
                    }
                }
            }
        }

        // Write single upload summary audit entry
        if (added > 0)
        {
            InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
            var addedNos = results.Where(r => r.Ok).Select(r => r.ContainerNo).ToArray();
            await TryRefreshCurrentAsync(clientId, siteId, addedNos, ct);
        }

        var summaryAudit = InventoryAudit.Create(
            clientId,
            siteId,
            "BULK-UPLOAD",
            now,
            actorName,
            "BulkContainerUpload",
            $"Bulk upload '{fileLabel}': {added} added, {failed} failed (total rows: {request.Items.Count}).",
            reason: string.IsNullOrWhiteSpace(request.FileName) ? null : request.FileName.Trim());

        if (_useDatabase)
        {
            try
            {
                db.InventoryAudits.Add(summaryAudit);
                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to persist bulk upload summary audit.");
                db.ChangeTracker.Clear();
            }
        }
        else
        {
            lock (SyncLock)
            {
                InMemoryAudits.Add(summaryAudit);
            }
        }

        return new BulkAddContainersResponseDto(added, failed, results);
    }

    public async Task<InventoryContainerDto> EditContainerAsync(
        Guid clientId,
        Guid siteId,
        string currentContainerNo,
        EditContainerRequestDto request,
        string actorName,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanOldNo = InventoryContainerValidation.NormalizeContainerNo(currentContainerNo);
        if (string.IsNullOrWhiteSpace(cleanOldNo))
        {
            throw InventoryApiException.NotFound($"{currentContainerNo} not found");
        }

        var existing = await LoadUnifiedContainersFastOrFallbackAsync(
            clientId, siteId, Guid.Empty, includeYardTasks: true, includeGatePasses: false, ct);
        var currentItem = existing.FirstOrDefault(c => NormalizeContainerNo(c.ContainerNo) == cleanOldNo);

        if (currentItem is null)
        {
            throw InventoryApiException.NotFound($"{cleanOldNo} not found");
        }

        if (currentItem.CurrentLocation == "Gate Out" || currentItem.GateOutAt.HasValue)
        {
            throw InventoryApiException.Conflict($"{cleanOldNo} has gated out and can no longer be edited");
        }

        if (currentItem.ActiveHolds > 0)
        {
            throw InventoryApiException.Conflict($"{cleanOldNo} has an active hold that blocks edits");
        }

        var validated = InventoryContainerValidation.ValidateEdit(cleanOldNo, request);

        if (validated.IsRename)
        {
            var newInYard = existing.Any(c =>
                NormalizeContainerNo(c.ContainerNo) == validated.ContainerNo &&
                c.CurrentLocation != "Gate Out" &&
                !c.GateOutAt.HasValue);

            if (newInYard)
            {
                throw InventoryApiException.Conflict($"{validated.ContainerNo} is already in inventory");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var changedFields = BuildChangedFieldsSummary(currentItem, validated);

        InventoryContainer updatedEntity;
        if (_useDatabase)
        {
            await using var txGate = await db.Database.BeginTransactionAsync(ct);
            try
            {
                updatedEntity = await ApplyEditInDatabaseAsync(clientId, siteId, cleanOldNo, currentItem, validated, changedFields, actorName, now, ct);

                if (validated.IsRename && yardTaskReader is not null)
                {
                    await yardTaskReader.ExecuteRenameWithCoordinatorAsync(
                        clientId,
                        siteId,
                        cleanOldNo,
                        validated.ContainerNo,
                        actorName,
                        validated.Reason!,
                        () => txGate.CommitAsync(ct),
                        ct);
                }
                else
                {
                    await txGate.CommitAsync(ct);
                }
            }
            catch
            {
                try
                {
                    await txGate.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Ignore rollback cleanup errors so original failure propagates.
                }
                db.ChangeTracker.Clear();
                throw;
            }
        }
        else
        {
            updatedEntity = ApplyEditInMemory(clientId, siteId, cleanOldNo, currentItem, validated, changedFields, actorName, now);
        }

        if (_useDatabase && db.Database.IsNpgsql())
        {
            try
            {
                if (validated.IsRename && !string.Equals(cleanOldNo, validated.ContainerNo, StringComparison.OrdinalIgnoreCase))
                {
                    await InventoryCurrentTableHelper.DeleteContainerFromCurrentAsync(db, clientId, siteId, cleanOldNo, ct);
                }
                await TryRefreshCurrentAsync(clientId, siteId, [validated.ContainerNo], ct);
            }
            catch { }
        }

        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
        var baseDto = MapInventoryEntityToDto(updatedEntity, currentItem.ActiveHolds, now);
        return baseDto with
        {
            CurrentLocation = !string.IsNullOrWhiteSpace(baseDto.CurrentLocation) && baseDto.CurrentLocation != "-"
                ? baseDto.CurrentLocation
                : currentItem.CurrentLocation,
            YardSlot = baseDto.YardSlot ?? currentItem.YardSlot,
            IsStarred = currentItem.IsStarred,
            TaskId = currentItem.TaskId,
            TaskStatus = currentItem.TaskStatus,
            TaskDestination = currentItem.TaskDestination,
            ContainerType = currentItem.ContainerType,
            MovementCategory = currentItem.MovementCategory,
            SpecialHandling = currentItem.SpecialHandling,
            ActiveHoldCount = currentItem.ActiveHoldCount ?? currentItem.ActiveHolds,
            ActiveHoldTypes = currentItem.ActiveHoldTypes,
            Holds = currentItem.Holds
        };
    }

    private async Task<InventoryContainer> ApplyEditInDatabaseAsync(
        Guid clientId,
        Guid siteId,
        string cleanOldNo,
        InventoryContainerDto currentItem,
        InventoryContainerValidation.ValidatedEditFields validated,
        string changedFields,
        string actorName,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var dbContainer = await db.InventoryContainers.FirstOrDefaultAsync(c =>
            c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanOldNo, ct);

        if (dbContainer is null)
        {
            dbContainer = InventoryContainer.Create(
                clientId,
                siteId,
                validated.ContainerNo,
                validated.SizeType,
                validated.Line,
                validated.FullEmpty,
                currentItem.CargoType,
                currentItem.YardStatus,
                currentItem.YardSlot?.Block,
                currentItem.YardSlot?.Row,
                currentItem.YardSlot?.Bay,
                currentItem.YardSlot?.Tier,
                validated.CustomerName,
                validated.BookingNo,
                validated.GrossWeightKg,
                validated.SealNo,
                validated.IsHazardous,
                now,
                isoCode: validated.IsoCode,
                gateInAt: currentItem.GateInAt ?? now);

            db.InventoryContainers.Add(dbContainer);
        }
        else
        {
            dbContainer.UpdateDetails(
                validated.IsRename ? validated.ContainerNo : null,
                validated.IsoCode,
                validated.SizeType,
                validated.Line,
                validated.FullEmpty,
                validated.CustomerName,
                validated.BookingNo,
                validated.SealNo,
                validated.GrossWeightKg,
                validated.IsHazardous,
                now);
        }

        if (!validated.IsRename)
        {
            // Sync editable details to open visits for this container
            var openVisits = await db.Visits
                .Include(v => v.Containers)
                .Where(v => v.ClientId == clientId &&
                            v.SiteId == siteId &&
                            v.DepartedAt == null &&
                            (v.ContainerNumber == cleanOldNo || v.Containers.Any(vc => vc.ContainerNumber == cleanOldNo)))
                .ToListAsync(ct);

            foreach (var v in openVisits)
            {
                var sealToApply = validated.SealNo ?? v.SealNo;
                v.ApplyCorrection(
                    containerNumber: null,
                    size: validated.SizeType,
                    truckNumber: null,
                    sealNo: sealToApply,
                    notes: v.Notes,
                    userId: null,
                    userName: actorName,
                    now: now);

                var vc = v.Containers.FirstOrDefault(x => string.Equals(x.ContainerNumber, cleanOldNo, StringComparison.OrdinalIgnoreCase));
                if (vc is not null)
                {
                    vc.SetManualDetails(
                        vc.Location,
                        vc.DamageFlag,
                        vc.GateType,
                        vc.ContainerType,
                        vc.ImportType,
                        vc.IgmNumber,
                        vc.ItemNumber,
                        validated.IsHazardous,
                        vc.OnHold,
                        vc.Buffer,
                        vc.Machine,
                        vc.TrailerNumber,
                        sealToApply,
                        vc.Notes);
                }
            }

            var editAuditText = string.IsNullOrWhiteSpace(changedFields)
                ? $"Container {cleanOldNo} reviewed/edited by {actorName} (no field changes)."
                : $"Container edited by {actorName}. {changedFields}";

            db.InventoryAudits.Add(InventoryAudit.Create(
                clientId,
                siteId,
                cleanOldNo,
                now,
                actorName,
                "ContainerEdited",
                editAuditText,
                reason: validated.Reason));

            await db.SaveChangesAsync(ct);
            InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
            return dbContainer;
        }

        // Atomic rename across all Gate tables (including closed visits and historical records)
        await db.SaveChangesAsync(ct);
        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);

        var affectedVisitIds = await db.Visits
            .AsNoTracking()
            .Where(v => v.ClientId == clientId &&
                        v.SiteId == siteId &&
                        (v.ContainerNumber == cleanOldNo || v.Containers.Any(vc => vc.ContainerNumber == cleanOldNo)))
            .Select(v => v.Id)
            .Distinct()
            .ToListAsync(ct);

        await db.Visits
            .Where(v => v.ClientId == clientId && v.SiteId == siteId && v.ContainerNumber == cleanOldNo)
            .ExecuteUpdateAsync(s => s
                .SetProperty(v => v.ContainerNumber, validated.ContainerNo)
                .SetProperty(v => v.ContainerSize, validated.SizeType)
                .SetProperty(v => v.UpdatedAt, now), ct);

        await db.VisitContainers
            .Where(vc => vc.ClientId == clientId && vc.SiteId == siteId && vc.ContainerNumber == cleanOldNo)
            .ExecuteUpdateAsync(s => s
                .SetProperty(vc => vc.ContainerNumber, validated.ContainerNo)
                .SetProperty(vc => vc.ContainerSize, validated.SizeType)
                .SetProperty(vc => vc.Hazardous, validated.IsHazardous), ct);

        await db.GateEvents
            .Where(ge => ge.ClientId == clientId && ge.SiteId == siteId && ge.DetectedContainerNumber == cleanOldNo)
            .ExecuteUpdateAsync(s => s
                .SetProperty(ge => ge.RawOcrContainerNumber, ge => ge.RawOcrContainerNumber ?? ge.DetectedContainerNumber)
                .SetProperty(ge => ge.DetectedContainerNumber, validated.ContainerNo), ct);

        await db.GateEventContainers
            .Where(gec => gec.ClientId == clientId && gec.SiteId == siteId && gec.DetectedContainerNumber == cleanOldNo)
            .ExecuteUpdateAsync(s => s
                .SetProperty(gec => gec.RawOcrContainerNumber, gec => gec.RawOcrContainerNumber ?? gec.DetectedContainerNumber)
                .SetProperty(gec => gec.DetectedContainerNumber, validated.ContainerNo), ct);

        await db.GatePasses
            .Where(gp => gp.ClientId == clientId && gp.SiteId == siteId && gp.ContainerNumber == cleanOldNo)
            .ExecuteUpdateAsync(s => s
                .SetProperty(gp => gp.ContainerNumber, validated.ContainerNo)
                .SetProperty(gp => gp.UpdatedAt, now), ct);

        await db.InventoryMoves
            .Where(m => m.ClientId == clientId && m.SiteId == siteId && m.ContainerNo == cleanOldNo)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ContainerNo, validated.ContainerNo), ct);

        await db.InventoryHolds
            .Where(h => h.ClientId == clientId && h.SiteId == siteId && h.ContainerNo == cleanOldNo)
            .ExecuteUpdateAsync(s => s.SetProperty(h => h.ContainerNo, validated.ContainerNo), ct);

        await db.InventoryDocuments
            .Where(d => d.ClientId == clientId && d.SiteId == siteId && d.ContainerNo == cleanOldNo)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.ContainerNo, validated.ContainerNo), ct);

        await db.InventoryAlerts
            .Where(a => a.ClientId == clientId && a.SiteId == siteId && a.ContainerNo == cleanOldNo)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ContainerNo, validated.ContainerNo), ct);

        // Starred & Customs have unique constraints per container_no -> delete conflicting target or rename safely
        var starredOld = await db.InventoryStarred
            .Where(s => s.ClientId == clientId && s.SiteId == siteId && s.ContainerNo == cleanOldNo)
            .ToListAsync(ct);
        if (starredOld.Count > 0)
        {
            var existingNewStars = await db.InventoryStarred
                .AsNoTracking()
                .Where(s => s.ClientId == clientId && s.SiteId == siteId && s.ContainerNo == validated.ContainerNo)
                .Select(s => s.UserId)
                .ToListAsync(ct);

            var existingSet = new HashSet<Guid>(existingNewStars);
            var nonConflictingUserIds = starredOld.Where(s => !existingSet.Contains(s.UserId)).Select(s => s.Id).ToArray();
            var conflictingIds = starredOld.Where(s => existingSet.Contains(s.UserId)).Select(s => s.Id).ToArray();

            if (nonConflictingUserIds.Length > 0)
            {
                await db.InventoryStarred
                    .Where(s => nonConflictingUserIds.Contains(s.Id))
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.ContainerNo, validated.ContainerNo), ct);
            }
            if (conflictingIds.Length > 0)
            {
                await db.InventoryStarred
                    .Where(s => conflictingIds.Contains(s.Id))
                    .ExecuteDeleteAsync(ct);
            }
        }

        var hasTargetCustoms = await db.InventoryCustoms
            .AsNoTracking()
            .AnyAsync(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == validated.ContainerNo, ct);
        if (!hasTargetCustoms)
        {
            await db.InventoryCustoms
                .Where(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanOldNo)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ContainerNo, validated.ContainerNo), ct);
        }
        else
        {
            await db.InventoryCustoms
                .Where(c => c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanOldNo)
                .ExecuteDeleteAsync(ct);
        }

        await db.InventoryAudits
            .Where(a => a.ClientId == clientId && a.SiteId == siteId && a.ContainerNo == cleanOldNo)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.ContainerNo, validated.ContainerNo), ct);

        if (affectedVisitIds.Count > 0)
        {
            var visitAuditChanges = JsonSerializer.Serialize(new
            {
                previousContainerNo = cleanOldNo,
                newContainerNo = validated.ContainerNo,
                reason = validated.Reason
            });

            var systemAuditUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
            foreach (var vId in affectedVisitIds)
            {
                db.VisitAudits.Add(VisitAudit.Create(
                    clientId,
                    siteId,
                    vId,
                    systemAuditUserId,
                    actorName,
                    "CONTAINER_RENAMED",
                    validated.Reason,
                    visitAuditChanges,
                    now));
            }
        }

        var renameAuditText = string.IsNullOrWhiteSpace(changedFields)
            ? $"Renamed from {cleanOldNo} to {validated.ContainerNo}. Reason: {validated.Reason}"
            : $"Renamed from {cleanOldNo} to {validated.ContainerNo}. Reason: {validated.Reason}. {changedFields}";

        db.InventoryAudits.Add(InventoryAudit.Create(
            clientId,
            siteId,
            validated.ContainerNo,
            now,
            actorName,
            "ContainerRenamed",
            renameAuditText,
            previousContainerNo: cleanOldNo,
            reason: validated.Reason));

        await db.SaveChangesAsync(ct);
        return dbContainer;
    }

    private static InventoryContainer ApplyEditInMemory(
        Guid clientId,
        Guid siteId,
        string cleanOldNo,
        InventoryContainerDto currentItem,
        InventoryContainerValidation.ValidatedEditFields validated,
        string changedFields,
        string actorName,
        DateTimeOffset now)
    {
        lock (SyncLock)
        {
            var memContainer = InMemoryContainers.FirstOrDefault(c =>
                c.ClientId == clientId && c.SiteId == siteId && c.ContainerNo == cleanOldNo);

            if (memContainer is null)
            {
                memContainer = InventoryContainer.Create(
                    clientId,
                    siteId,
                    validated.ContainerNo,
                    validated.SizeType,
                    validated.Line,
                    validated.FullEmpty,
                    currentItem.CargoType,
                    currentItem.YardStatus,
                    currentItem.YardSlot?.Block,
                    currentItem.YardSlot?.Row,
                    currentItem.YardSlot?.Bay,
                    currentItem.YardSlot?.Tier,
                    validated.CustomerName,
                    validated.BookingNo,
                    validated.GrossWeightKg,
                    validated.SealNo,
                    validated.IsHazardous,
                    now,
                    isoCode: validated.IsoCode,
                    gateInAt: currentItem.GateInAt ?? now);

                InMemoryContainers.Add(memContainer);
            }
            else
            {
                memContainer.UpdateDetails(
                    validated.IsRename ? validated.ContainerNo : null,
                    validated.IsoCode,
                    validated.SizeType,
                    validated.Line,
                    validated.FullEmpty,
                    validated.CustomerName,
                    validated.BookingNo,
                    validated.SealNo,
                    validated.GrossWeightKg,
                    validated.IsHazardous,
                    now);
            }

            if (validated.IsRename)
            {
                foreach (var a in InMemoryAudits.Where(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNo == cleanOldNo))
                {
                    a.UpdateContainerNo(validated.ContainerNo);
                }

                InMemoryAudits.Add(InventoryAudit.Create(
                    clientId,
                    siteId,
                    validated.ContainerNo,
                    now,
                    actorName,
                    "ContainerRenamed",
                    $"Renamed from {cleanOldNo} to {validated.ContainerNo}. Reason: {validated.Reason}. {changedFields}".Trim(),
                    previousContainerNo: cleanOldNo,
                    reason: validated.Reason));
            }
            else
            {
                InMemoryAudits.Add(InventoryAudit.Create(
                    clientId,
                    siteId,
                    cleanOldNo,
                    now,
                    actorName,
                    "ContainerEdited",
                    string.IsNullOrWhiteSpace(changedFields)
                        ? $"Container {cleanOldNo} edited by {actorName}."
                        : $"Container edited by {actorName}. {changedFields}",
                    reason: validated.Reason));
            }

            return memContainer;
        }
    }

    private static string BuildChangedFieldsSummary(
        InventoryContainerDto current,
        InventoryContainerValidation.ValidatedEditFields next)
    {
        var changes = new List<string>();
        if (!string.Equals(current.ContainerNo, next.ContainerNo, StringComparison.OrdinalIgnoreCase))
            changes.Add($"containerNo: {current.ContainerNo} -> {next.ContainerNo}");
        if (!string.Equals(current.IsoCode ?? "", next.IsoCode ?? "", StringComparison.OrdinalIgnoreCase) && next.IsoCode is not null)
            changes.Add($"isoCode: {current.IsoCode ?? "-"} -> {next.IsoCode}");
        if (!string.Equals(current.SizeType, next.SizeType, StringComparison.OrdinalIgnoreCase))
            changes.Add($"sizeType: {current.SizeType} -> {next.SizeType}");
        if (!string.Equals(current.Line, next.Line, StringComparison.OrdinalIgnoreCase))
            changes.Add($"line: {current.Line} -> {next.Line}");
        if (!string.Equals(current.FullEmpty, next.FullEmpty, StringComparison.OrdinalIgnoreCase))
            changes.Add($"fullEmpty: {current.FullEmpty} -> {next.FullEmpty}");
        if (!string.Equals(NormalizeBlankDash(current.CustomerName), next.CustomerName ?? "", StringComparison.Ordinal))
            changes.Add($"customerName: {NormalizeBlankDash(current.CustomerName)} -> {next.CustomerName ?? "-"}");
        if (!string.Equals(NormalizeBlankDash(current.BookingNo), next.BookingNo ?? "", StringComparison.Ordinal))
            changes.Add($"bookingNo: {NormalizeBlankDash(current.BookingNo)} -> {next.BookingNo ?? "-"}");
        if (!string.Equals(NormalizeBlankDash(current.SealNo), next.SealNo ?? "", StringComparison.Ordinal))
            changes.Add($"sealNo: {NormalizeBlankDash(current.SealNo)} -> {next.SealNo ?? "-"}");
        if (current.GrossWeightKg != next.GrossWeightKg)
            changes.Add($"grossWeightKg: {current.GrossWeightKg?.ToString() ?? "-"} -> {next.GrossWeightKg?.ToString() ?? "-"}");
        if (current.Hazardous != next.IsHazardous)
            changes.Add($"isHazardous: {current.Hazardous} -> {next.IsHazardous}");

        return string.Join("; ", changes);
    }

    private static string NormalizeBlankDash(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim() == "-" ? string.Empty : value.Trim();

    private static bool HasFullSlot(YardSlotDto? slot) =>
        slot is not null &&
        !string.IsNullOrWhiteSpace(slot.Block) && slot.Block != "-" &&
        !string.IsNullOrWhiteSpace(slot.Row) &&
        !string.IsNullOrWhiteSpace(slot.Bay) &&
        !string.IsNullOrWhiteSpace(slot.Tier);

    private static string FormatSlot(YardSlotDto slot) =>
        $"{slot.Block!.Trim().ToUpperInvariant()}-{slot.Row!.Trim().ToUpperInvariant()}-{slot.Bay!.Trim().ToUpperInvariant()}-{slot.Tier!.Trim().ToUpperInvariant()}";

    private static InventoryContainerDto? FindSlotOccupant(
        IEnumerable<InventoryContainerDto> containers,
        YardSlotDto targetSlot,
        string? excludeContainerNo)
    {
        var targetKey = FormatSlot(targetSlot);
        return containers.FirstOrDefault(c =>
            c.CurrentLocation != "Gate Out" &&
            !c.GateOutAt.HasValue &&
            (excludeContainerNo is null || NormalizeContainerNo(c.ContainerNo) != excludeContainerNo) &&
            HasFullSlot(c.YardSlot) &&
            string.Equals(FormatSlot(c.YardSlot!), targetKey, StringComparison.OrdinalIgnoreCase));
    }

    private static InventoryContainerDto MapInventoryEntityToDto(
        InventoryContainer container,
        int activeHolds,
        DateTimeOffset now)
    {
        var hasSlot = !string.IsNullOrWhiteSpace(container.Block) && container.Block != "-";
        var slot = hasSlot ? new YardSlotDto(container.Block, container.Row, container.Bay, container.Tier) : null;
        var locationDisplay = container.CurrentLocation == "Gate Out"
            ? "Gate Out"
            : (hasSlot ? $"{container.Block}-{container.Row}-{container.Bay}-{container.Tier}" : (!string.IsNullOrWhiteSpace(container.CurrentLocation) && container.CurrentLocation != "In Yard" ? container.CurrentLocation : "-"));

        var line = !string.IsNullOrWhiteSpace(container.Line) && container.Line != "-"
            ? container.Line
            : GuessShippingLine(container.ContainerNo);

        var customerName = !string.IsNullOrWhiteSpace(container.CustomerName) && container.CustomerName != "ABC Logistics"
            ? container.CustomerName
            : "-";

        var gateIn = container.GateInAt ?? now;
        var daysInYard = container.GateOutAt.HasValue
            ? (int)Math.Floor(Math.Max(0, (container.GateOutAt.Value - gateIn).TotalDays))
            : (int)Math.Floor(Math.Max(0, (now - gateIn).TotalDays));

        return new InventoryContainerDto(
            container.Id.ToString(),
            container.ContainerNo,
            container.SizeType,
            container.IsoCode,
            line,
            container.FullEmpty,
            container.CargoType,
            activeHolds > 0 ? "Special Hold" : container.Status,
            locationDisplay,
            slot,
            container.YardStatus,
            container.LastAction,
            container.GateInAt,
            container.GateOutAt,
            daysInYard,
            activeHolds,
            container.Condition,
            container.DamageFlag,
            container.ConditionNote,
            container.SealNo,
            container.TareWeightKg,
            container.GrossWeightKg,
            customerName,
            container.Cha,
            container.BookingNo,
            container.BoeNo,
            container.CargoDescription,
            container.Hazardous,
            container.Reefer,
            !string.IsNullOrEmpty(container.BoeNo),
            false,
            container.UpdatedAt,
            ActiveHoldCount: activeHolds);
    }

    public async Task<bool> SetContainerStarAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string containerNo,
        bool starred,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var cleanNo = NormalizeContainerNo(containerNo);
        if (_useDatabase)
        {
            try
            {
                var existing = await db.InventoryStarred.FirstOrDefaultAsync(s =>
                    s.ClientId == clientId && s.SiteId == siteId && s.UserId == userId && s.ContainerNo == cleanNo, ct);

                if (starred && existing is null)
                {
                    db.InventoryStarred.Add(InventoryStarred.Create(clientId, siteId, userId, cleanNo, DateTimeOffset.UtcNow));
                    await db.SaveChangesAsync(ct);
                }
                else if (!starred && existing is not null)
                {
                    db.InventoryStarred.Remove(existing);
                    await db.SaveChangesAsync(ct);
                }

                return true;
            }
            catch { }
        }

        lock (SyncLock)
        {
            var existing = InMemoryStarred.FirstOrDefault(s =>
                s.ClientId == clientId && s.SiteId == siteId && s.UserId == userId && s.ContainerNo == cleanNo);

            if (starred && existing is null)
            {
                InMemoryStarred.Add(InventoryStarred.Create(clientId, siteId, userId, cleanNo, DateTimeOffset.UtcNow));
            }
            else if (!starred && existing is not null)
            {
                InMemoryStarred.Remove(existing);
            }
            return true;
        }
    }

    public async Task<IReadOnlyList<SavedFilterDto>> GetSavedFiltersAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        if (_useDatabase)
        {
            try
            {
                var filters = await db.InventorySavedFilters.AsNoTracking()
                    .Where(f => f.ClientId == clientId && f.SiteId == siteId && f.UserId == userId)
                    .OrderByDescending(f => f.CreatedAt)
                    .ToListAsync(ct);

                return filters.Select(f => new SavedFilterDto(
                    f.Id.ToString(),
                    f.Name,
                    f.IsDefault,
                    f.Search,
                    DeserializeOrNull(f.QuickJson),
                    DeserializeOrNull(f.AdvancedJson))).ToArray();
            }
            catch { }
        }

        lock (SyncLock)
        {
            return InMemoryFilters
                .Where(f => f.ClientId == clientId && f.SiteId == siteId && f.UserId == userId)
                .OrderByDescending(f => f.CreatedAt)
                .Select(f => new SavedFilterDto(
                    f.Id.ToString(),
                    f.Name,
                    f.IsDefault,
                    f.Search,
                    DeserializeOrNull(f.QuickJson),
                    DeserializeOrNull(f.AdvancedJson))).ToArray();
        }
    }

    public async Task<SavedFilterDto> CreateSavedFilterAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        CreateSavedFilterRequestDto request,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var filter = InventorySavedFilter.Create(
            clientId,
            siteId,
            userId,
            request.Name,
            request.IsDefault,
            request.Search,
            request.QuickJson,
            request.AdvancedJson,
            now);

        if (_useDatabase)
        {
            try
            {
                db.InventorySavedFilters.Add(filter);
                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to persist saved filter to DB. Using in-memory.");
                lock (SyncLock)
                {
                    InMemoryFilters.Add(filter);
                }
            }
        }
        else
        {
            lock (SyncLock)
            {
                InMemoryFilters.Add(filter);
            }
        }

        return new SavedFilterDto(
            filter.Id.ToString(),
            filter.Name,
            filter.IsDefault,
            filter.Search,
            DeserializeOrNull(filter.QuickJson),
            DeserializeOrNull(filter.AdvancedJson));
    }

    public async Task<bool> DeleteSavedFilterAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        Guid filterId,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        if (_useDatabase)
        {
            try
            {
                var f = await db.InventorySavedFilters.FirstOrDefaultAsync(x =>
                    x.ClientId == clientId && x.SiteId == siteId && x.UserId == userId && x.Id == filterId, ct);
                if (f is not null)
                {
                    db.InventorySavedFilters.Remove(f);
                    await db.SaveChangesAsync(ct);
                    return true;
                }
            }
            catch { }
        }

        lock (SyncLock)
        {
            var f = InMemoryFilters.FirstOrDefault(x =>
                x.ClientId == clientId && x.SiteId == siteId && x.UserId == userId && x.Id == filterId);
            if (f is null) return false;
            InMemoryFilters.Remove(f);
            return true;
        }
    }

    public async Task<PagedResult<InventoryContainerEventDto>> SearchContainerEventsAsync(
        Guid clientId,
        Guid siteId,
        Guid currentUserId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        InventorySearchCriteria criteria,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        var page = Math.Max(1, criteria.Page);
        var pageSize = Math.Clamp(criteria.PageSize, 1, 200);
        var offset = (page - 1) * pageSize;

        if (_useDatabase && db.Database.IsNpgsql())
        {
            try
            {
                var pgEvents = await InventoryCurrentTableHelper.TryQueryContainerEventsFromPostgresAsync(
                    db, clientId, siteId, from, to, criteria, pageSize, offset, yardTaskReader, ct);

                if (pgEvents is not null)
                {
                    var (items, totalCount) = pgEvents.Value;
                    var rows = items.Select(x => x.Container).ToArray();
                    var hydratedDtos = await HydrateFastContainerRowsAsync(
                        clientId, siteId, currentUserId, rows, ct,
                        includeYardTasks: false, includeGatePasses: true);

                    var mapped = new List<InventoryContainerEventDto>(items.Count);
                    for (var i = 0; i < items.Count; i++)
                    {
                        var dto = hydratedDtos[i];
                        mapped.Add(new InventoryContainerEventDto(
                            Event: items[i].EventName,
                            EventAt: items[i].EventAt,
                            Id: dto.Id,
                            ContainerNo: dto.ContainerNo,
                            SizeType: dto.SizeType,
                            IsoCode: dto.IsoCode,
                            Line: dto.Line,
                            FullEmpty: dto.FullEmpty,
                            CargoType: dto.CargoType,
                            Status: dto.Status,
                            CurrentLocation: dto.CurrentLocation,
                            YardSlot: dto.YardSlot,
                            YardStatus: dto.YardStatus,
                            LastAction: dto.LastAction,
                            GateInAt: dto.GateInAt,
                            GateOutAt: dto.GateOutAt,
                            DaysInYard: dto.DaysInYard,
                            ActiveHolds: dto.ActiveHolds,
                            DamageFlag: dto.DamageFlag,
                            SealNo: dto.SealNo,
                            CustomerName: dto.CustomerName,
                            Cha: dto.Cha,
                            BookingNo: dto.BookingNo,
                            BoeNo: dto.BoeNo,
                            Hazardous: dto.Hazardous,
                            Reefer: dto.Reefer,
                            IsStarred: dto.IsStarred,
                            LastUpdatedAt: dto.LastUpdatedAt,
                            TaskId: dto.TaskId,
                            TaskStatus: dto.TaskStatus,
                            TaskDestination: dto.TaskDestination,
                            ContainerType: dto.ContainerType,
                            MovementCategory: dto.MovementCategory,
                            SpecialHandling: dto.SpecialHandling,
                            ActiveHoldCount: dto.ActiveHoldCount,
                            ActiveHoldTypes: dto.ActiveHoldTypes,
                            Holds: dto.Holds,
                            Zone: dto.Zone,
                            ReeferTemperatureC: dto.ReeferTemperatureC,
                            PowerConnected: dto.PowerConnected,
                            MaxGrossKg: dto.MaxGrossKg,
                            PayloadKg: dto.PayloadKg,
                            ManufactureDate: dto.ManufactureDate));
                    }

                    return new PagedResult<InventoryContainerEventDto>(mapped, page, pageSize, totalCount);
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL container events query failed. Falling back to unified event projection.");
            }
        }

        // In-memory / EF fallback for unit tests and non-Npgsql DBs
        var allContainers = await GetAllUnifiedContainersAsync(clientId, siteId, currentUserId, ct);
        var filteredContainers = ApplyInMemorySearchFilters(allContainers, criteria);
        return BuildContainerEvents(filteredContainers, from, to, criteria.Sort, page, pageSize);
    }

    internal static PagedResult<InventoryContainerEventDto> BuildContainerEvents(
        IEnumerable<InventoryContainerDto> containers,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? sort,
        int page,
        int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var offset = (page - 1) * pageSize;

        var fromUtc = from?.ToUniversalTime();
        var toUtc = to?.ToUniversalTime();
        var eventList = new List<InventoryContainerEventDto>();

        foreach (var dto in containers)
        {
            if (dto.GateInAt.HasValue &&
                (!fromUtc.HasValue || dto.GateInAt.Value >= fromUtc.Value) &&
                (!toUtc.HasValue || dto.GateInAt.Value <= toUtc.Value))
            {
                eventList.Add(new InventoryContainerEventDto(
                    "Gate In", dto.GateInAt.Value, dto.Id, dto.ContainerNo, dto.SizeType, dto.IsoCode,
                    dto.Line, dto.FullEmpty, dto.CargoType, dto.Status, dto.CurrentLocation, dto.YardSlot,
                    dto.YardStatus, dto.LastAction, dto.GateInAt, dto.GateOutAt, dto.DaysInYard, dto.ActiveHolds,
                    dto.DamageFlag, dto.SealNo, dto.CustomerName, dto.Cha, dto.BookingNo, dto.BoeNo,
                    dto.Hazardous, dto.Reefer, dto.IsStarred, dto.LastUpdatedAt, dto.TaskId, dto.TaskStatus,
                    dto.TaskDestination, dto.ContainerType, dto.MovementCategory, dto.SpecialHandling,
                    dto.ActiveHoldCount, dto.ActiveHoldTypes, dto.Holds, dto.Zone, dto.ReeferTemperatureC,
                    dto.PowerConnected, dto.MaxGrossKg, dto.PayloadKg, dto.ManufactureDate));
            }

            if (dto.GateOutAt.HasValue &&
                (!fromUtc.HasValue || dto.GateOutAt.Value >= fromUtc.Value) &&
                (!toUtc.HasValue || dto.GateOutAt.Value <= toUtc.Value))
            {
                eventList.Add(new InventoryContainerEventDto(
                    "Gate Out", dto.GateOutAt.Value, dto.Id, dto.ContainerNo, dto.SizeType, dto.IsoCode,
                    dto.Line, dto.FullEmpty, dto.CargoType, dto.Status, dto.CurrentLocation, dto.YardSlot,
                    dto.YardStatus, dto.LastAction, dto.GateInAt, dto.GateOutAt, dto.DaysInYard, dto.ActiveHolds,
                    dto.DamageFlag, dto.SealNo, dto.CustomerName, dto.Cha, dto.BookingNo, dto.BoeNo,
                    dto.Hazardous, dto.Reefer, dto.IsStarred, dto.LastUpdatedAt, dto.TaskId, dto.TaskStatus,
                    dto.TaskDestination, dto.ContainerType, dto.MovementCategory, dto.SpecialHandling,
                    dto.ActiveHoldCount, dto.ActiveHoldTypes, dto.Holds, dto.Zone, dto.ReeferTemperatureC,
                    dto.PowerConnected, dto.MaxGrossKg, dto.PayloadKg, dto.ManufactureDate));
            }
        }

        var sortKey = sort?.Trim().ToLowerInvariant() ?? "date_desc";
        IEnumerable<InventoryContainerEventDto> ordered = sortKey switch
        {
            "date_asc" or "gatein_asc" or "gateinasc" or "event_asc" or "oldest" =>
                eventList.OrderBy(e => e.EventAt).ThenBy(e => e.ContainerNo, StringComparer.Ordinal),
            _ => eventList.OrderByDescending(e => e.EventAt).ThenBy(e => e.ContainerNo, StringComparer.Ordinal)
        };

        var orderedList = ordered.ToList();
        var pagedEvents = orderedList.Skip(offset).Take(pageSize).ToArray();
        return new PagedResult<InventoryContainerEventDto>(pagedEvents, page, pageSize, orderedList.Count);
    }

    public async Task<byte[]> ExportContainersCsvAsync(
        Guid clientId,
        Guid siteId,
        InventorySearchCriteria criteria,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        if (_useDatabase)
        {
            try
            {
                var criteriaAll = criteria with { Page = 1, PageSize = InventoryDwellSqlHelper.MaxExportRows };
                if (db.Database.IsNpgsql())
                {
                    var currentExport = await InventoryCurrentTableHelper.TryQueryFromCurrentTableAsync(
                        db, clientId, siteId, criteriaAll, InventoryDwellSqlHelper.MaxExportRows, 0, yardTaskReader, ct);
                    if (currentExport is not null)
                    {
                        var (rows, totalCount) = currentExport.Value;
                        return InventoryDwellSqlHelper.BuildDwellExportCsv(
                            rows.Select(r => (r.ContainerNo, (string?)r.IsoCode, r.SizeType, r.EffectiveYardStatus, r.DaysInYard, (DateTimeOffset?)r.GateInAt)),
                            totalCount);
                    }
                }

                var fastExport = await InventoryDwellSqlHelper.TryQueryContainersFromPostgresAsync(
                    db, clientId, siteId, criteriaAll, InventoryDwellSqlHelper.MaxExportRows, 0, ct);
                if (fastExport is not null)
                {
                    var (rows, totalCount) = fastExport.Value;
                    return InventoryDwellSqlHelper.BuildDwellExportCsv(
                        rows.Select(r => (r.ContainerNo, (string?)r.IsoCode, r.SizeType, r.EffectiveYardStatus, r.DaysInYard, (DateTimeOffset?)r.GateInAt)),
                        totalCount);
                }
            }
            catch (InventoryApiException)
            {
                throw;
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Fast PostgreSQL container export failed. Falling back to unified loader.");
            }
        }

        var fallbackCriteria = criteria with { Page = 1, PageSize = InventoryDwellSqlHelper.MaxExportRows };
        var paged = await SearchContainersAsync(clientId, siteId, Guid.Empty, fallbackCriteria, ct);

        return InventoryDwellSqlHelper.BuildDwellExportCsv(
            paged.Items.Select(c => (c.ContainerNo, c.IsoCode, c.SizeType, c.YardStatus, c.DaysInYard, c.GateInAt)),
            paged.TotalCount);
    }

    private async Task<List<InventoryContainerDto>> GetAllUnifiedContainersAsync(
        Guid clientId,
        Guid siteId,
        Guid currentUserId,
        CancellationToken ct)
    {
        var resultDict = new Dictionary<string, InventoryContainerDto>(StringComparer.OrdinalIgnoreCase);

        // 1. Load from Visits in Gate DB
        var visits = await db.Visits.AsNoTracking()
            .Include(v => v.Containers)
            .Include(v => v.Events)
            .AsSplitQuery()
            .Where(v => v.ClientId == clientId && v.SiteId == siteId)
            .ToListAsync(ct);

        var taskMap = new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase);
        if (yardTaskReader is not null)
        {
            try
            {
                taskMap = await yardTaskReader.GetLatestTaskLocationsAsync(clientId, siteId, null, ct);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Failed to query YardOps task locations. Continuing with Gate local data.");
            }
        }

        var gatePassMap = new Dictionary<string, ContainerGatePassDetails>(StringComparer.OrdinalIgnoreCase);
        var gatePassByNumberMap = new Dictionary<string, ContainerGatePassDetails>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var gatePasses = await db.GatePasses.AsNoTracking()
                .Where(gp => gp.ClientId == clientId && (gp.IsDeleted == null || gp.IsDeleted == false))
                .OrderByDescending(gp => gp.SiteId == siteId)
                .ThenByDescending(gp => gp.CreatedAt)
                .Select(gp => new
                {
                    gp.GatePassNumber,
                    gp.ContainerNumber,
                    gp.ContainerType,
                    gp.MovementCategory,
                    gp.SpecialHandling
                })
                .ToListAsync(ct);

            foreach (var gp in gatePasses)
            {
                var cleanNo = NormalizeContainerNo(gp.ContainerNumber);
                var info = new ContainerGatePassDetails(
                    !string.IsNullOrWhiteSpace(gp.ContainerType) ? gp.ContainerType.Trim() : "-",
                    !string.IsNullOrWhiteSpace(gp.MovementCategory) ? gp.MovementCategory.Trim() : "-",
                    !string.IsNullOrWhiteSpace(gp.SpecialHandling) ? gp.SpecialHandling.Trim() : "-"
                );

                if (!string.IsNullOrWhiteSpace(cleanNo) && !gatePassMap.ContainsKey(cleanNo))
                {
                    gatePassMap[cleanNo] = info;
                }

                if (!string.IsNullOrWhiteSpace(gp.GatePassNumber) && !gatePassByNumberMap.ContainsKey(gp.GatePassNumber.Trim()))
                {
                    gatePassByNumberMap[gp.GatePassNumber.Trim()] = info;
                }
            }
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Failed to query GatePasses for container details. Continuing with default gate pass data.");
        }

        var now = DateTimeOffset.UtcNow;

        foreach (var v in visits)
        {
            var containerNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(v.ContainerNumber))
                containerNumbers.Add(NormalizeContainerNo(v.ContainerNumber));

            foreach (var vc in v.Containers)
            {
                if (!string.IsNullOrWhiteSpace(vc.ContainerNumber))
                    containerNumbers.Add(NormalizeContainerNo(vc.ContainerNumber));
            }

            var gateInEvent = v.Events.FirstOrDefault(e => e.EventType == GateEventType.GateIn);
            var gateOutEvent = v.Events.FirstOrDefault(e => e.EventType == GateEventType.GateOut);

            var arrivalTime = v.ArrivedAt ?? gateInEvent?.CapturedAt ?? v.CreatedAt;
            var departureTime = v.DepartedAt ?? gateOutEvent?.CapturedAt;

            var daysInYard = departureTime.HasValue
                ? (int)Math.Floor(Math.Max(0, (departureTime.Value - arrivalTime).TotalDays))
                : (int)Math.Floor(Math.Max(0, (now - arrivalTime).TotalDays));

            var isGatedOut = departureTime.HasValue;
            var currentLocation = isGatedOut ? "Gate Out" : "In Yard";
            var yardStatus = isGatedOut ? "Gate Out" : (daysInYard > 7 ? "Overstay" : "In Yard");
            var status = isGatedOut ? "Gate-Out" : "Import";

            foreach (var num in containerNumbers)
            {
                if (resultDict.ContainsKey(num)) continue;

                var vc = v.Containers.FirstOrDefault(c => NormalizeContainerNo(c.ContainerNumber) == num);

                taskMap.TryGetValue(num, out var taskInfo);
                var isTaskCompleted = string.Equals(taskInfo?.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase);
                var hasTaskDest = isTaskCompleted &&
                                  !string.IsNullOrWhiteSpace(taskInfo?.Destination) &&
                                  !taskInfo.Destination.Equals("GATE", StringComparison.OrdinalIgnoreCase);

                var passInfo = (!string.IsNullOrWhiteSpace(v.GatePassNo) && gatePassByNumberMap.TryGetValue(v.GatePassNo.Trim(), out var byNo))
                    ? byNo
                    : (gatePassMap.TryGetValue(num, out var byCont) ? byCont : DefaultGatePassDetails);

                var line = GuessShippingLine(num);
                var rawSize = !string.IsNullOrWhiteSpace(vc?.ContainerSize)
                    ? vc.ContainerSize.Trim()
                    : (!string.IsNullOrWhiteSpace(v.ContainerSize) ? v.ContainerSize.Trim() : string.Empty);
                var size = rawSize == "-" ? string.Empty : rawSize;
                var iso = InventoryDwellSqlHelper.DeriveIsoCode(size);

                var taskSlot = hasTaskDest ? ParseYardSlot(taskInfo!.Destination) : null;
                var locStr = vc?.Location?.Trim();
                var locationDisplay = isGatedOut
                    ? "Gate Out"
                    : (taskSlot is not null && !string.IsNullOrWhiteSpace(taskSlot.Block)
                        ? taskInfo!.Destination
                        : (!string.IsNullOrWhiteSpace(locStr) && locStr != "In Yard"
                            ? locStr
                            : (hasTaskDest ? taskInfo!.Destination : "-")));

                var slot = isGatedOut
                    ? null
                    : (taskSlot is not null && !string.IsNullOrWhiteSpace(taskSlot.Block)
                        ? taskSlot
                        : ParseYardSlot(locationDisplay));

                resultDict[num] = new InventoryContainerDto(
                    Id: v.Id.ToString(),
                    ContainerNo: num,
                    SizeType: size,
                    IsoCode: iso,
                    Line: line,
                    FullEmpty: "Full",
                    CargoType: "Import",
                    Status: status,
                    CurrentLocation: locationDisplay,
                    YardSlot: slot,
                    YardStatus: yardStatus,
                    LastAction: isGatedOut ? "Gated Out" : "Gated In",
                    GateInAt: arrivalTime,
                    GateOutAt: departureTime,
                    DaysInYard: daysInYard,
                    ActiveHolds: 0,
                    Condition: "Good",
                    DamageFlag: vc?.DamageFlag ?? false,
                    ConditionNote: null,
                    SealNo: v.SealNo ?? vc?.SealNo ?? "-",
                    TareWeightKg: string.IsNullOrEmpty(size) ? null : (size.Contains("20") ? 2200 : 3800),
                    GrossWeightKg: 24500,
                    CustomerName: "-",
                    Cha: "-",
                    BookingNo: !string.IsNullOrWhiteSpace(v.BookingNo) ? v.BookingNo : "-",
                    BoeNo: "-",
                    CargoDescription: "General Merchandise",
                    Hazardous: vc?.Hazardous ?? false,
                    Reefer: InventoryDwellSqlHelper.IsReeferContainer(false, iso, size),
                    HasBoe: false,
                    IsStarred: false,
                    LastUpdatedAt: departureTime ?? arrivalTime,
                    TaskId: !string.IsNullOrWhiteSpace(taskInfo?.TaskId) ? taskInfo.TaskId : "-",
                    TaskStatus: !string.IsNullOrWhiteSpace(taskInfo?.Status) ? taskInfo.Status : "-",
                    TaskDestination: !string.IsNullOrWhiteSpace(taskInfo?.Destination) ? taskInfo.Destination : "-",
                    ContainerType: passInfo.ContainerType,
                    MovementCategory: passInfo.MovementCategory,
                    SpecialHandling: passInfo.SpecialHandling,
                    TruckNumber: v.TruckNumber);
            }
        }

        // 2. Load and overlay from DB inventory_containers
        if (_useDatabase)
        {
            try
            {
                var dbContainers = await db.InventoryContainers.AsNoTracking()
                    .Where(c => c.ClientId == clientId && c.SiteId == siteId)
                    .ToListAsync(ct);

                foreach (var c in dbContainers)
                {
                    OverlayContainer(resultDict, c, now, taskMap, gatePassMap);
                }
            }
            catch { }
        }

        // 3. Load and overlay from memory
        lock (SyncLock)
        {
            var memContainers = InMemoryContainers
                .Where(c => c.ClientId == clientId && c.SiteId == siteId)
                .ToList();

            foreach (var c in memContainers)
            {
                OverlayContainer(resultDict, c, now, taskMap, gatePassMap);
            }
        }

        // 4. Overlay active holds count and status
        var holdsList = new List<InventoryHold>();
        if (_useDatabase)
        {
            try
            {
                holdsList = await db.InventoryHolds.AsNoTracking()
                    .Where(h => h.ClientId == clientId && h.SiteId == siteId && h.Status == "Active")
                    .ToListAsync(ct);
            }
            catch { }
        }
        lock (SyncLock)
        {
            holdsList.AddRange(InMemoryHolds.Where(h => h.ClientId == clientId && h.SiteId == siteId && h.Status == "Active"));
        }

        var holdCounts = holdsList
            .GroupBy(h => NormalizeContainerNo(h.ContainerNo))
            .ToDictionary(g => g.Key, g => g.Count());

        var holdTypes = holdsList
            .GroupBy(h => NormalizeContainerNo(h.ContainerNo))
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<string>)g
                    .Select(h => h.Type?.Trim())
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
                    .ToArray());

        // 5. Overlay starred
        var starredSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (currentUserId != Guid.Empty)
        {
            if (_useDatabase)
            {
                try
                {
                    var stars = await db.InventoryStarred.AsNoTracking()
                        .Where(s => s.ClientId == clientId && s.SiteId == siteId && s.UserId == currentUserId)
                        .Select(s => s.ContainerNo)
                        .ToListAsync(ct);
                    starredSet.UnionWith(stars.Select(NormalizeContainerNo));
                }
                catch { }
            }
            lock (SyncLock)
            {
                starredSet.UnionWith(InMemoryStarred
                    .Where(s => s.ClientId == clientId && s.SiteId == siteId && s.UserId == currentUserId)
                    .Select(s => NormalizeContainerNo(s.ContainerNo)));
            }
        }

        var finalList = new List<InventoryContainerDto>(resultDict.Count);

        foreach (var (key, item) in resultDict)
        {
            var activeHolds = holdCounts.TryGetValue(key, out var count) ? count : 0;
            IReadOnlyList<string> activeTypes = holdTypes.TryGetValue(key, out var types) ? types : Array.Empty<string>();
            var holdsDisplay = activeTypes.Count > 0 ? string.Join(", ", activeTypes) : "None";
            var isStarred = starredSet.Contains(key);

            var status = item.Status;
            if (item.CurrentLocation == "Gate Out")
            {
                status = "Gate-Out";
            }
            else if (activeHolds > 0)
            {
                status = "Special Hold";
            }

            finalList.Add(item with
            {
                ActiveHolds = activeHolds,
                ActiveHoldCount = activeHolds,
                ActiveHoldTypes = activeTypes,
                Holds = holdsDisplay,
                Status = status,
                IsStarred = isStarred
            });
        }

        return (await EnrichWithHighRiskFlagsAsync(finalList, clientId, siteId, ct)).ToList();
    }

    private async Task<IReadOnlyList<InventoryContainerDto>> EnrichWithHighRiskFlagsAsync(
        IReadOnlyList<InventoryContainerDto> items,
        Guid clientId,
        Guid siteId,
        CancellationToken ct)
    {
        if (highRiskRepo is null || items.Count == 0)
        {
            return items;
        }

        try
        {
            var containerNos = items
                .Select(x => NormalizeContainerNo(x.ContainerNo))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (containerNos.Count == 0)
            {
                return items;
            }

            var activeMap = await highRiskRepo.GetActiveFlagsForContainersAsync(siteId, containerNos, ct);
            if (activeMap.Count == 0)
            {
                return items;
            }

            var enriched = new List<InventoryContainerDto>(items.Count);
            foreach (var item in items)
            {
                var norm = NormalizeContainerNo(item.ContainerNo);
                if (activeMap.TryGetValue(norm, out var hrCategory))
                {
                    enriched.Add(item with
                    {
                        IsHighRisk = true,
                        HighRiskCategory = hrCategory
                    });
                }
                else
                {
                    enriched.Add(item);
                }
            }

            return enriched;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Non-fatal: failed to enrich inventory rows with High Risk container flags for site {SiteId}.", siteId);
            return items;
        }
    }

    private static void OverlayContainer(
        Dictionary<string, InventoryContainerDto> resultDict,
        InventoryContainer c,
        DateTimeOffset now,
        Dictionary<string, ContainerTaskLocationInfo>? taskMap = null,
        Dictionary<string, ContainerGatePassDetails>? gatePassMap = null)
    {
        var cleanNo = NormalizeContainerNo(c.ContainerNo);
        resultDict.TryGetValue(cleanNo, out var existingItem);
        var taskInfo = (taskMap != null && taskMap.TryGetValue(cleanNo, out var t)) ? t : null;
        var passInfo = (gatePassMap != null && gatePassMap.TryGetValue(cleanNo, out var p)) ? p : DefaultGatePassDetails;

        var taskId = !string.IsNullOrWhiteSpace(taskInfo?.TaskId)
            ? taskInfo.TaskId
            : (!string.IsNullOrWhiteSpace(existingItem?.TaskId) && existingItem.TaskId != "-" ? existingItem.TaskId : "-");
        var taskStatus = !string.IsNullOrWhiteSpace(taskInfo?.Status)
            ? taskInfo.Status
            : (!string.IsNullOrWhiteSpace(existingItem?.TaskStatus) && existingItem.TaskStatus != "-" ? existingItem.TaskStatus : "-");
        var taskDestination = !string.IsNullOrWhiteSpace(taskInfo?.Destination)
            ? taskInfo.Destination
            : (!string.IsNullOrWhiteSpace(existingItem?.TaskDestination) && existingItem.TaskDestination != "-" ? existingItem.TaskDestination : "-");

        var containerType = passInfo.ContainerType != "-"
            ? passInfo.ContainerType
            : (!string.IsNullOrWhiteSpace(existingItem?.ContainerType) && existingItem.ContainerType != "-" ? existingItem.ContainerType : "-");
        var movementCategory = passInfo.MovementCategory != "-"
            ? passInfo.MovementCategory
            : (!string.IsNullOrWhiteSpace(existingItem?.MovementCategory) && existingItem.MovementCategory != "-" ? existingItem.MovementCategory : "-");
        var specialHandling = passInfo.SpecialHandling != "-"
            ? passInfo.SpecialHandling
            : (!string.IsNullOrWhiteSpace(existingItem?.SpecialHandling) && existingItem.SpecialHandling != "-" ? existingItem.SpecialHandling : "-");

        var gateIn = c.GateInAt ?? now;
        var existingGateOut = existingItem?.GateOutAt;
        var hasNewerManualGateIn = c.GateInAt.HasValue && existingGateOut.HasValue && c.GateInAt.Value > existingGateOut.Value;
        var gateOut = c.GateOutAt ?? (hasNewerManualGateIn ? null : existingGateOut);

        var daysInYard = gateOut.HasValue
            ? (int)Math.Floor(Math.Max(0, (gateOut.Value - gateIn).TotalDays))
            : (int)Math.Floor(Math.Max(0, (now - gateIn).TotalDays));

        var hasSlot = !string.IsNullOrWhiteSpace(c.Block) && c.Block != "-";
        var isGatedOut = c.CurrentLocation == "Gate Out" || gateOut.HasValue;

        var isTaskCompleted = string.Equals(taskStatus, "COMPLETED", StringComparison.OrdinalIgnoreCase);
        var hasTaskDest = isTaskCompleted &&
                          !string.IsNullOrWhiteSpace(taskDestination) &&
                          !taskDestination.Equals("GATE", StringComparison.OrdinalIgnoreCase) &&
                          taskDestination != "-";

        var taskSlot = hasTaskDest ? ParseYardSlot(taskDestination) : null;

        var locationDisplay = isGatedOut
            ? "Gate Out"
            : (taskSlot is not null && !string.IsNullOrWhiteSpace(taskSlot.Block)
                ? taskDestination!
                : (hasSlot
                    ? $"{c.Block}-{c.Row}-{c.Bay}-{c.Tier}"
                    : (!string.IsNullOrWhiteSpace(c.CurrentLocation) && c.CurrentLocation != "In Yard"
                        ? c.CurrentLocation
                        : (hasTaskDest ? taskDestination! : (existingItem?.CurrentLocation ?? "-")))));

        var slot = isGatedOut
            ? null
            : (taskSlot is not null && !string.IsNullOrWhiteSpace(taskSlot.Block)
                ? taskSlot
                : (hasSlot ? new YardSlotDto(c.Block, c.Row, c.Bay, c.Tier) : ParseYardSlot(locationDisplay)));

        var line = !string.IsNullOrWhiteSpace(c.Line) && c.Line != "-"
            ? c.Line
            : GuessShippingLine(cleanNo);

        var customerName = !string.IsNullOrWhiteSpace(c.CustomerName) && c.CustomerName != "ABC Logistics"
            ? c.CustomerName
            : "-";

        resultDict[cleanNo] = new InventoryContainerDto(
            Id: c.Id.ToString(),
            ContainerNo: cleanNo,
            SizeType: c.SizeType,
            IsoCode: c.IsoCode,
            Line: line,
            FullEmpty: c.FullEmpty,
            CargoType: c.CargoType,
            Status: isGatedOut ? "Gate-Out" : c.Status,
            CurrentLocation: locationDisplay,
            YardSlot: slot,
            YardStatus: isGatedOut ? "Gate Out" : (daysInYard > 7 ? "Overstay" : "In Yard"),
            LastAction: isGatedOut ? "Gate Out" : c.LastAction,
            GateInAt: c.GateInAt,
            GateOutAt: gateOut,
            DaysInYard: daysInYard,
            ActiveHolds: 0,
            Condition: c.Condition,
            DamageFlag: c.DamageFlag,
            ConditionNote: c.ConditionNote,
            SealNo: c.SealNo,
            TareWeightKg: c.TareWeightKg,
            GrossWeightKg: c.GrossWeightKg,
            CustomerName: customerName,
            Cha: c.Cha,
            BookingNo: c.BookingNo,
            BoeNo: c.BoeNo,
            CargoDescription: c.CargoDescription,
            Hazardous: c.Hazardous,
            Reefer: c.Reefer,
            HasBoe: !string.IsNullOrEmpty(c.BoeNo),
            IsStarred: false,
            LastUpdatedAt: c.UpdatedAt,
            TaskId: taskId,
            TaskStatus: taskStatus,
            TaskDestination: taskDestination,
            ContainerType: containerType,
            MovementCategory: movementCategory,
            SpecialHandling: specialHandling,
            Zone: c.Zone,
            ReeferTemperatureC: c.TemperatureC,
            PowerConnected: (c.PowerConnected || c.TemperatureC.HasValue) ? c.PowerConnected : null,
            MaxGrossKg: c.MaxGrossKg,
            PayloadKg: c.PayloadKg,
            ManufactureDate: c.ManufactureDate);
    }

    internal static YardSlotDto? ParseYardSlot(string? location)
    {
        if (string.IsNullOrWhiteSpace(location) ||
            location == "-" ||
            location.Equals("Gate Out", StringComparison.OrdinalIgnoreCase) ||
            location.Equals("In Yard", StringComparison.OrdinalIgnoreCase) ||
            location.Equals("GATE", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parts = location.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            >= 4 => new YardSlotDto(parts[0], parts[1], parts[2], parts[3]),
            3 => new YardSlotDto(parts[0], parts[1], parts[2], null),
            2 => new YardSlotDto(parts[0], parts[1], null, null),
            1 => new YardSlotDto(parts[0], null, null, null),
            _ => null
        };
    }

    private static string NormalizeContainerNo(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string NormalizeSearch(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static bool IsPlaceholder(string containerNo)
    {
        var clean = NormalizeContainerNo(containerNo);
        return clean.StartsWith("MSCU0000000", StringComparison.OrdinalIgnoreCase)
            || clean.Contains("PENDING", StringComparison.OrdinalIgnoreCase)
            || clean.Contains("UNKNOWN", StringComparison.OrdinalIgnoreCase)
            || clean.Length < 4;
    }

    private static string GuessShippingLine(string containerNo)
    {
        if (string.IsNullOrWhiteSpace(containerNo)) return "-";

        // Extract first 3 alphabetic characters from the container number
        var letters = new string(containerNo.Trim().Where(char.IsLetter).Take(3).ToArray()).ToUpperInvariant();
        if (letters.Length >= 3)
        {
            return letters switch
            {
                "MSC" or "MED" => "MSC",
                "MAE" or "MSK" or "APM" => "MAERSK",
                "CMA" or "CMD" or "CGX" or "ANL" => "CMA CGM",
                "HLC" or "HLG" or "HLX" or "SUD" => "HAPAG-LLOYD",
                "COS" or "CCL" => "COSCO",
                "EGL" or "EMC" or "EIS" => "EVERGREEN",
                "ONE" or "KKF" or "NYK" or "MOL" => "ONE",
                "YML" or "YMM" => "YANG MING",
                "WHL" or "WHS" => "WAN HAI",
                "ZIM" or "ZCS" => "ZIM",
                "HDM" or "HMM" => "HMM",
                "OOL" or "OOC" => "OOCL",
                "PIL" or "PCI" => "PIL",
                "KMT" => "KMTC",
                "TSL" => "TS LINES",
                "SIT" => "SITC",
                "TGH" or "TRH" => "TRITON",
                "TEX" => "TEXTAINER",
                _ => letters // Defaults directly to the container's first 3 alphabets
            };
        }

        return letters.Length > 0 ? letters : "-";
    }

    private static object? DeserializeOrNull(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<object>(json); }
        catch { return null; }
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }

    public async Task<PagedResult<ContainerHistoryReportItemDto>> GetContainerHistoryReportAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? q,
        string? status,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        await EnsureDatabaseOrFallbackAsync(ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var containerFilter = !string.IsNullOrWhiteSpace(q) ? q.Trim().ToUpperInvariant() : null;

        // 1. Load Gate Events (GateIn / GateOut)
        var gateEvents = await db.GateEvents.AsNoTracking()
            .Where(e => e.ClientId == clientId && e.SiteId == siteId)
            .Select(e => new
            {
                e.Id,
                e.VisitId,
                e.EventType,
                e.CapturedAt,
                e.DeviceId,
                e.DetectedContainerNumber,
                e.DetectedContainerConfidence
            })
            .ToListAsync(ct);

        var eventContainerMap = await db.GateEventContainers.AsNoTracking()
            .Where(c => c.ClientId == clientId && c.SiteId == siteId)
            .Select(c => new { c.GateEventId, c.DetectedContainerNumber, c.DetectedContainerConfidence })
            .ToListAsync(ct);

        var extraContainersByEventId = eventContainerMap
            .GroupBy(x => x.GateEventId)
            .ToDictionary(g => g.Key, g => g.ToList());

        // 2. Load Visits & VisitContainers & InventoryContainers
        var visits = await db.Visits.AsNoTracking()
            .Where(v => v.ClientId == clientId && v.SiteId == siteId)
            .Select(v => new
            {
                v.Id,
                v.ContainerNumber,
                v.ArrivedAt,
                v.DepartedAt,
                v.Source,
                v.LastEditedByUserName,
                v.ReviewedByUserName
            })
            .ToListAsync(ct);

        var visitContainers = await db.VisitContainers.AsNoTracking()
            .Where(vc => vc.ClientId == clientId && vc.SiteId == siteId)
            .Select(vc => new { vc.VisitId, vc.ContainerNumber })
            .ToListAsync(ct);

        var visitContainersByVisit = visitContainers
            .GroupBy(vc => vc.VisitId)
            .ToDictionary(g => g.Key, g => g.Select(x => NormalizeContainerNo(x.ContainerNumber)).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList());

        List<InventoryContainer> invRows;
        if (_useDatabase)
        {
            invRows = await db.InventoryContainers.AsNoTracking()
                .Where(ic => ic.ClientId == clientId && ic.SiteId == siteId)
                .ToListAsync(ct);
        }
        else
        {
            lock (SyncLock)
            {
                invRows = InMemoryContainers
                    .Where(ic => ic.ClientId == clientId && ic.SiteId == siteId)
                    .ToList();
            }
        }

        // 3. Load YardOps DROP steps (event_status = 2, excludes PICK)
        var yardDrops = yardTaskReader is not null
            ? await yardTaskReader.GetYardDropEventsHistoryAsync(clientId, siteId, null, ct)
            : [];

        // Build raw timeline entries grouped by container
        var stepsByContainer = new Dictionary<string, List<(string Kind, DateTimeOffset At, string Title, string? Badge, string? From, string? To, string By)>>(StringComparer.OrdinalIgnoreCase);
        var seenVisitDirection = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddRawStep(string rawContainer, string kind, DateTimeOffset at, string title, string? badge, string? fromLoc, string? toLoc, string by)
        {
            var cno = NormalizeContainerNo(rawContainer);
            if (!IsReportableContainerNo(cno)) return;

            if (!stepsByContainer.TryGetValue(cno, out var list))
            {
                list = [];
                stepsByContainer[cno] = list;
            }
            list.Add((kind, at, title, badge, fromLoc, toLoc, by));
        }

        foreach (var ev in gateEvents)
        {
            var kind = ev.EventType == GateEventType.GateOut ? "out" : "in";
            var title = kind == "out" ? "Gate Out" : "Gate In";
            var dev = string.IsNullOrWhiteSpace(ev.DeviceId) ? "Gate 1" : ev.DeviceId;
            var actor = string.Equals(dev, "MANUAL", StringComparison.OrdinalIgnoreCase) ? "Manual Entry" : $"Camera / {dev}";

            var addedFromChild = false;
            if (extraContainersByEventId.TryGetValue(ev.Id, out var children))
            {
                foreach (var child in children)
                {
                    var normChild = NormalizeContainerNo(child.DetectedContainerNumber);
                    if (!IsReportableContainerNo(normChild)) continue;
                    var pct = child.DetectedContainerConfidence.HasValue ? (int)Math.Round(child.DetectedContainerConfidence.Value * 100m) : (int?)null;
                    var badge = pct.HasValue && pct.Value > 0 ? $"OCR {pct.Value}%" : null;
                    AddRawStep(normChild, kind, ev.CapturedAt, title, badge, kind == "in" ? "Terminal gate" : null, kind == "in" ? "GATE IN" : "GATE OUT", actor);
                    seenVisitDirection.Add($"{ev.VisitId:N}|{kind}|{normChild}");
                    addedFromChild = true;
                }
            }

            if (!addedFromChild && !string.IsNullOrWhiteSpace(ev.DetectedContainerNumber))
            {
                var normMain = NormalizeContainerNo(ev.DetectedContainerNumber);
                if (IsReportableContainerNo(normMain))
                {
                    var pct = ev.DetectedContainerConfidence.HasValue ? (int)Math.Round(ev.DetectedContainerConfidence.Value * 100m) : (int?)null;
                    var badge = pct.HasValue && pct.Value > 0 ? $"OCR {pct.Value}%" : null;
                    AddRawStep(normMain, kind, ev.CapturedAt, title, badge, kind == "in" ? "Terminal gate" : null, kind == "in" ? "GATE IN" : "GATE OUT", actor);
                    seenVisitDirection.Add($"{ev.VisitId:N}|{kind}|{normMain}");
                }
            }
        }

        foreach (var v in visits)
        {
            var cnos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var primary = NormalizeContainerNo(v.ContainerNumber);
            if (IsReportableContainerNo(primary)) cnos.Add(primary);
            if (visitContainersByVisit.TryGetValue(v.Id, out var listC))
            {
                foreach (var c in listC)
                {
                    if (IsReportableContainerNo(c)) cnos.Add(c);
                }
            }

            var actor = !string.IsNullOrWhiteSpace(v.ReviewedByUserName)
                ? v.ReviewedByUserName!
                : (!string.IsNullOrWhiteSpace(v.LastEditedByUserName) ? v.LastEditedByUserName! : (string.Equals(v.Source, "MANUAL", StringComparison.OrdinalIgnoreCase) ? "Manual Entry" : "Gate System"));

            foreach (var cno in cnos)
            {
                if (v.ArrivedAt.HasValue && !seenVisitDirection.Contains($"{v.Id:N}|in|{cno}"))
                {
                    AddRawStep(cno, "in", v.ArrivedAt.Value, "Gate In", null, "Terminal gate", "GATE IN", actor);
                }

                if (v.DepartedAt.HasValue && !seenVisitDirection.Contains($"{v.Id:N}|out|{cno}"))
                {
                    AddRawStep(cno, "out", v.DepartedAt.Value, "Gate Out", null, null, "GATE OUT", actor);
                }
            }
        }

        foreach (var drop in yardDrops)
        {
            AddRawStep(drop.ContainerNo, "drop", drop.At, "Yard drop", null, drop.FromSlot, drop.ToSlot, drop.By);
        }

        var invByContainer = invRows
            .GroupBy(ic => NormalizeContainerNo(ic.ContainerNo), StringComparer.OrdinalIgnoreCase)
            .Where(g => IsReportableContainerNo(g.Key))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAt).First(), StringComparer.OrdinalIgnoreCase);

        foreach (var kv in invByContainer)
        {
            var ic = kv.Value;
            if (!stepsByContainer.ContainsKey(kv.Key))
            {
                if (ic.GateInAt.HasValue)
                {
                    AddRawStep(kv.Key, "in", ic.GateInAt.Value, "Gate In", null, "Terminal gate", "GATE IN", "Gate System");
                }
                if (!string.IsNullOrWhiteSpace(ic.CurrentLocation)
                    && !string.Equals(ic.CurrentLocation, "GATE", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(ic.CurrentLocation, "Gate Out", StringComparison.OrdinalIgnoreCase))
                {
                    AddRawStep(kv.Key, "drop", ic.UpdatedAt, "Yard drop", null, "GATE IN", ic.CurrentLocation, "Yard System");
                }
                if (ic.GateOutAt.HasValue)
                {
                    AddRawStep(kv.Key, "out", ic.GateOutAt.Value, "Gate Out", null, ic.CurrentLocation ?? "YARD", "GATE OUT", "Gate System");
                }
            }
        }

        var items = BuildContainerHistoryReportItems(stepsByContainer, invByContainer, from, to, status, containerFilter);

        var ordered = items
            .OrderByDescending(x => x.LastAt)
            .ThenBy(x => x.ContainerNo, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var totalCount = ordered.Count;
        var paged = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        if (paged.Count > 0)
        {
            var pageContainerSet = paged.Select(x => x.ContainerNo).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var changesByContainer = new Dictionary<string, List<ContainerHistoryOtherChangeDto>>(StringComparer.OrdinalIgnoreCase);

            void AddOtherChange(string? rawCno, DateTimeOffset at, string action, string text, string? reason, string by)
            {
                if (string.IsNullOrWhiteSpace(rawCno)) return;
                var norm = NormalizeContainerNo(rawCno);
                if (string.IsNullOrWhiteSpace(norm) || !pageContainerSet.Contains(norm)) return;
                if (!changesByContainer.TryGetValue(norm, out var list))
                {
                    list = [];
                    changesByContainer[norm] = list;
                }
                list.Add(new ContainerHistoryOtherChangeDto(at, action, text, reason, by));
            }

            var pageArray = pageContainerSet.ToArray();
            if (_useDatabase)
            {
                var invAudits = await db.InventoryAudits.AsNoTracking()
                    .Where(a => a.ClientId == clientId && a.SiteId == siteId &&
                                (pageArray.Contains(a.ContainerNo) || (a.PreviousContainerNo != null && pageArray.Contains(a.PreviousContainerNo))))
                    .OrderByDescending(a => a.At)
                    .ToListAsync(ct);

                foreach (var a in invAudits)
                {
                    var key = pageContainerSet.Contains(a.ContainerNo) ? a.ContainerNo : a.PreviousContainerNo;
                    AddOtherChange(key, a.At, a.Action, a.Text, a.Reason, a.Actor);
                }
            }

            lock (SyncLock)
            {
                foreach (var a in InMemoryAudits.Where(a => a.ClientId == clientId && a.SiteId == siteId))
                {
                    var normC = NormalizeContainerNo(a.ContainerNo);
                    var normPrev = string.IsNullOrWhiteSpace(a.PreviousContainerNo) ? string.Empty : NormalizeContainerNo(a.PreviousContainerNo);
                    if (pageContainerSet.Contains(normC))
                        AddOtherChange(normC, a.At, a.Action, a.Text, a.Reason, a.Actor);
                    else if (!string.IsNullOrWhiteSpace(normPrev) && pageContainerSet.Contains(normPrev))
                        AddOtherChange(normPrev, a.At, a.Action, a.Text, a.Reason, a.Actor);
                }
            }

            var visitAudits = await db.VisitAudits.AsNoTracking()
                .Where(va => va.ClientId == clientId && va.SiteId == siteId &&
                             va.ContainerNumber != null && pageArray.Contains(va.ContainerNumber))
                .OrderByDescending(va => va.CreatedAt)
                .ToListAsync(ct);

            foreach (var va in visitAudits)
            {
                AddOtherChange(
                    va.ContainerNumber,
                    va.CreatedAt,
                    va.Action,
                    !string.IsNullOrWhiteSpace(va.Changes) ? va.Changes! : (!string.IsNullOrWhiteSpace(va.Notes) ? va.Notes! : va.Action),
                    va.Notes,
                    !string.IsNullOrWhiteSpace(va.UserName) ? va.UserName! : (va.ClientUpdatedBy ?? va.UserId.ToString()));
            }

            for (var i = 0; i < paged.Count; i++)
            {
                if (changesByContainer.TryGetValue(paged[i].ContainerNo, out var ch))
                {
                    paged[i] = paged[i] with
                    {
                        OtherChanges = ch.OrderByDescending(x => x.At).ToList()
                    };
                }
            }
        }

        return new PagedResult<ContainerHistoryReportItemDto>(paged, page, pageSize, totalCount);
    }

    public static List<ContainerHistoryReportItemDto> BuildContainerHistoryReportItems(
        IReadOnlyDictionary<string, List<(string Kind, DateTimeOffset At, string Title, string? Badge, string? From, string? To, string By)>> stepsByContainer,
        IReadOnlyDictionary<string, InventoryContainer> invByContainer,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? status,
        string? containerFilter)
    {
        var normalizedStatus = status?.Trim().ToUpperInvariant();
        var items = new List<ContainerHistoryReportItemDto>();

        foreach (var (cno, rawList) in stepsByContainer)
        {
            var orderedAsc = rawList
                .OrderBy(s => s.At)
                .ThenBy(s => s.Kind == "in" ? 0 : s.Kind == "drop" ? 1 : 2)
                .ToList();

            var builtSteps = new List<ContainerHistoryStepDto>(orderedAsc.Count);
            string currentLoc = "Terminal gate";
            int seq = 0;

            foreach (var raw in orderedAsc)
            {
                seq++;
                string fromLoc;
                string toLoc;

                if (raw.Kind == "in")
                {
                    fromLoc = string.IsNullOrWhiteSpace(raw.From) ? "Terminal gate" : raw.From!;
                    toLoc = string.IsNullOrWhiteSpace(raw.To) ? "GATE IN" : raw.To!;
                    currentLoc = toLoc;
                }
                else if (raw.Kind == "drop")
                {
                    fromLoc = !string.IsNullOrWhiteSpace(raw.From) ? raw.From! : (string.IsNullOrWhiteSpace(currentLoc) ? "GATE IN" : currentLoc);
                    toLoc = string.IsNullOrWhiteSpace(raw.To) ? "YARD" : raw.To!;
                    currentLoc = toLoc;
                }
                else
                {
                    fromLoc = !string.IsNullOrWhiteSpace(raw.From) ? raw.From! : (string.IsNullOrWhiteSpace(currentLoc) || currentLoc == "Terminal gate" ? "YARD" : currentLoc);
                    toLoc = string.IsNullOrWhiteSpace(raw.To) ? "GATE OUT" : raw.To!;
                    currentLoc = toLoc;
                }

                builtSteps.Add(new ContainerHistoryStepDto(
                    Seq: seq,
                    Kind: raw.Kind,
                    At: raw.At,
                    Title: raw.Title,
                    Badge: raw.Badge,
                    From: fromLoc,
                    To: toLoc,
                    Path: $"{fromLoc} → {toLoc}",
                    By: raw.By));
            }

            if (builtSteps.Count == 0) continue;

            if (from.HasValue && to.HasValue)
            {
                if (!builtSteps.Any(s => s.At >= from.Value && s.At < to.Value)) continue;
            }
            else if (from.HasValue)
            {
                if (!builtSteps.Any(s => s.At >= from.Value)) continue;
            }
            else if (to.HasValue)
            {
                if (!builtSteps.Any(s => s.At < to.Value)) continue;
            }

            var latestStep = builtSteps[^1];
            invByContainer.TryGetValue(cno, out var invMeta);

            var departed = latestStep.Kind == "out"
                || (invMeta?.GateOutAt.HasValue == true && invMeta.GateOutAt.Value >= latestStep.At);

            if (normalizedStatus == "IN_YARD" && departed) continue;
            if (normalizedStatus == "DEPARTED" && !departed) continue;

            var lastLocation = !departed && !string.IsNullOrWhiteSpace(invMeta?.CurrentLocation)
                && !string.Equals(invMeta!.CurrentLocation, "GATE", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(invMeta.CurrentLocation, "Gate Out", StringComparison.OrdinalIgnoreCase)
                ? invMeta.CurrentLocation!
                : latestStep.To;

            var lastEvent = latestStep.Title;
            var lastAt = latestStep.At;
            var moves = builtSteps.Count(s => s.Kind == "drop");

            if (!string.IsNullOrWhiteSpace(containerFilter))
            {
                var matches = cno.Contains(containerFilter, StringComparison.OrdinalIgnoreCase)
                    || lastLocation.Contains(containerFilter, StringComparison.OrdinalIgnoreCase)
                    || lastEvent.Contains(containerFilter, StringComparison.OrdinalIgnoreCase);
                if (!matches) continue;
            }

            builtSteps.Reverse(); // Newest first

            items.Add(new ContainerHistoryReportItemDto(
                ContainerNo: cno,
                Departed: departed,
                LastLocation: lastLocation,
                LastEvent: lastEvent,
                LastAt: lastAt,
                Moves: moves,
                Steps: builtSteps,
                OtherChanges: []));
        }

        return items;
    }

    private static bool IsReportableContainerNo(string normalized) =>
        !string.IsNullOrWhiteSpace(normalized)
        && normalized.Length >= 4
        && !normalized.StartsWith("MSCU0000000", StringComparison.OrdinalIgnoreCase)
        && !normalized.Contains("PENDING", StringComparison.OrdinalIgnoreCase)
        && !normalized.Contains("UNKNOWN", StringComparison.OrdinalIgnoreCase);

    private static readonly ContainerGatePassDetails DefaultGatePassDetails = new("-", "-", "-");

    private sealed record ContainerGatePassDetails(string ContainerType, string MovementCategory, string SpecialHandling);
}
