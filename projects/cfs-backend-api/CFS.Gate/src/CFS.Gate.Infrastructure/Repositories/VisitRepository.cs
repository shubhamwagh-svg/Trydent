using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Reports.Dto;
using CFS.Gate.Application.Visits;
using CFS.Gate.Application.Visits.Dto;
using GateCountsDto = CFS.Gate.Application.GateEvents.Dto.GateCountsDto;
using GateCountsSeriesPointDto = CFS.Gate.Application.GateEvents.Dto.GateCountsSeriesPointDto;
using GateCountsSeriesResponse = CFS.Gate.Application.GateEvents.Dto.GateCountsSeriesResponse;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Infrastructure.Data;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CFS.Gate.Infrastructure.Repositories;

public sealed class VisitRepository(
    GateDbContext db,
    IYardTaskLocationReader? yardTaskReader = null,
    ICrossServiceAlertReader? alertReader = null) : IVisitRepository
{
    public Task<Visit?> GetForUpdateAsync(
        Guid clientId,
        Guid siteId,
        string visitNumber,
        CancellationToken ct)
    {
        var isGuid = Guid.TryParse(visitNumber, out var visitGuid);
        return db.Visits
            .Include(x => x.Containers)
            .Include(x => x.Events)
                .ThenInclude(x => x.Containers)
            .Include(x => x.Events)
                .ThenInclude(x => x.Images)
            .Include(x => x.Audits)
            .SingleOrDefaultAsync(
                x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && (x.VisitNumber == visitNumber || (isGuid && x.Id == visitGuid)),
                ct);
    }

    public Task<Visit?> GetVisitByEventIdAsync(
        Guid clientId,
        Guid siteId,
        Guid eventId,
        CancellationToken ct) =>
        db.Visits
            .Include(x => x.Containers)
            .Include(x => x.Events)
            .ThenInclude(x => x.Containers)
            .Include(x => x.Events)
            .ThenInclude(x => x.Images)
            .SingleOrDefaultAsync(
                x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && x.Events.Any(e => e.Id == eventId),
                ct);

    public Task<GateEvent?> GetEventAsync(
        Guid clientId,
        Guid siteId,
        string visitNumber,
        GateEventType eventType,
        CancellationToken ct) =>
        db.GateEvents
            .Include(x => x.Containers)
            .Include(x => x.Images)
            .SingleOrDefaultAsync(
                x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && x.EventType == eventType
                     && db.Visits.Any(v =>
                         v.Id == x.VisitId
                         && v.VisitNumber == visitNumber
                         && v.ClientId == clientId
                         && v.SiteId == siteId),
                ct);

    public Task<GateEvent?> GetEventBySourceIdAsync(
        Guid clientId,
        Guid siteId,
        string sourceEventId,
        CancellationToken ct) =>
        db.GateEvents
            .Include(x => x.Containers)
            .Include(x => x.Images)
            .SingleOrDefaultAsync(
                x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && x.SourceEventId == sourceEventId,
                ct);

    public Task<VisitDetailsDto?> GetDetailsAsync(
        Guid clientId,
        Guid siteId,
        string visitNumber,
        CancellationToken ct) =>
        GetDetailsAsync(clientId, siteId, visitNumber, eventType: null, ct);

    internal sealed record ImageMeta(
        Guid Id,
        Guid GateEventId,
        Guid GateEventContainerId,
        ImageType ImageType,
        string CameraId,
        DateTimeOffset CapturedAt,
        string? ImageUrl,
        int SizeBytes,
        int Width,
        int Height);

    private async Task<Dictionary<Guid, IReadOnlyList<ImageMeta>>> LoadEventImagesAsync(
        IEnumerable<Guid> eventIds,
        CancellationToken ct)
    {
        var ids = eventIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        // Explicitly project image metadata so legacy bytea (image_data / sha256) blobs are never read on list/detail queries.
        var rows = await db.Images
            .AsNoTracking()
            .Where(i => ids.Contains(i.GateEventId))
            .OrderBy(i => i.CapturedAt)
            .Select(i => new ImageMeta(
                i.Id,
                i.GateEventId,
                i.GateEventContainerId,
                i.ImageType,
                i.CameraId,
                i.CapturedAt,
                i.ImageUrl,
                i.SizeBytes,
                i.Width,
                i.Height))
            .ToListAsync(ct);

        return rows
            .GroupBy(i => i.GateEventId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ImageMeta>)g.ToArray());
    }

    public async Task<VisitDetailsDto?> GetDetailsAsync(
        Guid clientId,
        Guid siteId,
        string visitNumber,
        string? eventType,
        CancellationToken ct)
    {
        var isGuid = Guid.TryParse(visitNumber, out var visitGuid);
        var visit = await db.Visits
            .AsNoTracking()
            .Include(x => x.Containers)
            .Include(x => x.Events)
                .ThenInclude(x => x.Containers)
            .Include(x => x.Audits)
            .AsSplitQuery()
            .SingleOrDefaultAsync(
                x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && (x.VisitNumber == visitNumber || (isGuid && x.Id == visitGuid)),
                ct);

        if (visit is null)
        {
            return null;
        }

        var imagesByEventId = await LoadEventImagesAsync(visit.Events.Select(e => e.Id), ct);
        var enrichment = await LoadEnrichmentBatchAsync(
            clientId,
            siteId,
            [visit],
            includeYardTasks: string.IsNullOrWhiteSpace(visit.TaskId),
            ct);
        return MapVisitDetails(visit, eventType, imagesByEventId, enrichment);
    }

    public async Task<PagedResult<VisitAuditDto>> GetAuditsAsync(
        Guid clientId,
        Guid siteId,
        string visitNumber,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var isGuid = Guid.TryParse(visitNumber, out var visitGuid);
        var visitId = await db.Visits
            .AsNoTracking()
            .Where(x => x.ClientId == clientId
                        && x.SiteId == siteId
                        && (x.VisitNumber == visitNumber || (isGuid && x.Id == visitGuid)))
            .Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(ct);

        if (!visitId.HasValue)
        {
            return new PagedResult<VisitAuditDto>([], page, pageSize, 0);
        }

        var query = db.VisitAudits
            .AsNoTracking()
            .Where(a => a.ClientId == clientId && a.SiteId == siteId && a.VisitId == visitId.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => MapAuditDto(a))
            .ToListAsync(ct);

        return new PagedResult<VisitAuditDto>(items, page, pageSize, total);
    }

    public async Task<PagedResult<GateEditAuditItemDto>> GetSiteAuditsAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        string? q,
        CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = from a in db.VisitAudits.AsNoTracking()
                    join v in db.Visits.AsNoTracking() on a.VisitId equals v.Id into vj
                    from v in vj.DefaultIfEmpty()
                    where a.ClientId == clientId && a.SiteId == siteId
                    select new
                    {
                        a.Id,
                        a.VisitId,
                        VisitNumber = v != null ? v.VisitNumber : null,
                        VisitContainer = v != null ? v.ContainerNumber : null,
                        VisitSource = v != null ? v.Source : null,
                        LatestDeviceId = db.GateEvents.AsNoTracking()
                            .Where(e => e.VisitId == a.VisitId)
                            .OrderByDescending(e => e.CapturedAt)
                            .Select(e => e.DeviceId)
                            .FirstOrDefault(),
                        LatestDirection = db.GateEvents.AsNoTracking()
                            .Where(e => e.VisitId == a.VisitId)
                            .OrderByDescending(e => e.CapturedAt)
                            .Select(e => (GateEventType?)e.EventType)
                            .FirstOrDefault(),
                        a.UserId,
                        a.UserName,
                        a.Action,
                        a.Notes,
                        a.Changes,
                        a.CreatedAt,
                        a.PreviousStatus,
                        a.NewStatus,
                        a.ContainerNumber,
                        a.ClientUpdatedBy,
                        a.Source
                    };

        if (from.HasValue)
        {
            query = query.Where(x => x.CreatedAt >= from.Value);
        }

        if (to.HasValue)
        {
            query = query.Where(x => x.CreatedAt < to.Value);
        }

        var rows = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(5000)
            .ToListAsync(ct);

        var mapped = rows.Select(r =>
        {
            var containerNo = !string.IsNullOrWhiteSpace(r.ContainerNumber)
                ? r.ContainerNumber!
                : (!string.IsNullOrWhiteSpace(r.VisitContainer) ? r.VisitContainer! : "-");

            var gateLabel = !string.IsNullOrWhiteSpace(r.LatestDeviceId)
                ? r.LatestDeviceId!
                : (r.LatestDirection == GateEventType.GateOut
                    ? "Gate Out"
                    : r.LatestDirection == GateEventType.GateIn
                        ? "Gate In"
                        : (!string.IsNullOrWhiteSpace(r.Source) ? r.Source! : (r.VisitSource ?? "Gate")));

            var (field, oldVal, newVal) = ParseVisitAuditChange(
                r.Action, r.Changes, r.Notes, r.PreviousStatus, r.NewStatus);

            var actor = !string.IsNullOrWhiteSpace(r.UserName)
                ? r.UserName!
                : (!string.IsNullOrWhiteSpace(r.ClientUpdatedBy) ? r.ClientUpdatedBy! : r.UserId.ToString());

            return new GateEditAuditItemDto(
                Id: r.Id,
                At: r.CreatedAt,
                ContainerNo: containerNo,
                Gate: gateLabel,
                Field: field,
                OldValue: oldVal,
                NewValue: newVal,
                By: actor,
                VisitId: r.VisitId,
                VisitNumber: r.VisitNumber,
                Action: r.Action,
                Notes: r.Notes,
                Changes: r.Changes);
        });

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            mapped = mapped.Where(x =>
                x.ContainerNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.Gate.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.Field.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (x.OldValue?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.NewValue?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.By.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (x.VisitNumber?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                x.Action.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (x.Notes?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var filtered = mapped.ToList();
        var total = filtered.Count;
        var pageItems = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return new PagedResult<GateEditAuditItemDto>(pageItems, page, pageSize, total);
    }

    public static (string Field, string? OldValue, string? NewValue) ParseVisitAuditChange(
        string action,
        string? changes,
        string? notes,
        string? prevStatus,
        string? newStatus)
    {
        if (!string.IsNullOrWhiteSpace(changes))
        {
            var trimmed = changes.Trim();
            if (trimmed.StartsWith('{'))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(trimmed);
                    var root = doc.RootElement;
                    if (root.ValueKind == System.Text.Json.JsonValueKind.Object)
                    {
                        if (root.TryGetProperty("field", out var fProp))
                        {
                            var f = fProp.GetString() ?? action;
                            var o = root.TryGetProperty("oldValue", out var oProp) ? oProp.ToString() :
                                    (root.TryGetProperty("old", out var oProp2) ? oProp2.ToString() : null);
                            var n = root.TryGetProperty("newValue", out var nProp) ? nProp.ToString() :
                                    (root.TryGetProperty("new", out var nProp2) ? nProp2.ToString() : null);
                            return (f, o, n);
                        }

                        foreach (var prop in root.EnumerateObject())
                        {
                            if (prop.Value.ValueKind == System.Text.Json.JsonValueKind.Object)
                            {
                                var o = prop.Value.TryGetProperty("old", out var op) ? op.ToString() :
                                        (prop.Value.TryGetProperty("from", out var fp) ? fp.ToString() : null);
                                var n = prop.Value.TryGetProperty("new", out var np) ? np.ToString() :
                                        (prop.Value.TryGetProperty("to", out var tp) ? tp.ToString() : null);
                                return (prop.Name, o, n);
                            }

                            var valStr = prop.Value.ToString();
                            var arrowIdx = valStr.IndexOf("->", StringComparison.Ordinal);
                            if (arrowIdx > 0)
                            {
                                return (prop.Name, valStr[..arrowIdx].Trim(), valStr[(arrowIdx + 2)..].Trim());
                            }
                            return (prop.Name, null, valStr);
                        }
                    }
                }
                catch { }
            }

            // Text format like "containerNumber: MSCU1 -> MSCU2" or "OLD -> NEW"
            var colonIdx = trimmed.IndexOf(':');
            var arrow = trimmed.IndexOf("->", StringComparison.Ordinal);
            if (arrow < 0) arrow = trimmed.IndexOf("→", StringComparison.Ordinal);
            if (arrow > 0)
            {
                var stepLen = trimmed.IndexOf("->", StringComparison.Ordinal) >= 0 ? 2 : 1;
                if (colonIdx > 0 && colonIdx < arrow)
                {
                    var f = trimmed[..colonIdx].Trim();
                    var o = trimmed[(colonIdx + 1)..arrow].Trim();
                    var n = trimmed[(arrow + stepLen)..].Trim();
                    return (f, o, n);
                }

                return (action, trimmed[..arrow].Trim(), trimmed[(arrow + stepLen)..].Trim());
            }

            if (!string.IsNullOrWhiteSpace(prevStatus) || !string.IsNullOrWhiteSpace(newStatus))
            {
                return ("status", prevStatus, newStatus);
            }

            return (action, null, trimmed);
        }

        if (!string.IsNullOrWhiteSpace(prevStatus) || !string.IsNullOrWhiteSpace(newStatus))
        {
            return ("status", prevStatus, newStatus);
        }

        return (action, null, notes);
    }

    private static VisitAuditDto MapAuditDto(VisitAudit a) =>
        new(
            a.Id,
            a.VisitId,
            a.UserId,
            a.UserName,
            a.Action,
            a.Notes,
            a.Changes,
            a.CreatedAt,
            a.PreviousStatus,
            a.NewStatus,
            a.ContainerNumber,
            a.ClientUpdatedAt,
            a.ClientUpdatedBy,
            a.Source);

    internal static VisitDetailsDto MapVisitDetails(
        Visit visit,
        string? eventType = null,
        IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null,
        VisitEnrichmentLookup? enrichment = null)
    {
        var hasEventTypeFilter = !string.IsNullOrWhiteSpace(eventType);
        var parsedEventType = ParseEventTypeFilter(eventType);
        var scopedEvents = hasEventTypeFilter
            ? (parsedEventType.HasValue
                ? visit.Events.Where(e => e.EventType == parsedEventType.Value).ToArray()
                : Array.Empty<GateEvent>())
            : (IReadOnlyList<GateEvent>)visit.Events;

        var containers = MapContainers(visit, scopedEvents, imagesByEventId);
        var primaryC = visit.Containers.FirstOrDefault();
        var isGateOut = parsedEventType == GateEventType.GateOut
            || (!hasEventTypeFilter && (visit.DepartedAt != null
                || visit.Events.Any(e => e.EventType == GateEventType.GateOut)
                || string.Equals(primaryC?.GateType, "GATE_OUT", StringComparison.OrdinalIgnoreCase)));
        var resolved = ResolveVisitEnrichment(visit, primaryC, isGateOut, primaryEvent: null, enrichment);

        return new VisitDetailsDto(
            visit.Id,
            visit.VisitNumber,
            visit.ContainerNumber,
            visit.ContainerNumberConfidence,
            visit.ContainerSize,
            visit.TruckNumber,
            visit.TruckNumberConfidence,
            visit.DriverName,
            visit.DriverExternalId,
            Status(visit),
            visit.ArrivedAt,
            visit.DepartedAt,
            visit.CreatedAt,
            visit.UpdatedAt,
            visit.Events
                .OrderBy(x => x.CapturedAt)
                .Select(x => MapDetailsEvent(
                    x,
                    includeImages: !hasEventTypeFilter || (parsedEventType.HasValue && x.EventType == parsedEventType.Value),
                    imagesByEventId: imagesByEventId))
                .ToArray(),
            containers,
            visit.Source ?? "OCR",
            resolved.BookingNo,
            resolved.DocsStatus,
            resolved.TaskId,
            resolved.GatePassNo,
            visit.ReviewStatus,
            visit.ReviewNotes,
            visit.ReviewedByUserId,
            visit.ReviewedAt,
            visit.SealNo ?? primaryC?.SealNo ?? resolved.SealNo,
            visit.Notes ?? primaryC?.Notes,
            primaryC?.Location ?? resolved.Location,
            primaryC?.GateType,
            primaryC?.ContainerType,
            primaryC?.ImportType,
            primaryC?.IgmNumber,
            primaryC?.ItemNumber,
            primaryC?.Hazardous ?? false,
            primaryC?.OnHold ?? false,
            primaryC?.Buffer ?? false,
            primaryC?.Machine,
            primaryC?.TrailerNumber,
            primaryC?.DamageFlag ?? false,
            visit.LastEditedByUserId,
            visit.LastEditedByUserName,
            visit.LastEditedAt,
            visit.Audits
                .OrderByDescending(x => x.CreatedAt)
                .Select(MapAuditDto)
                .ToArray(),
            string.IsNullOrWhiteSpace(visit.GateStatus) ? VisitGateRulesHelper.GateStatusActive : visit.GateStatus,
            visit.ReviewedByUserName,
            resolved.Exceptions,
            visit.DriverMobile,
            resolved.Transporter,
            resolved.ExpectedContainerNumber,
            resolved.ExpectedTruckNumber);
    }

    public async Task<Visit?> FindOpenVisitByContainerAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        CancellationToken ct)
    {
        var cleanNo = (containerNumber ?? string.Empty).Trim().ToUpperInvariant();
        return await db.Visits
            .Include(v => v.Containers)
            .Include(v => v.Events)
                .ThenInclude(e => e.Containers)
            .Include(v => v.Events)
                .ThenInclude(e => e.Images)
            .Where(v => v.ClientId == clientId && v.SiteId == siteId && v.DepartedAt == null)
            .Where(v => v.ContainerNumber == cleanNo || v.Containers.Any(c => c.ContainerNumber == cleanNo))
            .OrderByDescending(v => v.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<bool> IsContainerInYardAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        CancellationToken ct)
    {
        var cleanNo = (containerNumber ?? string.Empty).Trim().ToUpperInvariant();
        return await db.Visits
            .AsNoTracking()
            .AnyAsync(v => v.ClientId == clientId && v.SiteId == siteId && v.ArrivedAt != null && v.DepartedAt == null &&
                (v.ContainerNumber == cleanNo || v.Containers.Any(c => c.ContainerNumber == cleanNo)), ct);
    }

    public async Task<PagedResult<VisitListItemDto>> SearchAsync(
        Guid clientId,
        Guid siteId,
        VisitSearchCriteria criteria,
        CancellationToken ct)
    {
        if (criteria.EventFrom.HasValue || criteria.EventTo.HasValue)
        {
            return await SearchByEventTimeAsync(clientId, siteId, criteria, ct);
        }

        var query = ApplyVisitFilters(
            db.Visits.AsNoTracking().Where(x => x.ClientId == clientId && x.SiteId == siteId),
            db.VisitContainers.AsNoTracking(),
            clientId,
            siteId,
            criteria,
            includeCreatedByUserFilter: true,
            gateEvents: db.GateEvents.AsNoTracking());

        var parsedEventType = ParseEventTypeFilter(criteria.EventType);
        if (parsedEventType.HasValue)
        {
            var targetType = parsedEventType.Value;
            query = query.Where(x => db.GateEvents.Any(e =>
                e.VisitId == x.Id
                && e.ClientId == clientId
                && e.SiteId == siteId
                && e.EventType == targetType));
        }

        if (!string.IsNullOrWhiteSpace(criteria.ExceptionType))
        {
            var allVisits = await ApplyVisitSort(query, criteria.Sort)
                .Include(x => x.Containers)
                .Include(x => x.Events)
                .ThenInclude(x => x.Containers)
                .AsSplitQuery()
                .ToListAsync(ct);

            var allEnrichment = await LoadEnrichmentBatchAsync(clientId, siteId, allVisits, includeYardTasks: false, ct);
            var matchedVisits = new List<(Visit Visit, VisitListItemDto Item)>();
            foreach (var v in allVisits)
            {
                var dto = MapListItem(v, imagesByEventId: null, enrichment: allEnrichment);
                if (MatchesExceptionFilter(dto.Exceptions, criteria.ExceptionType))
                {
                    matchedVisits.Add((v, dto));
                }
            }

            var totalFiltered = matchedVisits.Count;
            var pagedPairs = matchedVisits
                .Skip((criteria.Page - 1) * criteria.PageSize)
                .Take(criteria.PageSize)
                .ToList();

            if (pagedPairs.Count == 0)
            {
                return new PagedResult<VisitListItemDto>([], criteria.Page, criteria.PageSize, totalFiltered);
            }

            var pageVisits = pagedPairs.Select(x => x.Visit).ToList();
            Dictionary<Guid, IReadOnlyList<ImageMeta>>? pagedImages = null;
            if (criteria.IncludeImages)
            {
                pagedImages = await LoadEventImagesAsync(pageVisits.SelectMany(v => v.Events).Select(e => e.Id), ct);
            }

            var taskEnrichment = pageVisits.Any(v => string.IsNullOrWhiteSpace(v.TaskId))
                ? await LoadEnrichmentBatchAsync(clientId, siteId, pageVisits, includeYardTasks: true, ct)
                : allEnrichment;

            var filteredItems = pageVisits
                .Select(v => MapListItem(v, pagedImages, taskEnrichment))
                .ToArray();

            return new PagedResult<VisitListItemDto>(filteredItems, criteria.Page, criteria.PageSize, totalFiltered);
        }

        var total = await query.CountAsync(ct);

        // Fetch only the requested page, then load its related containers and events.
        // Image metadata is loaded via projection without bytea LegacyData only when IncludeImages is requested.
        var visits = await ApplyVisitSort(query, criteria.Sort)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .Include(x => x.Containers)
            .Include(x => x.Events)
            .ThenInclude(x => x.Containers)
            .AsSplitQuery()
            .ToListAsync(ct);

        Dictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null;
        if (criteria.IncludeImages && visits.Count > 0)
        {
            imagesByEventId = await LoadEventImagesAsync(
                visits.SelectMany(v => v.Events).Select(e => e.Id),
                ct);
        }

        var enrichment = visits.Count > 0
            ? await LoadEnrichmentBatchAsync(clientId, siteId, visits, includeYardTasks: visits.Any(v => string.IsNullOrWhiteSpace(v.TaskId)), ct)
            : VisitEnrichmentLookup.Empty;

        var items = visits
            .Select(v => MapListItem(v, imagesByEventId, enrichment))
            .ToArray();

        return new PagedResult<VisitListItemDto>(
            items,
            criteria.Page,
            criteria.PageSize,
            total);
    }

    public async Task<VisitTabsCountsDto> GetTabCountsAsync(
        Guid clientId,
        Guid siteId,
        VisitSearchCriteria criteria,
        CancellationToken ct)
    {
        var baseCriteria = criteria with { ExceptionType = null };
        var cacheKey = string.Join('|',
            baseCriteria.VisitNumber ?? "_",
            baseCriteria.ContainerNumber ?? "_",
            baseCriteria.TruckNumber ?? "_",
            baseCriteria.Status ?? "_",
            baseCriteria.GateStatus ?? "_",
            baseCriteria.From?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_",
            baseCriteria.To?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_",
            baseCriteria.CreatedByUserId?.ToString("N") ?? "_",
            baseCriteria.EventType ?? "_",
            baseCriteria.EventFrom?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_",
            baseCriteria.EventTo?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_",
            baseCriteria.Search ?? "_",
            baseCriteria.Size ?? "_",
            baseCriteria.MinConfidence?.ToString() ?? "_",
            baseCriteria.MaxConfidence?.ToString() ?? "_");

        if (GateSiteSummaryCache.TryGet<VisitTabsCountsDto>(clientId, siteId, "tabCounts", cacheKey, out var cachedTabs)
            && cachedTabs is not null)
        {
            return cachedTabs;
        }

        List<VisitListItemDto> evaluatedItems;

        if (baseCriteria.EventFrom.HasValue || baseCriteria.EventTo.HasValue)
        {
            var eventQuery = BuildEventTimeQuery(
                db.Visits.AsNoTracking(),
                db.GateEvents.AsNoTracking(),
                db.VisitContainers.AsNoTracking(),
                clientId,
                siteId,
                baseCriteria);

            var events = await eventQuery
                .Include(e => e.Containers)
                .AsSplitQuery()
                .ToListAsync(ct);

            if (events.Count == 0)
            {
                return new VisitTabsCountsDto(0, 0, 0, new VisitExceptionsCountDto(0, 0, 0, 0, 0, 0, 0));
            }

            var visitIds = events.Select(e => e.VisitId).Distinct().ToList();
            var visitsById = (await db.Visits
                    .AsNoTracking()
                    .Where(v => v.ClientId == clientId && v.SiteId == siteId && visitIds.Contains(v.Id))
                    .Include(v => v.Containers)
                    .Include(v => v.Events)
                    .AsSplitQuery()
                    .ToListAsync(ct))
                .ToDictionary(v => v.Id);

            var enrichment = await LoadEnrichmentBatchAsync(clientId, siteId, visitsById.Values.ToList(), includeYardTasks: false, ct);
            evaluatedItems = new List<VisitListItemDto>(events.Count);
            foreach (var ev in events)
            {
                if (visitsById.TryGetValue(ev.VisitId, out var visit))
                {
                    evaluatedItems.Add(MapListItemForEvent(visit, ev, null, enrichment));
                }
            }
        }
        else
        {
            var query = ApplyVisitFilters(
                db.Visits.AsNoTracking().Where(x => x.ClientId == clientId && x.SiteId == siteId),
                db.VisitContainers.AsNoTracking(),
                clientId,
                siteId,
                baseCriteria,
                includeCreatedByUserFilter: true,
                gateEvents: db.GateEvents.AsNoTracking());

            var parsedEventType = ParseEventTypeFilter(baseCriteria.EventType);
            if (parsedEventType.HasValue)
            {
                var targetType = parsedEventType.Value;
                query = query.Where(x => db.GateEvents.Any(e =>
                    e.VisitId == x.Id
                    && e.ClientId == clientId
                    && e.SiteId == siteId
                    && e.EventType == targetType));
            }

            var visits = await query
                .Include(x => x.Containers)
                .Include(x => x.Events)
                .ThenInclude(x => x.Containers)
                .AsSplitQuery()
                .ToListAsync(ct);

            if (visits.Count == 0)
            {
                return new VisitTabsCountsDto(0, 0, 0, new VisitExceptionsCountDto(0, 0, 0, 0, 0, 0, 0));
            }

            var enrichment = await LoadEnrichmentBatchAsync(clientId, siteId, visits, includeYardTasks: false, ct);
            evaluatedItems = visits.Select(v => MapListItem(v, null, enrichment)).ToList();
        }

        var result = ComputeTabCounts(evaluatedItems);
        GateSiteSummaryCache.Set(clientId, siteId, "tabCounts", cacheKey, result, TimeSpan.FromSeconds(10));
        return result;
    }

    internal static VisitTabsCountsDto ComputeTabCounts(IReadOnlyList<VisitListItemDto> evaluatedItems)
    {
        int active = 0, pending = 0, reviewed = 0, manual = 0;
        int anyEx = 0, unmatchedOcr = 0, lowConf = 0, damaged = 0, noGatePass = 0, wrongContainer = 0, docMismatch = 0;

        foreach (var item in evaluatedItems)
        {
            if (string.Equals(item.GateStatus, VisitGateRulesHelper.GateStatusPending, StringComparison.OrdinalIgnoreCase))
                pending++;
            else if (string.Equals(item.GateStatus, VisitGateRulesHelper.GateStatusReviewed, StringComparison.OrdinalIgnoreCase))
                reviewed++;
            else if (string.Equals(item.GateStatus, VisitGateRulesHelper.GateStatusManual, StringComparison.OrdinalIgnoreCase))
                manual++;
            else
                active++;

            var exs = item.Exceptions;
            if (exs is { Count: > 0 })
            {
                anyEx++;
                if (exs.Any(e => e.Type == VisitGateRulesHelper.ExceptionUnmatchedOcr)) unmatchedOcr++;
                if (exs.Any(e => e.Type == VisitGateRulesHelper.ExceptionLowConfidence)) lowConf++;
                if (exs.Any(e => e.Type == VisitGateRulesHelper.ExceptionDamaged)) damaged++;
                if (exs.Any(e => e.Type == VisitGateRulesHelper.ExceptionNoGatePass)) noGatePass++;
                if (exs.Any(e => e.Type == VisitGateRulesHelper.ExceptionWrongContainer)) wrongContainer++;
                if (exs.Any(e => e.Type == VisitGateRulesHelper.ExceptionDocumentMismatch)) docMismatch++;
            }
        }

        return new VisitTabsCountsDto(
            evaluatedItems.Count,
            active,
            pending,
            new VisitExceptionsCountDto(anyEx, unmatchedOcr, lowConf, damaged, noGatePass, wrongContainer, docMismatch),
            reviewed,
            manual);
    }

    private async Task<PagedResult<VisitListItemDto>> SearchByEventTimeAsync(
        Guid clientId,
        Guid siteId,
        VisitSearchCriteria criteria,
        CancellationToken ct)
    {
        var eventQuery = BuildEventTimeQuery(
            db.Visits.AsNoTracking(),
            db.GateEvents.AsNoTracking(),
            db.VisitContainers.AsNoTracking(),
            clientId,
            siteId,
            criteria);

        if (!string.IsNullOrWhiteSpace(criteria.ExceptionType)
            || string.Equals(criteria.Sort, "gateStatus", StringComparison.OrdinalIgnoreCase)
            || string.Equals(criteria.Sort, "-gateStatus", StringComparison.OrdinalIgnoreCase))
        {
            var allEvents = await ApplyEventSort(eventQuery, criteria.Sort)
                .Include(e => e.Containers)
                .AsSplitQuery()
                .ToListAsync(ct);

            if (allEvents.Count == 0)
            {
                return new PagedResult<VisitListItemDto>([], criteria.Page, criteria.PageSize, 0, VisitCount: 0);
            }

            var allVisitIds = allEvents.Select(e => e.VisitId).Distinct().ToList();
            var allVisits = (await db.Visits
                    .AsNoTracking()
                    .Where(v => v.ClientId == clientId && v.SiteId == siteId && allVisitIds.Contains(v.Id))
                    .Include(v => v.Containers)
                    .Include(v => v.Events)
                    .AsSplitQuery()
                    .ToListAsync(ct))
                .ToDictionary(v => v.Id);

            var allEnrichment = await LoadEnrichmentBatchAsync(clientId, siteId, allVisits.Values.ToList(), includeYardTasks: false, ct);
            var pairs = new List<(GateEvent Event, Visit Visit, VisitListItemDto Item)>();
            foreach (var ev in allEvents)
            {
                if (allVisits.TryGetValue(ev.VisitId, out var visit))
                {
                    var dto = MapListItemForEvent(visit, ev, null, allEnrichment);
                    if (string.IsNullOrWhiteSpace(criteria.ExceptionType) || MatchesExceptionFilter(dto.Exceptions, criteria.ExceptionType))
                    {
                        pairs.Add((ev, visit, dto));
                    }
                }
            }

            if (string.Equals(criteria.Sort, "gateStatus", StringComparison.OrdinalIgnoreCase))
            {
                pairs = pairs.OrderBy(p => p.Item.GateStatus).ThenByDescending(p => p.Event.CapturedAt).ToList();
            }
            else if (string.Equals(criteria.Sort, "-gateStatus", StringComparison.OrdinalIgnoreCase))
            {
                pairs = pairs.OrderByDescending(p => p.Item.GateStatus).ThenByDescending(p => p.Event.CapturedAt).ToList();
            }

            var filteredTotal = pairs.Count;
            var filteredVisitCount = pairs.Select(p => p.Visit.Id).Distinct().Count();
            var paged = pairs.Skip((criteria.Page - 1) * criteria.PageSize).Take(criteria.PageSize).ToList();

            if (paged.Count == 0)
            {
                return new PagedResult<VisitListItemDto>([], criteria.Page, criteria.PageSize, filteredTotal, VisitCount: filteredVisitCount);
            }

            Dictionary<Guid, IReadOnlyList<ImageMeta>>? pagedImages = null;
            if (criteria.IncludeImages)
            {
                pagedImages = await LoadEventImagesAsync(paged.Select(p => p.Event.Id), ct);
            }

            var pagedVisits = paged.Select(p => p.Visit).DistinctBy(v => v.Id).ToList();
            var taskEnrichment = pagedVisits.Any(v => string.IsNullOrWhiteSpace(v.TaskId))
                ? await LoadEnrichmentBatchAsync(clientId, siteId, pagedVisits, includeYardTasks: true, ct)
                : allEnrichment;

            var pagedItems = paged
                .Select(p => MapListItemForEvent(p.Visit, p.Event, pagedImages, taskEnrichment))
                .ToArray();

            return new PagedResult<VisitListItemDto>(pagedItems, criteria.Page, criteria.PageSize, filteredTotal, VisitCount: filteredVisitCount);
        }

        var total = await eventQuery.CountAsync(ct);
        if (total == 0)
        {
            return new PagedResult<VisitListItemDto>([], criteria.Page, criteria.PageSize, 0, VisitCount: 0);
        }

        var visitCount = await eventQuery
            .Select(e => e.VisitId)
            .Distinct()
            .CountAsync(ct);

        var pagedRefs = await ApplyEventSort(eventQuery, criteria.Sort)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .Select(e => new { EventId = e.Id, e.VisitId })
            .ToListAsync(ct);

        if (pagedRefs.Count == 0)
        {
            return new PagedResult<VisitListItemDto>([], criteria.Page, criteria.PageSize, total, VisitCount: visitCount);
        }

        var eventIds = pagedRefs.Select(r => r.EventId).ToList();
        var visitIds = pagedRefs.Select(r => r.VisitId).Distinct().ToList();

        var loadedEvents = (await db.GateEvents
                .AsNoTracking()
                .Where(e => e.ClientId == clientId && e.SiteId == siteId && eventIds.Contains(e.Id))
                .Include(e => e.Containers)
                .AsSplitQuery()
                .ToListAsync(ct))
            .ToDictionary(e => e.Id);

        Dictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null;
        if (criteria.IncludeImages)
        {
            imagesByEventId = await LoadEventImagesAsync(eventIds, ct);
        }

        var loadedVisits = (await db.Visits
                .AsNoTracking()
                .Where(v => v.ClientId == clientId && v.SiteId == siteId && visitIds.Contains(v.Id))
                .Include(v => v.Containers)
                .Include(v => v.Events)
                .AsSplitQuery()
                .ToListAsync(ct))
            .ToDictionary(v => v.Id);

        var enrichment = loadedVisits.Count > 0
            ? await LoadEnrichmentBatchAsync(clientId, siteId, loadedVisits.Values.ToList(), includeYardTasks: loadedVisits.Values.Any(v => string.IsNullOrWhiteSpace(v.TaskId)), ct)
            : VisitEnrichmentLookup.Empty;

        var items = new List<VisitListItemDto>(pagedRefs.Count);
        foreach (var r in pagedRefs)
        {
            if (loadedVisits.TryGetValue(r.VisitId, out var visit) &&
                loadedEvents.TryGetValue(r.EventId, out var gateEvent))
            {
                items.Add(MapListItemForEvent(visit, gateEvent, imagesByEventId, enrichment));
            }
        }

        return new PagedResult<VisitListItemDto>(
            items,
            criteria.Page,
            criteria.PageSize,
            total,
            VisitCount: visitCount);
    }

    internal static IQueryable<GateEvent> BuildEventTimeQuery(
        IQueryable<Visit> visits,
        IQueryable<GateEvent> events,
        IQueryable<VisitContainer> visitContainers,
        Guid clientId,
        Guid siteId,
        VisitSearchCriteria criteria)
    {
        var filteredVisits = ApplyVisitFilters(
            visits.Where(x => x.ClientId == clientId && x.SiteId == siteId),
            visitContainers,
            clientId,
            siteId,
            criteria,
            includeCreatedByUserFilter: false,
            gateEvents: null,
            includeGateStatusFilter: false);

        var targetGateStatuses = Visit.ParseGateStatuses(criteria.GateStatus);

        var eventQuery =
            from e in events
            join v in filteredVisits on e.VisitId equals v.Id
            where e.ClientId == clientId
                  && e.SiteId == siteId
                  && (targetGateStatuses.Length == 0 || targetGateStatuses.Contains(e.GateStatus ?? v.GateStatus))
            select e;

        if (criteria.EventFrom.HasValue)
        {
            var eventFromUtc = criteria.EventFrom.Value.ToUniversalTime();
            eventQuery = eventQuery.Where(e => e.CapturedAt >= eventFromUtc);
        }

        if (criteria.EventTo.HasValue)
        {
            var eventToUtc = criteria.EventTo.Value.ToUniversalTime();
            eventQuery = eventQuery.Where(e => e.CapturedAt <= eventToUtc);
        }

        if (criteria.CreatedByUserId.HasValue)
        {
            var userId = criteria.CreatedByUserId.Value;
            eventQuery = eventQuery.Where(e => e.CreatedByUserId == userId);
        }

        var parsedEventType = ParseEventTypeFilter(criteria.EventType);
        if (parsedEventType.HasValue)
        {
            var targetType = parsedEventType.Value;
            eventQuery = eventQuery.Where(e => e.EventType == targetType);
        }

        return eventQuery;
    }

    internal static IQueryable<Visit> ApplyVisitFilters(
        IQueryable<Visit> query,
        IQueryable<VisitContainer> visitContainers,
        Guid clientId,
        Guid siteId,
        VisitSearchCriteria criteria,
        bool includeCreatedByUserFilter,
        IQueryable<GateEvent>? gateEvents = null,
        bool includeGateStatusFilter = true)
    {
        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var searchTerm = criteria.Search.Trim().ToUpperInvariant();
            query = query.Where(x =>
                x.VisitNumber.ToUpper().Contains(searchTerm)
                || x.ContainerNumber.ToUpper().Contains(searchTerm)
                || x.TruckNumber.ToUpper().Contains(searchTerm)
                || (x.DriverName != null && x.DriverName.ToUpper().Contains(searchTerm))
                || (x.BookingNo != null && x.BookingNo.ToUpper().Contains(searchTerm))
                || (x.GatePassNo != null && x.GatePassNo.ToUpper().Contains(searchTerm))
                || (x.Transporter != null && x.Transporter.ToUpper().Contains(searchTerm))
                || (x.DriverMobile != null && x.DriverMobile.ToUpper().Contains(searchTerm))
                || visitContainers.Any(c =>
                    c.VisitId == x.Id
                    && c.ClientId == x.ClientId
                    && c.SiteId == x.SiteId
                    && c.ContainerNumber.ToUpper().Contains(searchTerm)));
        }

        if (!string.IsNullOrWhiteSpace(criteria.VisitNumber))
            query = query.Where(x => x.VisitNumber.Contains(criteria.VisitNumber));

        if (!string.IsNullOrWhiteSpace(criteria.ContainerNumber))
        {
            var containerNumber = criteria.ContainerNumber.Trim().ToUpperInvariant();
            query = query.Where(x =>
                x.ContainerNumber.Contains(containerNumber)
                || visitContainers.Any(c =>
                    c.VisitId == x.Id
                    && c.ClientId == x.ClientId
                    && c.SiteId == x.SiteId
                    && c.ContainerNumber.Contains(containerNumber)));
        }

        if (!string.IsNullOrWhiteSpace(criteria.TruckNumber))
        {
            var truckNumber = criteria.TruckNumber.Trim().ToUpperInvariant();
            query = query.Where(x => x.TruckNumber.Contains(truckNumber));
        }

        if (criteria.From.HasValue)
        {
            var fromUtc = criteria.From.Value.ToUniversalTime();
            query = query.Where(x => x.CreatedAt >= fromUtc);
        }

        if (criteria.To.HasValue)
        {
            var toUtc = criteria.To.Value.ToUniversalTime();
            query = query.Where(x => x.CreatedAt <= toUtc);
        }

        if (string.Equals(criteria.Status, "IN_YARD", StringComparison.OrdinalIgnoreCase))
            query = query.Where(x => x.ArrivedAt != null && x.DepartedAt == null);

        if (string.Equals(criteria.Status, "DEPARTED", StringComparison.OrdinalIgnoreCase))
            query = query.Where(x => x.DepartedAt != null);

        if (includeGateStatusFilter && !string.IsNullOrWhiteSpace(criteria.GateStatus))
        {
            var targetGateStatuses = Visit.ParseGateStatuses(criteria.GateStatus);
            if (targetGateStatuses.Length == 1)
            {
                var target = targetGateStatuses[0];
                query = query.Where(x => x.GateStatus == target);
            }
            else if (targetGateStatuses.Length > 1)
            {
                query = query.Where(x => targetGateStatuses.Contains(x.GateStatus));
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.Size))
        {
            var sizeFilter = criteria.Size.Trim();
            query = query.Where(x =>
                (x.ContainerSize != null && x.ContainerSize.StartsWith(sizeFilter))
                || visitContainers.Any(c =>
                    c.VisitId == x.Id
                    && c.ClientId == x.ClientId
                    && c.SiteId == x.SiteId
                    && c.ContainerSize != null
                    && c.ContainerSize.StartsWith(sizeFilter)));
        }

        if (criteria.MinConfidence.HasValue)
        {
            var minPct = criteria.MinConfidence.Value;
            query = query.Where(x =>
                x.ContainerNumberConfidence.HasValue &&
                (x.ContainerNumberConfidence.Value <= 1m
                    ? x.ContainerNumberConfidence.Value * 100m
                    : x.ContainerNumberConfidence.Value) >= minPct);
        }

        if (criteria.MaxConfidence.HasValue)
        {
            var maxPct = criteria.MaxConfidence.Value;
            query = query.Where(x =>
                x.ContainerNumberConfidence.HasValue &&
                (x.ContainerNumberConfidence.Value <= 1m
                    ? x.ContainerNumberConfidence.Value * 100m
                    : x.ContainerNumberConfidence.Value) <= maxPct);
        }

        if (includeCreatedByUserFilter && criteria.CreatedByUserId.HasValue && gateEvents is not null)
        {
            var userId = criteria.CreatedByUserId.Value;
            query = query.Where(x => gateEvents.Any(e =>
                e.VisitId == x.Id
                && e.ClientId == clientId
                && e.SiteId == siteId
                && e.CreatedByUserId == userId));
        }

        return query;
    }

    internal static IQueryable<Visit> ApplyVisitSort(IQueryable<Visit> query, string? sort)
    {
        return sort?.Trim() switch
        {
            "eventAt" => query
                .OrderBy(x => x.Events.Max(e => (DateTimeOffset?)e.CapturedAt) ?? x.CreatedAt)
                .ThenBy(x => x.Id),
            "containerNumber" => query
                .OrderBy(x => x.ContainerNumber)
                .ThenByDescending(x => x.CreatedAt),
            "-containerNumber" => query
                .OrderByDescending(x => x.ContainerNumber)
                .ThenByDescending(x => x.CreatedAt),
            "direction" => query
                .OrderBy(x => x.DepartedAt != null || x.Events.Any(e => e.EventType == GateEventType.GateOut) ? 1 : 0)
                .ThenByDescending(x => x.Events.Max(e => (DateTimeOffset?)e.CapturedAt) ?? x.CreatedAt),
            "size" => query
                .OrderBy(x => x.ContainerSize ?? "ZZZZ")
                .ThenByDescending(x => x.Events.Max(e => (DateTimeOffset?)e.CapturedAt) ?? x.CreatedAt),
            "gateStatus" => query
                .OrderBy(x => x.GateStatus)
                .ThenByDescending(x => x.Events.Max(e => (DateTimeOffset?)e.CapturedAt) ?? x.CreatedAt),
            "-gateStatus" => query
                .OrderByDescending(x => x.GateStatus)
                .ThenByDescending(x => x.Events.Max(e => (DateTimeOffset?)e.CapturedAt) ?? x.CreatedAt),
            _ => query
                .OrderByDescending(x => x.Events.Max(e => (DateTimeOffset?)e.CapturedAt) ?? x.CreatedAt)
                .ThenByDescending(x => x.Id)
        };
    }

    private static IQueryable<GateEvent> ApplyEventSort(IQueryable<GateEvent> query, string? sort)
    {
        return sort?.Trim() switch
        {
            "eventAt" => query
                .OrderBy(e => e.CapturedAt)
                .ThenBy(e => e.ReceivedAt)
                .ThenBy(e => e.Id),
            "containerNumber" => query
                .OrderBy(e => e.DetectedContainerNumber)
                .ThenByDescending(e => e.CapturedAt),
            "-containerNumber" => query
                .OrderByDescending(e => e.DetectedContainerNumber)
                .ThenByDescending(e => e.CapturedAt),
            "direction" => query
                .OrderBy(e => e.EventType)
                .ThenByDescending(e => e.CapturedAt),
            "size" => query
                .OrderBy(e => e.DetectedContainerSize ?? "ZZZZ")
                .ThenByDescending(e => e.CapturedAt),
            _ => query
                .OrderByDescending(e => e.CapturedAt)
                .ThenByDescending(e => e.ReceivedAt)
                .ThenByDescending(e => e.Id)
        };
    }

    internal static bool MatchesExceptionFilter(IReadOnlyList<VisitExceptionDto>? exceptions, string exceptionType)
    {
        if (exceptions is null || exceptions.Count == 0)
            return false;

        if (string.Equals(exceptionType, "any", StringComparison.OrdinalIgnoreCase))
            return true;

        return exceptions.Any(e => string.Equals(e.Type, exceptionType.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    internal sealed class VisitEnrichmentLookup
    {
        public static readonly VisitEnrichmentLookup Empty = new(
            new Dictionary<string, InventoryContainer>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, GatePass>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, GatePass>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase));

        public VisitEnrichmentLookup(
            Dictionary<string, InventoryContainer> inventoryByContainer,
            Dictionary<string, GatePass> gatePassByNumber,
            Dictionary<string, GatePass> latestGatePassByContainer,
            Dictionary<string, int> distinctDocCountByContainer,
            Dictionary<string, ContainerTaskLocationInfo> taskByContainer)
        {
            InventoryByContainer = inventoryByContainer;
            GatePassByNumber = gatePassByNumber;
            LatestGatePassByContainer = latestGatePassByContainer;
            DistinctDocCountByContainer = distinctDocCountByContainer;
            TaskByContainer = taskByContainer;
        }

        public Dictionary<string, InventoryContainer> InventoryByContainer { get; }
        public Dictionary<string, GatePass> GatePassByNumber { get; }
        public Dictionary<string, GatePass> LatestGatePassByContainer { get; }
        public Dictionary<string, int> DistinctDocCountByContainer { get; }
        public Dictionary<string, ContainerTaskLocationInfo> TaskByContainer { get; }
    }

    internal sealed record ResolvedVisitEnrichment(
        string? BookingNo,
        string DocsStatus,
        string? TaskId,
        string? GatePassNo,
        string? Transporter,
        string? SealNo,
        string? Location,
        string? ExpectedContainerNumber,
        string? ExpectedTruckNumber,
        IReadOnlyList<VisitExceptionDto> Exceptions);

    private async Task<VisitEnrichmentLookup> LoadEnrichmentBatchAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyList<Visit> visits,
        bool includeYardTasks,
        CancellationToken ct)
    {
        if (visits.Count == 0)
            return VisitEnrichmentLookup.Empty;

        var containerNos = visits
            .Select(v => VisitGateRulesHelper.NormalizeIdentifier(v.ContainerNumber))
            .Concat(visits.SelectMany(v => v.Containers).Select(c => VisitGateRulesHelper.NormalizeIdentifier(c.ContainerNumber)))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var gatePassNos = visits
            .Select(v => v.GatePassNo?.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var inventoryByContainer = new Dictionary<string, InventoryContainer>(StringComparer.OrdinalIgnoreCase);
        var gatePassByNumber = new Dictionary<string, GatePass>(StringComparer.OrdinalIgnoreCase);
        var latestGatePassByContainer = new Dictionary<string, GatePass>(StringComparer.OrdinalIgnoreCase);
        var distinctDocCountByContainer = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        if (containerNos.Length > 0)
        {
            var invRows = await db.InventoryContainers
                .AsNoTracking()
                .Where(c => c.ClientId == clientId && c.SiteId == siteId && containerNos.Contains(c.ContainerNo))
                .OrderByDescending(c => c.UpdatedAt)
                .ToListAsync(ct);

            foreach (var row in invRows)
            {
                inventoryByContainer.TryAdd(row.ContainerNo, row);
            }

            var docRows = await db.InventoryDocuments
                .AsNoTracking()
                .Where(d => d.ClientId == clientId && d.SiteId == siteId && containerNos.Contains(d.ContainerNo))
                .Select(d => new { d.ContainerNo, d.Type })
                .ToListAsync(ct);

            foreach (var grp in docRows.GroupBy(d => d.ContainerNo, StringComparer.OrdinalIgnoreCase))
            {
                distinctDocCountByContainer[grp.Key] = grp
                    .Select(x => x.Type)
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
            }
        }

        if (containerNos.Length > 0 || gatePassNos.Length > 0)
        {
            var passes = await db.GatePasses
                .AsNoTracking()
                .Where(p => p.ClientId == clientId
                            && p.SiteId == siteId
                            && (p.IsDeleted == null || p.IsDeleted == false)
                            && (containerNos.Contains(p.ContainerNumber) || gatePassNos.Contains(p.GatePassNumber)))
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync(ct);

            foreach (var p in passes)
            {
                gatePassByNumber.TryAdd(p.GatePassNumber, p);
                var normContainer = VisitGateRulesHelper.NormalizeIdentifier(p.ContainerNumber);
                if (!string.IsNullOrWhiteSpace(normContainer))
                {
                    latestGatePassByContainer.TryAdd(normContainer, p);
                }
            }
        }

        var taskByContainer = new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase);
        if (includeYardTasks && yardTaskReader is not null && containerNos.Length > 0)
        {
            taskByContainer = await yardTaskReader.GetLatestTaskLocationsAsync(clientId, siteId, containerNos, ct);
        }

        return new VisitEnrichmentLookup(
            inventoryByContainer,
            gatePassByNumber,
            latestGatePassByContainer,
            distinctDocCountByContainer,
            taskByContainer);
    }

    private static ResolvedVisitEnrichment ResolveVisitEnrichment(
        Visit visit,
        VisitContainer? primaryC,
        bool isGateOut,
        GateEvent? primaryEvent,
        VisitEnrichmentLookup? enrichment)
    {
        var normContainer = VisitGateRulesHelper.NormalizeIdentifier(visit.ContainerNumber);

        InventoryContainer? inv = null;
        GatePass? matchedPass = null;
        int docTypeCount = 0;
        ContainerTaskLocationInfo? taskInfo = null;

        if (enrichment is not null && !string.IsNullOrEmpty(normContainer))
        {
            enrichment.InventoryByContainer.TryGetValue(normContainer, out inv);
            enrichment.DistinctDocCountByContainer.TryGetValue(normContainer, out docTypeCount);
            enrichment.TaskByContainer.TryGetValue(normContainer, out taskInfo);

            if (!string.IsNullOrWhiteSpace(visit.GatePassNo))
            {
                enrichment.GatePassByNumber.TryGetValue(visit.GatePassNo.Trim(), out matchedPass);
            }

            matchedPass ??= enrichment.LatestGatePassByContainer.TryGetValue(normContainer, out var byCont)
                ? byCont
                : null;
        }

        var bookingNo = !string.IsNullOrWhiteSpace(visit.BookingNo)
            ? visit.BookingNo
            : !string.IsNullOrWhiteSpace(primaryC?.IgmNumber)
                ? primaryC.IgmNumber
                : !string.IsNullOrWhiteSpace(inv?.BookingNo)
                    ? inv.BookingNo
                    : inv?.BoeNo;

        var gatePassNo = !string.IsNullOrWhiteSpace(visit.GatePassNo)
            ? visit.GatePassNo
            : matchedPass?.GatePassNumber;

        string docsStatus;
        if (!string.IsNullOrWhiteSpace(visit.DocsStatus)
            && !string.Equals(visit.DocsStatus, "Pending", StringComparison.OrdinalIgnoreCase))
        {
            docsStatus = visit.DocsStatus;
        }
        else if (docTypeCount >= 3)
        {
            docsStatus = "Approved";
        }
        else if (docTypeCount > 0)
        {
            docsStatus = $"Partial ({docTypeCount}/3)";
        }
        else
        {
            docsStatus = visit.DocsStatus ?? "Pending";
        }

        var taskId = !string.IsNullOrWhiteSpace(visit.TaskId)
            ? visit.TaskId
            : taskInfo?.TaskId;

        var transporter = !string.IsNullOrWhiteSpace(visit.Transporter)
            ? visit.Transporter
            : !string.IsNullOrWhiteSpace(matchedPass?.Sender)
                ? matchedPass.Sender
                : !string.IsNullOrWhiteSpace(matchedPass?.PartnerCode)
                    ? matchedPass.PartnerCode
                    : !string.IsNullOrWhiteSpace(inv?.Cha)
                        ? inv.Cha
                        : inv?.CustomerName;

        string? invLocation = null;
        if (inv is not null && !string.IsNullOrWhiteSpace(inv.Block))
        {
            invLocation = string.Join("-", new[] { inv.Block, inv.Row, inv.Bay, inv.Tier }.Where(s => !string.IsNullOrWhiteSpace(s)));
        }

        var gateInEvent = visit.Events
            .Where(e => e.EventType == GateEventType.GateIn)
            .OrderBy(e => e.CapturedAt)
            .FirstOrDefault();

        string? expectedContainer = null;
        string? expectedTruck = null;
        if (isGateOut)
        {
            expectedContainer = !string.IsNullOrWhiteSpace(gateInEvent?.DetectedContainerNumber)
                ? gateInEvent.DetectedContainerNumber
                : !string.IsNullOrWhiteSpace(matchedPass?.ContainerNumber)
                    ? matchedPass.ContainerNumber
                    : visit.ContainerNumber;
            expectedTruck = !string.IsNullOrWhiteSpace(gateInEvent?.DetectedTruckNumber)
                ? gateInEvent.DetectedTruckNumber
                : visit.TruckNumber;
        }

        var checkEvent = primaryEvent ?? visit.Events.OrderByDescending(e => e.CapturedAt).FirstOrDefault();
        var allowOcrDiffFlag = !VisitGateRulesHelper.IsHumanSetActive(visit);

        var hasDocMismatch = false;
        if (isGateOut && matchedPass is not null && !string.IsNullOrWhiteSpace(matchedPass.GateType)
            && string.Equals(matchedPass.GateType, "GATE_IN", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(visit.GatePassNo))
        {
            hasDocMismatch = true;
        }

        var damageFlag = primaryC?.DamageFlag ?? inv?.DamageFlag ?? false;
        var containerConfidence = checkEvent?.DetectedContainerConfidence ?? visit.ContainerNumberConfidence;
        var truckConfidence = checkEvent?.DetectedTruckConfidence ?? visit.TruckNumberConfidence;
        var exceptions = VisitGateRulesHelper.BuildExceptions(
            visit.ContainerNumber,
            containerConfidence,
            visit.TruckNumber,
            truckConfidence,
            damageFlag,
            isGateOut,
            gatePassNo,
            docsStatus,
            expectedContainer,
            expectedTruck,
            allowOcrDiffFlag ? checkEvent?.DetectedContainerNumber : null,
            allowOcrDiffFlag ? checkEvent?.DetectedTruckNumber : null,
            hasDocMismatch);

        return new ResolvedVisitEnrichment(
            bookingNo,
            docsStatus,
            taskId,
            gatePassNo,
            transporter,
            inv?.SealNo,
            invLocation,
            expectedContainer,
            expectedTruck,
            exceptions);
    }

    private static GateEventType? ParseEventTypeFilter(string? eventType)
    {
        if (string.IsNullOrWhiteSpace(eventType))
            return null;

        return eventType.Trim().ToUpperInvariant() switch
        {
            "GATE_IN" or "ARRIVAL" or "IN" => GateEventType.GateIn,
            "GATE_OUT" or "DEPARTURE" or "OUT" => GateEventType.GateOut,
            _ => null
        };
    }

    public async Task<PagedResult<GateMovementReportItemDto>> GetMovementReportAsync(
        Guid clientId,
        Guid siteId,
        GateMovementReportCriteria criteria,
        CancellationToken ct)
    {
        var query = db.Visits
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId);

        if (!string.IsNullOrWhiteSpace(criteria.VisitNumber))
        {
            var visitNum = criteria.VisitNumber.Trim();
            query = query.Where(x => x.VisitNumber.Contains(visitNum));
        }

        if (!string.IsNullOrWhiteSpace(criteria.ContainerNumber))
        {
            var containerNumber = criteria.ContainerNumber.Trim().ToUpperInvariant();
            query = query.Where(x =>
                x.ContainerNumber.Contains(containerNumber)
                || db.VisitContainers.Any(c =>
                    c.VisitId == x.Id
                    && c.ClientId == x.ClientId
                    && c.SiteId == x.SiteId
                    && c.ContainerNumber.Contains(containerNumber)));
        }

        if (!string.IsNullOrWhiteSpace(criteria.TruckNumber))
        {
            var truckNumber = criteria.TruckNumber.Trim().ToUpperInvariant();
            query = query.Where(x => x.TruckNumber.Contains(truckNumber));
        }

        if (!string.IsNullOrWhiteSpace(criteria.DriverName))
        {
            var driverName = criteria.DriverName.Trim();
            query = query.Where(x => x.DriverName != null && x.DriverName.Contains(driverName));
        }

        if (!string.IsNullOrWhiteSpace(criteria.DriverId))
        {
            var driverId = criteria.DriverId.Trim();
            query = query.Where(x => x.DriverExternalId != null && x.DriverExternalId.Contains(driverId));
        }

        if (criteria.From.HasValue)
            query = query.Where(x => x.CreatedAt >= criteria.From.Value);

        if (criteria.To.HasValue)
            query = query.Where(x => x.CreatedAt <= criteria.To.Value);

        if (criteria.GateInFrom.HasValue)
            query = query.Where(x => x.ArrivedAt >= criteria.GateInFrom.Value);

        if (criteria.GateInTo.HasValue)
            query = query.Where(x => x.ArrivedAt <= criteria.GateInTo.Value);

        if (criteria.GateOutFrom.HasValue)
            query = query.Where(x => x.DepartedAt >= criteria.GateOutFrom.Value);

        if (criteria.GateOutTo.HasValue)
            query = query.Where(x => x.DepartedAt <= criteria.GateOutTo.Value);

        if (string.Equals(criteria.Status, "IN_YARD", StringComparison.OrdinalIgnoreCase))
            query = query.Where(x => x.ArrivedAt != null && x.DepartedAt == null);
        else if (string.Equals(criteria.Status, "DEPARTED", StringComparison.OrdinalIgnoreCase))
            query = query.Where(x => x.DepartedAt != null);
        else if (string.Equals(criteria.Status, "AWAITING_ARRIVAL", StringComparison.OrdinalIgnoreCase))
            query = query.Where(x => x.ArrivedAt == null && x.DepartedAt == null);

        if (!string.IsNullOrWhiteSpace(criteria.DeviceId))
        {
            var dev = criteria.DeviceId.Trim();
            query = query.Where(x => db.GateEvents.Any(e =>
                e.VisitId == x.Id
                && e.ClientId == clientId
                && e.SiteId == siteId
                && e.DeviceId.Contains(dev)));
        }

        if (criteria.CreatedByUserId.HasValue)
        {
            var userId = criteria.CreatedByUserId.Value;
            query = query.Where(x => db.GateEvents.Any(e =>
                e.VisitId == x.Id
                && e.ClientId == clientId
                && e.SiteId == siteId
                && e.CreatedByUserId == userId));
        }

        if (!string.IsNullOrWhiteSpace(criteria.EventType))
        {
            var eventTypeUpper = criteria.EventType.Trim().ToUpperInvariant();
            var isArrival = eventTypeUpper is "GATE_IN" or "ARRIVAL" or "IN";
            var isDeparture = eventTypeUpper is "GATE_OUT" or "DEPARTURE" or "OUT";

            if (isArrival)
            {
                query = query.Where(x => db.GateEvents.Any(e =>
                    e.VisitId == x.Id
                    && e.ClientId == clientId
                    && e.SiteId == siteId
                    && e.EventType == GateEventType.GateIn));
            }
            else if (isDeparture)
            {
                query = query.Where(x => db.GateEvents.Any(e =>
                    e.VisitId == x.Id
                    && e.ClientId == clientId
                    && e.SiteId == siteId
                    && e.EventType == GateEventType.GateOut));
            }
        }

        var total = await query.CountAsync(ct);

        var visits = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .Include(x => x.Containers)
            .Include(x => x.Events)
            .AsSplitQuery()
            .ToListAsync(ct);

        var imagesByEventId = await LoadEventImagesAsync(
            visits.SelectMany(v => v.Events).Select(e => e.Id),
            ct);

        var items = visits
            .Select(v => MapReportItem(v, imagesByEventId))
            .ToArray();

        return new PagedResult<GateMovementReportItemDto>(
            items,
            criteria.Page,
            criteria.PageSize,
            total);
    }

    public Task<StoredImageDto?> GetImageAsync(
        Guid clientId,
        Guid siteId,
        string visitNumber,
        Guid imageId,
        CancellationToken ct) =>
        db.Images
            .AsNoTracking()
            .Where(x =>
                x.ClientId == clientId
                && x.SiteId == siteId
                && x.Id == imageId
                && db.Visits.Any(v =>
                    v.Id == x.VisitId
                    && v.VisitNumber == visitNumber
                    && v.ClientId == clientId
                    && v.SiteId == siteId))
            .Select(x => new StoredImageDto(
                x.ImageUrl,
                x.StorageKey,
                x.LegacyData,
                x.ContentType,
                x.Sha256))
            .SingleOrDefaultAsync(ct);

    public void InvalidateSiteCache(Guid clientId, Guid siteId) =>
        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);

    public void Add(Visit visit)
    {
        db.Visits.Add(visit);
        InventoryDwellSqlHelper.InvalidateSiteCache(visit.ClientId, visit.SiteId);
    }

    public void AddAudit(VisitAudit audit) => db.VisitAudits.Add(audit);

    internal static VisitListItemDto MapListItem(
        Visit visit,
        IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null,
        VisitEnrichmentLookup? enrichment = null)
    {
        var orderedEvents = visit.Events.OrderBy(x => x.CapturedAt).ToArray();
        var primaryEvent = orderedEvents.LastOrDefault();
        var firstEvent = orderedEvents.FirstOrDefault();
        return MapListItemCore(
            visit,
            orderedEvents,
            firstEvent?.CreatedByUserId,
            imagesByEventId,
            enrichment,
            primaryEvent,
            isGateOut: visit.DepartedAt != null || orderedEvents.Any(e => e.EventType == GateEventType.GateOut));
    }

    internal static VisitListItemDto MapListItemForEvent(
        Visit visit,
        GateEvent gateEvent,
        IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null,
        VisitEnrichmentLookup? enrichment = null) =>
        MapListItemCore(
            visit,
            [gateEvent],
            gateEvent.CreatedByUserId,
            imagesByEventId,
            enrichment,
            gateEvent,
            isGateOut: gateEvent.EventType == GateEventType.GateOut);

    private static VisitListItemDto MapListItemCore(
        Visit visit,
        IReadOnlyList<GateEvent> events,
        Guid? createdByUserId,
        IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId,
        VisitEnrichmentLookup? enrichment = null,
        GateEvent? primaryEvent = null,
        bool isGateOut = false)
    {
        var containers = MapContainers(visit, events, imagesByEventId);
        var primaryC = visit.Containers.FirstOrDefault();
        var effectiveIsGateOut = isGateOut || string.Equals(primaryC?.GateType, "GATE_OUT", StringComparison.OrdinalIgnoreCase);
        var resolved = ResolveVisitEnrichment(visit, primaryC, effectiveIsGateOut, primaryEvent, enrichment);

        var effectiveGateStatus = (primaryEvent is not null && !string.IsNullOrWhiteSpace(primaryEvent.GateStatus))
            ? primaryEvent.GateStatus
            : (string.IsNullOrWhiteSpace(visit.GateStatus) ? VisitGateRulesHelper.GateStatusActive : visit.GateStatus);

        return new VisitListItemDto(
            visit.VisitNumber,
            visit.ContainerNumber,
            visit.ContainerNumberConfidence,
            visit.ContainerSize,
            visit.TruckNumber,
            visit.TruckNumberConfidence,
            visit.DriverName,
            visit.DriverExternalId,
            Status(visit),
            visit.CreatedAt,
            events
                .Select(e => MapListEvent(e, imagesByEventId))
                .ToArray(),
            containers,
            visit.Source ?? "OCR",
            resolved.BookingNo,
            resolved.DocsStatus,
            resolved.TaskId,
            resolved.GatePassNo,
            visit.ReviewStatus,
            primaryC?.Location ?? resolved.Location,
            primaryC?.GateType,
            primaryC?.DamageFlag ?? false,
            createdByUserId,
            effectiveGateStatus,
            visit.ReviewedAt,
            visit.ReviewedByUserName,
            resolved.Exceptions,
            visit.DriverMobile,
            resolved.Transporter);
    }

    internal static List<VisitContainerDetailDto> MapContainers(Visit visit) =>
        MapContainers(visit, visit.Events, null);

    internal static List<VisitContainerDetailDto> MapContainers(
        Visit visit,
        IReadOnlyList<GateEvent> events,
        IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null)
    {
        static IReadOnlyList<ImageMeta> ResolveEventImages(
            GateEvent gateEvent,
            IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? lookup)
        {
            if (lookup is not null)
            {
                return lookup.TryGetValue(gateEvent.Id, out var projected) ? projected : [];
            }

            return gateEvent.Images
                .Select(i => new ImageMeta(
                    i.Id,
                    i.GateEventId,
                    i.GateEventContainerId,
                    i.ImageType,
                    i.CameraId,
                    i.CapturedAt,
                    i.ImageUrl,
                    i.SizeBytes,
                    i.Width,
                    i.Height))
                .ToArray();
        }

        var allImages = events
            .SelectMany(e => ResolveEventImages(e, imagesByEventId))
            .OrderBy(i => i.CapturedAt)
            .ToList();

        var allEventContainers = events
            .SelectMany(e => e.Containers)
            .ToList();

        if (visit.Containers.Count > 0)
        {
            return visit.Containers.Select(c =>
            {
                var matchingEventContainerIds = allEventContainers
                    .Where(ec => string.Equals(ec.DetectedContainerNumber, c.ContainerNumber, StringComparison.OrdinalIgnoreCase)
                              || (ec.RawOcrContainerNumber != null && string.Equals(ec.RawOcrContainerNumber, c.ContainerNumber, StringComparison.OrdinalIgnoreCase)))
                    .Select(ec => ec.Id)
                    .ToHashSet();

                var containerImages = allImages
                    .Where(i => matchingEventContainerIds.Contains(i.GateEventContainerId))
                    .Select(image => new ImageSummaryDto(
                        image.Id,
                        image.ImageType.ToString().ToUpperInvariant(),
                        image.CameraId,
                        image.CapturedAt,
                        image.ImageUrl,
                        image.SizeBytes,
                        image.Width,
                        image.Height))
                    .ToList();

                if (containerImages.Count == 0 && visit.Containers.Count == 1)
                {
                    containerImages = allImages
                        .Select(image => new ImageSummaryDto(
                            image.Id,
                            image.ImageType.ToString().ToUpperInvariant(),
                            image.CameraId,
                            image.CapturedAt,
                            image.ImageUrl,
                            image.SizeBytes,
                            image.Width,
                            image.Height))
                        .ToList();
                }

                var size = c.ContainerSize ?? visit.ContainerSize;
                var iso = ComputeIsoCode(size);

                return new VisitContainerDetailDto(
                    c.Id,
                    c.ContainerNumber,
                    c.ContainerNumberConfidence,
                    size,
                    c.Position,
                    iso,
                    containerImages,
                    c.Location,
                    c.DamageFlag,
                    c.GateType,
                    c.ContainerType,
                    c.ImportType,
                    c.IgmNumber,
                    c.ItemNumber,
                    c.Hazardous,
                    c.OnHold,
                    c.Buffer,
                    c.Machine,
                    c.TrailerNumber,
                    c.SealNo ?? visit.SealNo,
                    c.Notes ?? visit.Notes);
            }).ToList();
        }

        if (!string.IsNullOrWhiteSpace(visit.ContainerNumber))
        {
            var size = visit.ContainerSize;
            var iso = ComputeIsoCode(size);
            var containerImages = allImages
                .Select(image => new ImageSummaryDto(
                    image.Id,
                    image.ImageType.ToString().ToUpperInvariant(),
                    image.CameraId,
                    image.CapturedAt,
                    image.ImageUrl,
                    image.SizeBytes,
                    image.Width,
                    image.Height))
                .ToList();

            return [
                new VisitContainerDetailDto(
                    visit.Id,
                    visit.ContainerNumber,
                    visit.ContainerNumberConfidence,
                    size,
                    "SINGLE",
                    iso,
                    containerImages,
                    null,
                    false,
                    null,
                    null,
                    null,
                    null,
                    null,
                    false,
                    false,
                    false,
                    null,
                    null,
                    visit.SealNo,
                    visit.Notes)
            ];
        }

        return [];
    }

    internal static string? ComputeIsoCode(string? size) =>
        string.IsNullOrWhiteSpace(size)
            ? null
            : (size.Contains("20") ? "22G1" : (size.Contains("40") || size.Contains("45") ? "45G1" : null));

    private static VisitListEventDto MapListEvent(
        GateEvent gateEvent,
        IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null)
    {
        var images = imagesByEventId is not null
            ? (imagesByEventId.TryGetValue(gateEvent.Id, out var projected)
                ? projected.Select(image => new VisitListImageDto(
                    image.Id,
                    image.ImageType.ToString().ToUpperInvariant(),
                    image.CameraId,
                    image.CapturedAt,
                    image.ImageUrl)).ToArray()
                : [])
            : gateEvent.Images
                .OrderBy(x => x.CapturedAt)
                .Select(image => new VisitListImageDto(
                    image.Id,
                    image.ImageType.ToString().ToUpperInvariant(),
                    image.CameraId,
                    image.CapturedAt,
                    image.ImageUrl))
                .ToArray();

        return new(
            gateEvent.SourceEventId,
            EventType(gateEvent.EventType),
            gateEvent.DeviceId,
            gateEvent.CapturedAt,
            gateEvent.CreatedByUserId,
            gateEvent.DetectedContainerNumber,
            gateEvent.DetectedContainerConfidence,
            gateEvent.DetectedContainerSize,
            gateEvent.DetectedTruckNumber,
            gateEvent.DetectedTruckConfidence,
            images,
            gateEvent.GateStatus);
    }

    private static VisitEventDto MapDetailsEvent(
        GateEvent gateEvent,
        bool includeImages = true,
        IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null)
    {
        ImageSummaryDto[] images = [];
        if (includeImages)
        {
            images = imagesByEventId is not null
                ? (imagesByEventId.TryGetValue(gateEvent.Id, out var projected)
                    ? projected.Select(image => new ImageSummaryDto(
                        image.Id,
                        image.ImageType.ToString().ToUpperInvariant(),
                        image.CameraId,
                        image.CapturedAt,
                        image.ImageUrl,
                        image.SizeBytes,
                        image.Width,
                        image.Height)).ToArray()
                    : [])
                : gateEvent.Images
                    .OrderBy(x => x.CapturedAt)
                    .Select(image => new ImageSummaryDto(
                        image.Id,
                        image.ImageType.ToString().ToUpperInvariant(),
                        image.CameraId,
                        image.CapturedAt,
                        image.ImageUrl,
                        image.SizeBytes,
                        image.Width,
                        image.Height))
                    .ToArray();
        }

        return new(
            gateEvent.Id,
            gateEvent.SourceEventId,
            EventType(gateEvent.EventType),
            gateEvent.DeviceId,
            gateEvent.CapturedAt,
            gateEvent.ReceivedAt,
            gateEvent.CreatedByUserId,
            gateEvent.DetectedContainerNumber,
            gateEvent.DetectedContainerConfidence,
            gateEvent.DetectedContainerSize,
            gateEvent.DetectedTruckNumber,
            gateEvent.DetectedTruckConfidence,
            images,
            gateEvent.GateStatus);
    }

    private static string Status(Visit visit) =>
        visit.DepartedAt.HasValue
            ? "DEPARTED"
            : visit.ArrivedAt.HasValue
                ? "IN_YARD"
                : "AWAITING_ARRIVAL";

    private static string EventType(GateEventType type) =>
        type == GateEventType.GateIn ? "GATE_IN" : "GATE_OUT";

    private static GateMovementReportItemDto MapReportItem(
        Visit visit,
        IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null)
    {
        var gateInEvent = visit.Events
            .Where(e => e.EventType == GateEventType.GateIn)
            .OrderByDescending(e => e.CapturedAt)
            .FirstOrDefault();

        var gateOutEvent = visit.Events
            .Where(e => e.EventType == GateEventType.GateOut)
            .OrderByDescending(e => e.CapturedAt)
            .FirstOrDefault();

        double? dwellMinutes = null;
        string? dwellFormatted = null;

        var start = visit.ArrivedAt ?? gateInEvent?.CapturedAt;
        var end = visit.DepartedAt ?? gateOutEvent?.CapturedAt;

        if (start.HasValue && end.HasValue && end.Value >= start.Value)
        {
            var span = end.Value - start.Value;
            dwellMinutes = Math.Round(span.TotalMinutes, 2);
            dwellFormatted = FormatDwellTime(span);
        }
        else if (start.HasValue && !end.HasValue)
        {
            var span = DateTimeOffset.UtcNow - start.Value;
            dwellMinutes = Math.Round(span.TotalMinutes, 2);
            dwellFormatted = $"{FormatDwellTime(span)} (In Yard)";
        }

        var gateInDto = gateInEvent is not null ? MapReportEventDetail(gateInEvent, imagesByEventId) : null;
        var gateOutDto = gateOutEvent is not null ? MapReportEventDetail(gateOutEvent, imagesByEventId) : null;

        var containers = visit.Containers
            .Select(c => new GateMovementContainerDto(
                c.ContainerNumber,
                c.ContainerNumberConfidence,
                c.ContainerSize,
                c.Position,
                c.CreatedAt))
            .ToArray();

        var allEvents = visit.Events
            .OrderBy(e => e.CapturedAt)
            .Select(e => MapReportEventDetail(e, imagesByEventId))
            .ToArray();

        return new GateMovementReportItemDto(
            visit.Id,
            visit.VisitNumber,
            Status(visit),
            visit.ClientId,
            visit.SiteId,
            visit.TruckNumber,
            visit.TruckNumberConfidence,
            visit.DriverName,
            visit.DriverExternalId,
            visit.ContainerNumber,
            visit.ContainerNumberConfidence,
            visit.ContainerSize,
            visit.ArrivedAt,
            visit.DepartedAt,
            dwellMinutes,
            dwellFormatted,
            visit.CreatedAt,
            visit.UpdatedAt,
            gateInDto,
            gateOutDto,
            containers,
            allEvents);
    }

    private static GateMovementEventDetailDto MapReportEventDetail(
        GateEvent e,
        IReadOnlyDictionary<Guid, IReadOnlyList<ImageMeta>>? imagesByEventId = null)
    {
        var images = imagesByEventId is not null
            ? (imagesByEventId.TryGetValue(e.Id, out var projected)
                ? projected.Select(img => new GateMovementImageDto(
                    img.Id,
                    img.ImageType.ToString().ToUpperInvariant(),
                    img.CameraId,
                    img.CapturedAt,
                    img.ImageUrl,
                    img.SizeBytes,
                    img.Width,
                    img.Height)).ToArray()
                : [])
            : e.Images
                .OrderBy(img => img.CapturedAt)
                .Select(img => new GateMovementImageDto(
                    img.Id,
                    img.ImageType.ToString().ToUpperInvariant(),
                    img.CameraId,
                    img.CapturedAt,
                    img.ImageUrl,
                    img.SizeBytes,
                    img.Width,
                    img.Height))
                .ToArray();

        return new(
            e.Id,
            e.SourceEventId,
            EventType(e.EventType),
            e.DeviceId,
            e.CapturedAt,
            e.ReceivedAt,
            e.CreatedByUserId,
            e.DetectedTruckNumber,
            e.DetectedTruckConfidence,
            e.DetectedContainerNumber,
            e.DetectedContainerConfidence,
            e.DetectedContainerSize,
            images);
    }

    private static string FormatDwellTime(TimeSpan span)
    {
        if (span <= TimeSpan.Zero)
            return "0h 0m";
        if (span.TotalDays >= 1)
            return $"{(int)span.TotalDays}d {span.Hours}h {span.Minutes}m";
        if (span.TotalHours >= 1)
            return $"{(int)span.TotalHours}h {span.Minutes}m";
        return $"{span.Minutes}m {span.Seconds}s";
    }

    private static string FormatAvgDwellDays(double avgDays)
    {
        if (avgDays <= 0)
            return "0 days";

        var rounded = Math.Round(avgDays, 1);
        if (rounded == 1.0)
            return "1 day";

        if (rounded >= 0.1)
            return $"{rounded:0.#} days";

        var hours = Math.Round(avgDays * 24.0, 1);
        if (hours >= 1.0)
            return hours == 1.0 ? "1 hour" : $"{hours:0.#} hours";

        var mins = Math.Max(1, (int)Math.Round(avgDays * 24.0 * 60.0));
        return $"{mins} mins";
    }

    public Task<GateCountsDto> GetGateCountsAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        DateTimeOffset? targetDate,
        bool filterByUser,
        CancellationToken ct)
        => GetGateCountsAsync(clientId, siteId, userId, targetDate, filterByUser, null, null, ct);

    public async Task<GateCountsDto> GetGateCountsAsync(
        Guid clientId,
        Guid siteId,
        Guid userId,
        DateTimeOffset? targetDate,
        bool filterByUser,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct)
    {
        var cacheKey = string.Join('|',
            filterByUser ? userId.ToString("N") : "_",
            targetDate?.UtcDateTime.Date.ToString("yyyy-MM-dd") ?? "_",
            from?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_",
            to?.ToUniversalTime().ToUnixTimeSeconds().ToString() ?? "_");

        if (GateSiteSummaryCache.TryGet<GateCountsDto>(clientId, siteId, "gateCounts", cacheKey, out var cachedCounts)
            && cachedCounts is not null)
        {
            return cachedCounts;
        }

        var now = DateTimeOffset.UtcNow;

        var (windowStart, windowEnd) = ResolveCountsWindow(targetDate, from, to, now);
        var hasStart = windowStart.HasValue;
        var startVal = windowStart ?? now;
        var hasEnd = windowEnd.HasValue;
        var endVal = windowEnd ?? now;

        // Today's calendar window (UTC)
        var todayDate = targetDate?.UtcDateTime.Date ?? now.UtcDateTime.Date;
        var startOfToday = new DateTimeOffset(todayDate, TimeSpan.Zero);
        var endOfToday = startOfToday.AddDays(1);

        if (db.Database.IsNpgsql())
        {
            var fastCounts = await ContainerTimelineSqlHelper.TryQueryGateCountsFromPostgresAsync(
                db, clientId, siteId, userId, filterByUser,
                windowStart, windowEnd, startOfToday, endOfToday,
                targetDate, from, to, ct);
            if (fastCounts is not null)
            {
                var fastActiveAlert = alertReader is not null
                    ? await alertReader.GetActiveAlertCountAsync(clientId, siteId, windowStart, windowEnd, ct)
                    : 0;
                var enrichedCounts = fastCounts with { ActiveAlert = fastActiveAlert };
                GateSiteSummaryCache.Set(clientId, siteId, "gateCounts", cacheKey, enrichedCounts, TimeSpan.FromSeconds(15));
                return enrichedCounts;
            }
        }

        var query =
            from e in db.GateEvents.AsNoTracking()
            join v in db.Visits.AsNoTracking() on e.VisitId equals v.Id
            where e.ClientId == clientId && e.SiteId == siteId
            select new { Event = e, v.GateStatus };

        if (hasStart)
        {
            var minCapturedAt = startVal < startOfToday ? startVal : startOfToday;
            query = query.Where(x => x.Event.CapturedAt >= minCapturedAt);
        }

        var counts = await query
            .GroupBy(_ => 1)
            .Select(g => new
            {
                // Filtered by date/time (default 24 hours)
                TotalCount = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal)),
                TotalGateIn = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && x.Event.EventType == GateEventType.GateIn && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal)),
                TotalGateOut = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && x.Event.EventType == GateEventType.GateOut && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal)),

                // Today's counts
                TodayGateIn = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && x.Event.EventType == GateEventType.GateIn && x.Event.CapturedAt >= startOfToday && x.Event.CapturedAt < endOfToday),
                TodayGateOut = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && x.Event.EventType == GateEventType.GateOut && x.Event.CapturedAt >= startOfToday && x.Event.CapturedAt < endOfToday),

                // Pending / Review counts driven by Visit.GateStatus == "Pending"
                GateInReviewCount = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && x.Event.EventType == GateEventType.GateIn && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal) && x.GateStatus == VisitGateRulesHelper.GateStatusPending),
                GateOutReviewCount = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && x.Event.EventType == GateEventType.GateOut && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal) && x.GateStatus == VisitGateRulesHelper.GateStatusPending),

                // Active / Verified counts driven by Visit.GateStatus == "Active"
                GateInOcrVerifiedCount = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && x.Event.EventType == GateEventType.GateIn && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal) && x.GateStatus == VisitGateRulesHelper.GateStatusActive),
                GateOutOcrVerifiedCount = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && x.Event.EventType == GateEventType.GateOut && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal) && x.GateStatus == VisitGateRulesHelper.GateStatusActive),

                // Combined counts
                InReviewCount = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal) && x.GateStatus == VisitGateRulesHelper.GateStatusPending),
                OcrVerifiedCount = g.Count(x => (!filterByUser || x.Event.CreatedByUserId == userId || x.Event.CreatedByUserId == null) && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal) && x.GateStatus == VisitGateRulesHelper.GateStatusActive),

                // Site-wide totals
                SiteTotalCount = g.Count(x => (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal)),
                SiteTotalGateIn = g.Count(x => x.Event.EventType == GateEventType.GateIn && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal)),
                SiteTotalGateOut = g.Count(x => x.Event.EventType == GateEventType.GateOut && (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal)),
                SiteTodayGateIn = g.Count(x => x.Event.EventType == GateEventType.GateIn && x.Event.CapturedAt >= startOfToday && x.Event.CapturedAt < endOfToday),
                SiteTodayGateOut = g.Count(x => x.Event.EventType == GateEventType.GateOut && x.Event.CapturedAt >= startOfToday && x.Event.CapturedAt < endOfToday),
                SiteInReviewCount = g.Count(x => (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal) && x.GateStatus == VisitGateRulesHelper.GateStatusPending),
                SiteOcrVerifiedCount = g.Count(x => (!hasStart || x.Event.CapturedAt >= startVal) && (!hasEnd || x.Event.CapturedAt <= endVal) && x.GateStatus == VisitGateRulesHelper.GateStatusActive)
            })
            .FirstOrDefaultAsync(ct);

        // Fallback for TodayGateIn / TodayGateOut if today's calendar count is 0 but 24h count has events
        var todayGateIn = counts?.TodayGateIn ?? 0;
        var todayGateOut = counts?.TodayGateOut ?? 0;
        if (targetDate == null && from == null && to == null)
        {
            if (todayGateIn == 0 && (counts?.TotalGateIn ?? 0) > 0)
                todayGateIn = counts!.TotalGateIn;
            if (todayGateOut == 0 && (counts?.TotalGateOut ?? 0) > 0)
                todayGateOut = counts!.TotalGateOut;
        }

        // 1. InYard: total Gate In currently in yard (no date filter applied; only Gate In with no Gate Out yet)
        var inYardVisits = await db.Visits
            .AsNoTracking()
            .Where(v => v.ClientId == clientId && v.SiteId == siteId && v.ArrivedAt != null && v.DepartedAt == null)
            .CountAsync(ct);

        var inYardInventory = await db.InventoryContainers
            .AsNoTracking()
            .Where(c => c.ClientId == clientId && c.SiteId == siteId && c.GateOutAt == null && c.CurrentLocation != "Gate Out")
            .CountAsync(ct);

        var inYardEvents = await db.GateEvents
            .AsNoTracking()
            .Where(e => e.ClientId == clientId && e.SiteId == siteId && !string.IsNullOrEmpty(e.DetectedContainerNumber))
            .GroupBy(e => e.DetectedContainerNumber)
            .Select(g => new
            {
                LastIn = g.Max(x => x.EventType == GateEventType.GateIn ? (DateTimeOffset?)x.CapturedAt : null),
                LastOut = g.Max(x => x.EventType == GateEventType.GateOut ? (DateTimeOffset?)x.CapturedAt : null)
            })
            .CountAsync(x => x.LastIn != null && (x.LastOut == null || x.LastIn > x.LastOut), ct);

        var inYard = Math.Max(inYardVisits, Math.Max(inYardInventory, inYardEvents));

        // 2. Avg Dwell Time calculation in the window (default 24h or specified date)
        // Formula: Average Dwell Time = Total dwell time of containers / Number of containers
        // Where for each container: Dwell Time = Gate Out Time - Gate In Time
        var containerDwellDays = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        // A. From InventoryContainers (window-filtered gate-out)
        var inventoryDwells = await db.InventoryContainers
            .AsNoTracking()
            .Where(c => c.ClientId == clientId && c.SiteId == siteId &&
                        c.GateInAt != null && c.GateOutAt != null &&
                        c.GateOutAt.Value >= c.GateInAt.Value &&
                        (!hasStart || c.GateOutAt.Value >= startVal) && (!hasEnd || c.GateOutAt.Value <= endVal) &&
                        !string.IsNullOrEmpty(c.ContainerNo))
            .Select(c => new { c.ContainerNo, GateIn = c.GateInAt!.Value, GateOut = c.GateOutAt!.Value })
            .ToListAsync(ct);

        foreach (var item in inventoryDwells)
        {
            var days = (item.GateOut - item.GateIn).TotalDays;
            if (days >= 0)
                containerDwellDays[item.ContainerNo.Trim()] = days;
        }

        // B. From GateEvents (window-filtered gate-out)
        var gateOutEvents = await db.GateEvents
            .AsNoTracking()
            .Where(e => e.ClientId == clientId && e.SiteId == siteId &&
                        e.EventType == GateEventType.GateOut &&
                        (!hasStart || e.CapturedAt >= startVal) && (!hasEnd || e.CapturedAt <= endVal) &&
                        !string.IsNullOrEmpty(e.DetectedContainerNumber))
            .Select(e => new { ContainerNo = e.DetectedContainerNumber, GateOut = e.CapturedAt })
            .ToListAsync(ct);

        if (gateOutEvents.Count > 0)
        {
            var containerNumbers = gateOutEvents.Select(x => x.ContainerNo).Distinct().ToList();
            var gateInEvents = await db.GateEvents
                .AsNoTracking()
                .Where(e => e.ClientId == clientId && e.SiteId == siteId &&
                            e.EventType == GateEventType.GateIn &&
                            containerNumbers.Contains(e.DetectedContainerNumber))
                .Select(e => new { ContainerNo = e.DetectedContainerNumber, GateIn = e.CapturedAt })
                .ToListAsync(ct);

            foreach (var go in gateOutEvents)
            {
                var key = go.ContainerNo.Trim();
                if (!containerDwellDays.ContainsKey(key))
                {
                    var gi = gateInEvents
                        .Where(x => string.Equals(x.ContainerNo, key, StringComparison.OrdinalIgnoreCase) && x.GateIn <= go.GateOut)
                        .OrderByDescending(x => x.GateIn)
                        .FirstOrDefault();

                    if (gi != null)
                    {
                        var days = (go.GateOut - gi.GateIn).TotalDays;
                        if (days >= 0)
                            containerDwellDays[key] = days;
                    }
                }
            }
        }

        // C. Fallback: If no completed containers in the window, check all completed containers for the site
        if (containerDwellDays.Count == 0)
        {
            var allInventoryDwells = await db.InventoryContainers
                .AsNoTracking()
                .Where(c => c.ClientId == clientId && c.SiteId == siteId &&
                            c.GateInAt != null && c.GateOutAt != null &&
                            c.GateOutAt.Value >= c.GateInAt.Value &&
                            !string.IsNullOrEmpty(c.ContainerNo))
                .OrderByDescending(c => c.GateOutAt)
                .Take(50)
                .Select(c => new { c.ContainerNo, GateIn = c.GateInAt!.Value, GateOut = c.GateOutAt!.Value })
                .ToListAsync(ct);

            foreach (var item in allInventoryDwells)
            {
                var days = (item.GateOut - item.GateIn).TotalDays;
                if (days >= 0)
                    containerDwellDays[item.ContainerNo.Trim()] = days;
            }
        }

        if (containerDwellDays.Count == 0)
        {
            var recentGateOuts = await db.GateEvents
                .AsNoTracking()
                .Where(e => e.ClientId == clientId && e.SiteId == siteId &&
                            e.EventType == GateEventType.GateOut &&
                            !string.IsNullOrEmpty(e.DetectedContainerNumber))
                .OrderByDescending(e => e.CapturedAt)
                .Take(50)
                .Select(e => new { ContainerNo = e.DetectedContainerNumber, GateOut = e.CapturedAt })
                .ToListAsync(ct);

            if (recentGateOuts.Count > 0)
            {
                var numbers = recentGateOuts.Select(x => x.ContainerNo).Distinct().ToList();
                var allGateIns = await db.GateEvents
                    .AsNoTracking()
                    .Where(e => e.ClientId == clientId && e.SiteId == siteId &&
                                e.EventType == GateEventType.GateIn &&
                                numbers.Contains(e.DetectedContainerNumber))
                    .Select(e => new { ContainerNo = e.DetectedContainerNumber, GateIn = e.CapturedAt })
                    .ToListAsync(ct);

                foreach (var go in recentGateOuts)
                {
                    var key = go.ContainerNo.Trim();
                    if (!containerDwellDays.ContainsKey(key))
                    {
                        var gi = allGateIns
                            .Where(x => string.Equals(x.ContainerNo, key, StringComparison.OrdinalIgnoreCase) && x.GateIn <= go.GateOut)
                            .OrderByDescending(x => x.GateIn)
                            .FirstOrDefault();

                        if (gi != null)
                        {
                            var days = (go.GateOut - gi.GateIn).TotalDays;
                            if (days >= 0)
                                containerDwellDays[key] = days;
                        }
                    }
                }
            }
        }

        string avgDwellFormatted;
        if (containerDwellDays.Count > 0)
        {
            var totalDwellDays = containerDwellDays.Values.Sum();
            var averageDwellDays = totalDwellDays / containerDwellDays.Count;
            avgDwellFormatted = FormatAvgDwellDays(averageDwellDays);
        }
        else
        {
            avgDwellFormatted = "0 days";
        }

        var activeAlert = alertReader is not null
            ? await alertReader.GetActiveAlertCountAsync(clientId, siteId, windowStart, windowEnd, ct)
            : 0;

        var gateInOcr = counts?.GateInOcrVerifiedCount ?? 0;
        var gateOutOcr = counts?.GateOutOcrVerifiedCount ?? 0;
        var totalOcrVerified = gateInOcr + gateOutOcr;

        var inReview = (counts?.GateInReviewCount ?? 0) + (counts?.GateOutReviewCount ?? 0);

        var gateCountsResult = new GateCountsDto(
            ClientId: clientId,
            SiteId: siteId,
            UserId: userId,
            TotalGateIn: counts?.TotalGateIn ?? 0,
            TotalGateOut: counts?.TotalGateOut ?? 0,
            TodayGateIn: todayGateIn,
            TodayGateOut: todayGateOut,
            GateInReviewCount: counts?.GateInReviewCount ?? 0,
            GateOutReviewCount: counts?.GateOutReviewCount ?? 0,
            GateInOcrVerifiedCount: gateInOcr,
            GateOutOcrVerifiedCount: gateOutOcr,
            InReviewCount: inReview,
            OcrVerifiedCount: totalOcrVerified,
            TotalCount: counts?.TotalCount ?? 0,
            SiteTotalGateIn: counts?.SiteTotalGateIn ?? 0,
            SiteTotalGateOut: counts?.SiteTotalGateOut ?? 0,
            SiteTodayGateIn: counts?.SiteTodayGateIn ?? 0,
            SiteTodayGateOut: counts?.SiteTodayGateOut ?? 0,
            SiteInReviewCount: counts?.SiteInReviewCount ?? 0,
            SiteOcrVerifiedCount: counts?.SiteOcrVerifiedCount ?? 0,
            SiteTotalCount: counts?.SiteTotalCount ?? 0,
            InYard: inYard,
            AvgDwellTime: avgDwellFormatted,
            ActiveAlert: activeAlert
        );
        GateSiteSummaryCache.Set(clientId, siteId, "gateCounts", cacheKey, gateCountsResult, TimeSpan.FromSeconds(15));
        return gateCountsResult;
    }

    internal static (DateTimeOffset? WindowStart, DateTimeOffset? WindowEnd) ResolveCountsWindow(
        DateTimeOffset? targetDate,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset now)
    {
        if (from.HasValue || to.HasValue)
        {
            return (from?.ToUniversalTime(), to?.ToUniversalTime());
        }

        if (targetDate.HasValue)
        {
            var date = targetDate.Value.UtcDateTime.Date;
            var start = new DateTimeOffset(date, TimeSpan.Zero);
            return (start, start.AddDays(1));
        }

        return (now.AddHours(-24), now);
    }

    public async Task<GateCountsSeriesResponse> GetGateCountsSeriesAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string bucket,
        string? tz,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var tzInfo = TimeZoneResolver.Resolve(tz);
        var normalizedBucket = string.Equals(bucket, "day", StringComparison.OrdinalIgnoreCase) ? "day" : "hour";

        var windowEnd = to ?? now;
        var windowStart = from ?? windowEnd.AddHours(-24);
        if (windowStart > windowEnd)
        {
            (windowStart, windowEnd) = (windowEnd, windowStart);
        }

        var cacheKey = $"{normalizedBucket}|{tzInfo.Id}|{windowStart.ToUniversalTime().ToUnixTimeSeconds() / 15}|{windowEnd.ToUniversalTime().ToUnixTimeSeconds() / 15}";
        if (GateSiteSummaryCache.TryGet<GateCountsSeriesResponse>(clientId, siteId, "gateSeries", cacheKey, out var cachedSeries)
            && cachedSeries is not null)
        {
            return cachedSeries;
        }

        if (db.Database.IsNpgsql())
        {
            var bucketWindows = BuildBucketWindows(windowStart, windowEnd, normalizedBucket, tzInfo);
            var fast = await ContainerTimelineSqlHelper.TryQueryGateCountsSeriesBucketsFromPostgresAsync(
                db, clientId, siteId, windowStart, windowEnd, bucketWindows, ct);
            if (fast is not null)
            {
                var fastResponse = BuildGateCountsSeriesFromPreaggregated(
                    bucketWindows, normalizedBucket, fast.Value.InCounts, fast.Value.OutCounts, fast.Value.BaselineInYard, fast.Value.InWindowFlips);
                GateSiteSummaryCache.Set(clientId, siteId, "gateSeries", cacheKey, fastResponse, TimeSpan.FromSeconds(15));
                return fastResponse;
            }
        }

        var rangeEvents = await db.GateEvents
            .AsNoTracking()
            .Where(e => e.ClientId == clientId &&
                        e.SiteId == siteId &&
                        e.CapturedAt >= windowStart &&
                        e.CapturedAt <= windowEnd)
            .Select(e => new ValueTuple<GateEventType, DateTimeOffset>(e.EventType, e.CapturedAt))
            .ToListAsync(ct);

        var timelines = await ContainerYardTimelineHelper.LoadTimelinesAsync(db, clientId, siteId, null, ct);

        var response = BuildGateCountsSeries(windowStart, windowEnd, normalizedBucket, tzInfo, rangeEvents, timelines);
        GateSiteSummaryCache.Set(clientId, siteId, "gateSeries", cacheKey, response, TimeSpan.FromSeconds(15));
        return response;
    }

    private static List<(DateTimeOffset Start, DateTimeOffset End, DateTimeOffset SnapshotAt, string AtLabel)> BuildBucketWindows(
        DateTimeOffset windowStart,
        DateTimeOffset windowEnd,
        string normalizedBucket,
        TimeZoneInfo tzInfo)
    {
        var isDay = string.Equals(normalizedBucket, "day", StringComparison.OrdinalIgnoreCase);
        var localStart = TimeZoneInfo.ConvertTime(windowStart, tzInfo);
        var cursorLocal = isDay
            ? new DateTime(localStart.Year, localStart.Month, localStart.Day, 0, 0, 0, DateTimeKind.Unspecified)
            : new DateTime(localStart.Year, localStart.Month, localStart.Day, localStart.Hour, 0, 0, DateTimeKind.Unspecified);

        var maxBuckets = isDay ? 366 : 744;
        var bucketWindows = new List<(DateTimeOffset Start, DateTimeOffset End, DateTimeOffset SnapshotAt, string AtLabel)>();

        while (bucketWindows.Count < maxBuckets)
        {
            var bucketStart = TimeZoneResolver.ToOffsetTime(cursorLocal, tzInfo);
            if (bucketWindows.Count > 0 && bucketStart >= windowEnd)
            {
                break;
            }
            if (bucketWindows.Count == 0 && bucketStart >= windowEnd && windowStart < windowEnd)
            {
                break;
            }

            var nextLocal = isDay ? cursorLocal.AddDays(1) : cursorLocal.AddHours(1);
            var bucketEnd = TimeZoneResolver.ToOffsetTime(nextLocal, tzInfo);
            var snapshotAt = bucketEnd <= windowEnd ? bucketEnd : windowEnd;
            var atLabel = TimeZoneResolver.FormatIsoWithOffset(bucketStart, tzInfo);

            bucketWindows.Add((bucketStart, bucketEnd, snapshotAt, atLabel));
            cursorLocal = nextLocal;

            if (bucketStart >= windowEnd || bucketEnd >= windowEnd)
            {
                break;
            }
        }

        return bucketWindows;
    }

    private static (int[] InCounts, int[] OutCounts) CountEventsByBucket(
        List<(DateTimeOffset Start, DateTimeOffset End, DateTimeOffset SnapshotAt, string AtLabel)> bucketWindows,
        DateTimeOffset windowEnd,
        IReadOnlyList<(GateEventType EventType, DateTimeOffset CapturedAt)> events)
    {
        var inCounts = new int[bucketWindows.Count];
        var outCounts = new int[bucketWindows.Count];

        foreach (var (eventType, capturedAt) in events)
        {
            if (capturedAt > windowEnd)
            {
                continue;
            }

            var idx = FindBucketIndex(bucketWindows, capturedAt);
            if (idx < 0)
            {
                continue;
            }

            if (eventType == GateEventType.GateIn)
            {
                inCounts[idx]++;
            }
            else if (eventType == GateEventType.GateOut)
            {
                outCounts[idx]++;
            }
        }

        return (inCounts, outCounts);
    }

    internal static GateCountsSeriesResponse BuildGateCountsSeriesFromPreaggregated(
        List<(DateTimeOffset Start, DateTimeOffset End, DateTimeOffset SnapshotAt, string AtLabel)> bucketWindows,
        string normalizedBucket,
        int[] inCounts,
        int[] outCounts,
        int baselineInYard,
        IReadOnlyList<(DateTimeOffset Ts, int Delta)> inWindowFlips)
    {
        var items = new List<GateCountsSeriesPointDto>(bucketWindows.Count);
        var flipIdx = 0;
        var runningInYard = baselineInYard;

        for (var i = 0; i < bucketWindows.Count; i++)
        {
            var snap = bucketWindows[i].SnapshotAt;
            while (flipIdx < inWindowFlips.Count && inWindowFlips[flipIdx].Ts <= snap)
            {
                runningInYard += inWindowFlips[flipIdx].Delta;
                flipIdx++;
            }

            items.Add(new GateCountsSeriesPointDto(
                bucketWindows[i].AtLabel,
                inCounts[i],
                outCounts[i],
                runningInYard));
        }

        return new GateCountsSeriesResponse(normalizedBucket, items);
    }

    internal static GateCountsSeriesResponse BuildGateCountsSeriesFromFlips(
        DateTimeOffset windowStart,
        DateTimeOffset windowEnd,
        string normalizedBucket,
        TimeZoneInfo tzInfo,
        IReadOnlyList<(GateEventType EventType, DateTimeOffset CapturedAt)> events,
        IReadOnlyList<(DateTimeOffset Ts, int Delta)> flips)
    {
        var bucketWindows = BuildBucketWindows(windowStart, windowEnd, normalizedBucket, tzInfo);
        var (inCounts, outCounts) = CountEventsByBucket(bucketWindows, windowEnd, events);

        var items = new List<GateCountsSeriesPointDto>(bucketWindows.Count);
        var flipIdx = 0;
        var runningInYard = 0;

        for (var i = 0; i < bucketWindows.Count; i++)
        {
            var snap = bucketWindows[i].SnapshotAt;
            while (flipIdx < flips.Count && flips[flipIdx].Ts <= snap)
            {
                runningInYard += flips[flipIdx].Delta;
                flipIdx++;
            }

            items.Add(new GateCountsSeriesPointDto(
                bucketWindows[i].AtLabel,
                inCounts[i],
                outCounts[i],
                runningInYard));
        }

        return new GateCountsSeriesResponse(normalizedBucket, items);
    }

    internal static GateCountsSeriesResponse BuildGateCountsSeries(
        DateTimeOffset windowStart,
        DateTimeOffset windowEnd,
        string normalizedBucket,
        TimeZoneInfo tzInfo,
        IReadOnlyList<(GateEventType EventType, DateTimeOffset CapturedAt)> events,
        Dictionary<string, List<TimelineStep>> timelines)
    {
        var bucketWindows = BuildBucketWindows(windowStart, windowEnd, normalizedBucket, tzInfo);
        var (inCounts, outCounts) = CountEventsByBucket(bucketWindows, windowEnd, events);

        var items = new List<GateCountsSeriesPointDto>(bucketWindows.Count);
        for (var i = 0; i < bucketWindows.Count; i++)
        {
            var inYard = ContainerYardTimelineHelper.CountInYardAt(timelines, bucketWindows[i].SnapshotAt);
            items.Add(new GateCountsSeriesPointDto(
                bucketWindows[i].AtLabel,
                inCounts[i],
                outCounts[i],
                inYard));
        }

        return new GateCountsSeriesResponse(normalizedBucket, items);
    }

    private static int FindBucketIndex(
        List<(DateTimeOffset Start, DateTimeOffset End, DateTimeOffset SnapshotAt, string AtLabel)> buckets,
        DateTimeOffset ts)
    {
        var lo = 0;
        var hi = buckets.Count - 1;
        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) / 2);
            var b = buckets[mid];
            if (ts < b.Start)
            {
                hi = mid - 1;
            }
            else if (ts >= b.End)
            {
                lo = mid + 1;
            }
            else
            {
                return mid;
            }
        }

        return -1;
    }
}

