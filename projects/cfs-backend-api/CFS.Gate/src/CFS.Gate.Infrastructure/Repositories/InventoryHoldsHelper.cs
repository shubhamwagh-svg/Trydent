using System.Collections.Concurrent;
using System.Globalization;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CFS.Gate.Infrastructure.Repositories;

internal static class InventoryHoldsHelper
{
    private static readonly ConcurrentDictionary<Guid, (DateTimeOffset ExpiresAt, TimeZoneInfo Tz)> SiteTzCache = new();
    private static readonly TimeSpan SiteTzCacheTtl = TimeSpan.FromMinutes(5);

    public static async Task<TimeZoneInfo> ResolveSiteTimeZoneAsync(
        GateDbContext db,
        Guid siteId,
        string? tzOverride,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(tzOverride))
        {
            return TimeZoneResolver.Resolve(tzOverride);
        }

        if (siteId != Guid.Empty
            && SiteTzCache.TryGetValue(siteId, out var cached)
            && cached.ExpiresAt > DateTimeOffset.UtcNow)
        {
            return cached.Tz;
        }

        string? adminTz = null;
        if (siteId != Guid.Empty && db.Database.IsNpgsql())
        {
            var gateConn = db.Database.GetConnectionString();
            if (!string.IsNullOrWhiteSpace(gateConn))
            {
                try
                {
                    var csb = new NpgsqlConnectionStringBuilder(gateConn)
                    {
                        Database = "cfs_admin",
                        Timeout = 2,
                        CommandTimeout = 2
                    };

                    await using var conn = new NpgsqlConnection(csb.ConnectionString);
                    await conn.OpenAsync(ct);

                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT \"TimeZone\" FROM public.\"Sites\" WHERE \"Id\" = @siteId LIMIT 1;";
                    cmd.Parameters.AddWithValue("@siteId", siteId);

                    var scalar = await cmd.ExecuteScalarAsync(ct);
                    if (scalar is string s && !string.IsNullOrWhiteSpace(s))
                    {
                        adminTz = s.Trim();
                    }
                }
                catch
                {
                    // Fall back to default site timezone when cfs_admin is unavailable
                }
            }
        }

        var resolved = TimeZoneResolver.Resolve(adminTz);
        if (siteId != Guid.Empty)
        {
            SiteTzCache[siteId] = (DateTimeOffset.UtcNow.Add(SiteTzCacheTtl), resolved);
        }

        return resolved;
    }

    public static ContainerHoldDto ToDto(InventoryHold h, HoldContainerSummaryDto? container = null) =>
        new(
            Id: h.Id.ToString(),
            Ref: h.Ref,
            Type: h.Type,
            Reason: h.Reason,
            Remarks: h.Remarks ?? h.Notes,
            Status: h.Status,
            CreatedBy: h.CreatedBy,
            CreatedAt: h.CreatedAt,
            ReleasedBy: h.ReleasedBy,
            ReleasedAt: h.ReleasedAt,
            ContainerNo: h.ContainerNo,
            Material: h.Material,
            Notes: h.Notes ?? h.Remarks,
            CreatedByUserId: h.CreatedByUserId,
            ReleasedByUserId: h.ReleasedByUserId,
            ReleaseNote: h.ReleaseNote,
            Container: container);

    public static async Task<Dictionary<string, HoldContainerSummaryDto>> LoadContainerSummariesAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> containerNos,
        IReadOnlyList<InventoryContainer> inMemoryContainers,
        CancellationToken ct)
    {
        var result = new Dictionary<string, HoldContainerSummaryDto>(StringComparer.OrdinalIgnoreCase);
        if (containerNos.Count == 0)
        {
            return result;
        }

        var normalized = containerNos
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(NormalizeNo)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (normalized.Length == 0)
        {
            return result;
        }

        try
        {
            var invRows = await db.InventoryContainers.AsNoTracking()
                .Where(c => c.ClientId == clientId && c.SiteId == siteId && normalized.Contains(c.ContainerNo))
                .OrderByDescending(c => c.UpdatedAt)
                .Select(c => new
                {
                    c.ContainerNo,
                    c.SizeType,
                    c.Line,
                    c.Block,
                    c.Row,
                    c.Bay,
                    c.Tier,
                    c.CurrentLocation,
                    c.CargoDescription
                })
                .ToListAsync(ct);

            foreach (var c in invRows)
            {
                var key = NormalizeNo(c.ContainerNo);
                if (result.ContainsKey(key)) continue;

                var location = FormatLocation(c.Block, c.Row, c.Bay, c.Tier, c.CurrentLocation);
                result[key] = new HoldContainerSummaryDto(
                    SizeType: FormatCompactSizeType(c.SizeType),
                    ShippingLine: !string.IsNullOrWhiteSpace(c.Line) && c.Line != "MSC" ? c.Line : GuessLine(key),
                    Location: location,
                    CargoDescription: c.CargoDescription);
            }
        }
        catch
        {
            // Continue to in-memory / visit lookup fallback
        }

        foreach (var c in inMemoryContainers.Where(x => x.ClientId == clientId && x.SiteId == siteId))
        {
            var key = NormalizeNo(c.ContainerNo);
            if (!normalized.Contains(key, StringComparer.OrdinalIgnoreCase) || result.ContainsKey(key)) continue;

            result[key] = new HoldContainerSummaryDto(
                SizeType: FormatCompactSizeType(c.SizeType),
                ShippingLine: !string.IsNullOrWhiteSpace(c.Line) && c.Line != "MSC" ? c.Line : GuessLine(key),
                Location: FormatLocation(c.Block, c.Row, c.Bay, c.Tier, c.CurrentLocation),
                CargoDescription: c.CargoDescription);
        }

        var missing = normalized.Where(n => !result.ContainsKey(n)).ToArray();
        if (missing.Length > 0)
        {
            try
            {
                var visits = await db.Visits.AsNoTracking()
                    .Include(v => v.Containers)
                    .Where(v => v.ClientId == clientId
                        && v.SiteId == siteId
                        && (missing.Contains(v.ContainerNumber) || v.Containers.Any(vc => missing.Contains(vc.ContainerNumber))))
                    .OrderByDescending(v => v.ArrivedAt ?? v.CreatedAt)
                    .ToListAsync(ct);

                foreach (var v in visits)
                {
                    var vc = v.Containers.FirstOrDefault(x => missing.Contains(NormalizeNo(x.ContainerNumber)));
                    var cn = NormalizeNo(vc?.ContainerNumber ?? v.ContainerNumber);
                    if (string.IsNullOrWhiteSpace(cn) || result.ContainsKey(cn)) continue;

                    var sizeType = FormatCompactSizeType(vc?.ContainerSize ?? v.ContainerSize ?? "40' HC");
                    var location = !string.IsNullOrWhiteSpace(vc?.Location) ? vc.Location!.Trim() : "In Yard";
                    result[cn] = new HoldContainerSummaryDto(
                        SizeType: sizeType,
                        ShippingLine: GuessLine(cn),
                        Location: location,
                        CargoDescription: null);
                }
            }
            catch
            {
                // Ignore if visits unavailable
            }
        }

        return result;
    }

    public static async Task<bool> IsContainerInYardAtSiteAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        string containerNo,
        IReadOnlyList<InventoryContainer> inMemoryContainers,
        CancellationToken ct)
    {
        var cleanNo = NormalizeNo(containerNo);

        try
        {
            var invRows = await db.InventoryContainers.AsNoTracking()
                .Where(c => c.ClientId == clientId && c.SiteId == siteId)
                .OrderByDescending(c => c.UpdatedAt)
                .Select(c => new { c.ContainerNo, c.CurrentLocation, c.GateOutAt })
                .Where(c => c.ContainerNo == cleanNo)
                .ToListAsync(ct);

            if (invRows.Count > 0)
            {
                var latest = invRows[0];
                return latest.CurrentLocation != "Gate Out" && !latest.GateOutAt.HasValue;
            }
        }
        catch
        {
            // Fall back below
        }

        var mem = inMemoryContainers
            .Where(c => c.ClientId == clientId && c.SiteId == siteId && NormalizeNo(c.ContainerNo) == cleanNo)
            .OrderByDescending(c => c.UpdatedAt)
            .FirstOrDefault();

        if (mem is not null)
        {
            return mem.CurrentLocation != "Gate Out" && !mem.GateOutAt.HasValue;
        }

        try
        {
            if (db.Database.IsNpgsql())
            {
                var connStr = db.Database.GetConnectionString();
                if (!string.IsNullOrWhiteSpace(connStr))
                {
                    await using var conn = new NpgsqlConnection(connStr);
                    await conn.OpenAsync(ct);

                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = @"
                        SELECT
                            (v.departed_at IS NOT NULL OR EXISTS (
                                SELECT 1 FROM public.gate_events ge
                                WHERE ge.visit_id = v.id
                                  AND ge.client_id = v.client_id
                                  AND ge.site_id = v.site_id
                                  AND ge.event_type = 'GATE_OUT'
                            )) AS is_gated_out
                        FROM public.visits v
                        LEFT JOIN public.visit_containers vc
                               ON vc.visit_id = v.id AND vc.client_id = v.client_id AND vc.site_id = v.site_id
                        WHERE v.client_id = @clientId
                          AND v.site_id = @siteId
                          AND UPPER(COALESCE(v.review_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
                          AND UPPER(COALESCE(v.docs_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
                          AND UPPER(REGEXP_REPLACE(COALESCE(NULLIF(vc.container_number, ''), v.container_number), '[^A-Za-z0-9]', '', 'g')) = @containerNo
                        ORDER BY COALESCE(v.arrived_at, v.created_at) DESC
                        LIMIT 1;";
                    cmd.Parameters.AddWithValue("@clientId", clientId);
                    cmd.Parameters.AddWithValue("@siteId", siteId);
                    cmd.Parameters.AddWithValue("@containerNo", cleanNo);

                    var scalar = await cmd.ExecuteScalarAsync(ct);
                    if (scalar is bool isGatedOut)
                    {
                        return !isGatedOut;
                    }
                    return false;
                }
            }

            var visits = await db.Visits.AsNoTracking()
                .Include(v => v.Containers)
                .Include(v => v.Events)
                .Where(v => v.ClientId == clientId && v.SiteId == siteId)
                .ToListAsync(ct);

            var matchingVisit = visits
                .Where(v => !IsCancelled(v.ReviewStatus) && !IsCancelled(v.DocsStatus))
                .Where(v => NormalizeNo(v.ContainerNumber) == cleanNo
                    || v.Containers.Any(vc => NormalizeNo(vc.ContainerNumber) == cleanNo))
                .OrderByDescending(v => v.ArrivedAt ?? v.CreatedAt)
                .FirstOrDefault();

            if (matchingVisit is null)
            {
                return false;
            }

            var gatedOut = matchingVisit.DepartedAt.HasValue
                || matchingVisit.Events.Any(e => e.EventType == CFS.Gate.Domain.Enums.GateEventType.GateOut);
            return !gatedOut;
        }
        catch
        {
            return false;
        }
    }

    public static async Task<string> GenerateHoldRefAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        TimeZoneInfo tzInfo,
        DateTimeOffset nowUtc,
        IReadOnlyList<InventoryHold> inMemoryHolds,
        CancellationToken ct)
    {
        var localNow = TimeZoneInfo.ConvertTime(nowUtc, tzInfo);
        var prefix = $"HOLD{localNow:yyyyMMdd}-";

        var existingRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var dbRefs = await db.InventoryHolds.AsNoTracking()
                .Where(h => h.ClientId == clientId && h.SiteId == siteId && h.Ref.StartsWith(prefix))
                .Select(h => h.Ref)
                .ToListAsync(ct);
            existingRefs.UnionWith(dbRefs);
        }
        catch { }

        foreach (var r in inMemoryHolds.Where(h => h.ClientId == clientId && h.SiteId == siteId && h.Ref.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            existingRefs.Add(r.Ref);
        }

        int maxSeq = 0;
        foreach (var r in existingRefs)
        {
            if (r.Length > prefix.Length && int.TryParse(r.AsSpan(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > maxSeq)
            {
                maxSeq = n;
            }
        }

        string candidate;
        do
        {
            maxSeq++;
            candidate = $"{prefix}{maxSeq:D3}";
        }
        while (existingRefs.Contains(candidate));

        return candidate;
    }

    public static HoldsSummaryDto ComputeHoldsSummary(
        IEnumerable<InventoryHold> holds,
        TimeZoneInfo tzInfo,
        DateTimeOffset nowUtc) =>
        ComputeHoldsSummary(
            holds.Select(h => (h.Status, h.Type, h.CreatedAt, h.ReleasedAt)),
            tzInfo,
            nowUtc);

    public static HoldsSummaryDto ComputeHoldsSummary(
        IEnumerable<(string Status, string Type, DateTimeOffset CreatedAt, DateTimeOffset? ReleasedAt)> holds,
        TimeZoneInfo tzInfo,
        DateTimeOffset nowUtc)
    {
        var localNow = TimeZoneInfo.ConvertTime(nowUtc, tzInfo);
        var localTodayStart = TimeZoneResolver.ToOffsetTime(localNow.Date, tzInfo);
        var localTomorrowStart = TimeZoneResolver.ToOffsetTime(localNow.Date.AddDays(1), tzInfo);
        var over48Cutoff = nowUtc.AddHours(-48);

        var onHold = 0;
        var heldOver48h = 0;
        var heldToday = 0;
        var releasedToday = 0;
        var byTypeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var h in holds)
        {
            var isActive = string.Equals(h.Status, "Active", StringComparison.OrdinalIgnoreCase);
            if (isActive)
            {
                onHold++;
                if (h.CreatedAt <= over48Cutoff) heldOver48h++;
                byTypeCounts[h.Type] = byTypeCounts.TryGetValue(h.Type, out var c) ? c + 1 : 1;
            }
            else if (string.Equals(h.Status, "Released", StringComparison.OrdinalIgnoreCase)
                && h.ReleasedAt.HasValue
                && h.ReleasedAt.Value >= localTodayStart
                && h.ReleasedAt.Value < localTomorrowStart)
            {
                releasedToday++;
            }

            if (h.CreatedAt >= localTodayStart && h.CreatedAt < localTomorrowStart)
            {
                heldToday++;
            }
        }

        var byType = byTypeCounts
            .Select(kvp => new HoldTypeCountDto(kvp.Key, kvp.Value))
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Type, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new HoldsSummaryDto(onHold, heldOver48h, heldToday, releasedToday, byType);
    }

    private static bool IsCancelled(string? status) =>
        string.Equals(status, "CANCELLED", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "CANCELED", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "REJECTED", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeNo(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string FormatLocation(string? block, string? row, string? bay, string? tier, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(block) && block != "-")
        {
            return $"{block}-{row}-{bay}-{tier}";
        }
        return !string.IsNullOrWhiteSpace(fallback) ? fallback : "-";
    }

    private static string FormatCompactSizeType(string sizeType)
    {
        if (string.IsNullOrWhiteSpace(sizeType)) return "40HC";
        var s = sizeType.Trim();
        if (s.Equals("40' HC", StringComparison.OrdinalIgnoreCase) || s.Equals("40'HC", StringComparison.OrdinalIgnoreCase)) return "40HC";
        if (s.Equals("40' GP", StringComparison.OrdinalIgnoreCase) || s.Equals("40'GP", StringComparison.OrdinalIgnoreCase)) return "40GP";
        if (s.Equals("20' GP", StringComparison.OrdinalIgnoreCase) || s.Equals("20'GP", StringComparison.OrdinalIgnoreCase)) return "20GP";
        if (s.Equals("45' HC", StringComparison.OrdinalIgnoreCase) || s.Equals("45'HC", StringComparison.OrdinalIgnoreCase)) return "45HC";
        return s;
    }

    private static string GuessLine(string containerNo)
    {
        if (containerNo.Length < 3) return "MSC";
        var prefix = containerNo[..3].ToUpperInvariant();
        return prefix switch
        {
            "MSC" or "MED" => "MSC",
            "MAE" or "MSK" or "APM" => "MAERSK",
            "CMA" or "CMD" or "CGX" or "ANL" => "CMA CGM",
            "HLC" or "HLG" or "HLX" or "SUD" => "HAPAG-LLOYD",
            "COS" or "CCL" => "COSCO",
            "EGL" or "EMC" or "EIS" => "EVERGREEN",
            "ONE" or "KKF" or "NYK" or "MOL" => "ONE",
            _ => prefix
        };
    }
}
