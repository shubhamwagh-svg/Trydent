using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.Text;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CFS.Gate.Infrastructure.Repositories;

internal static class InventoryDwellSqlHelper
{
    public const int MaxExportRows = 20_000;

    private static readonly ConcurrentDictionary<string, (DateTimeOffset ExpiresAt, DwellSummaryDto Data)> SummaryCache = new();
    private static readonly TimeSpan SummaryCacheTtl = TimeSpan.FromSeconds(60);

    public static void InvalidateSiteCache(Guid clientId, Guid siteId)
    {
        var prefix = $"{clientId:N}|{siteId:N}|";
        foreach (var key in SummaryCache.Keys)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal))
            {
                SummaryCache.TryRemove(key, out _);
            }
        }

        GateSiteSummaryCache.InvalidateSite(clientId, siteId);
    }

    public static readonly (int T0, int T1, int T2, int T3) DefaultTierEdges = (3, 7, 14, 30);

    public static (int T0, int T1, int T2, int T3) NormalizeTierEdges(IReadOnlyList<int>? tierDays)
    {
        if (tierDays is { Count: 4 }
            && tierDays[0] > 0
            && tierDays[1] > tierDays[0]
            && tierDays[2] > tierDays[1]
            && tierDays[3] > tierDays[2])
        {
            return (tierDays[0], tierDays[1], tierDays[2], tierDays[3]);
        }

        return DefaultTierEdges;
    }

    public static bool TryGetCachedSummary(
        Guid clientId,
        Guid siteId,
        int compareDays,
        (int T0, int T1, int T2, int T3) edges,
        DateTimeOffset? at,
        DateTimeOffset? from,
        DateTimeOffset? to,
        out DwellSummaryDto? cached)
    {
        if (at.HasValue || from.HasValue || to.HasValue)
        {
            cached = null;
            return false;
        }

        var key = BuildCacheKey(clientId, siteId, compareDays, edges);
        if (SummaryCache.TryGetValue(key, out var entry) && entry.ExpiresAt > DateTimeOffset.UtcNow)
        {
            cached = entry.Data;
            return true;
        }

        cached = null;
        return false;
    }

    public static void SetCachedSummary(
        Guid clientId,
        Guid siteId,
        int compareDays,
        (int T0, int T1, int T2, int T3) edges,
        DateTimeOffset? at,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DwellSummaryDto data)
    {
        if (at.HasValue || from.HasValue || to.HasValue)
        {
            return;
        }

        var key = BuildCacheKey(clientId, siteId, compareDays, edges);
        SummaryCache[key] = (DateTimeOffset.UtcNow.Add(SummaryCacheTtl), data);
    }

    private static string BuildCacheKey(
        Guid clientId,
        Guid siteId,
        int compareDays,
        (int T0, int T1, int T2, int T3) edges) =>
        $"{clientId:N}|{siteId:N}|{compareDays}|{edges.T0}-{edges.T1}-{edges.T2}-{edges.T3}";

    public static List<DwellTierDto> BuildTiers(
        (int T0, int T1, int T2, int T3) edges,
        int now0, int now1, int now2, int now3, int now4,
        int past0, int past1, int past2, int past3, int past4) =>
    [
        new($"0-{edges.T0}", 0, edges.T0, now0, past0),
        new($"{edges.T0 + 1}-{edges.T1}", edges.T0 + 1, edges.T1, now1, past1),
        new($"{edges.T1 + 1}-{edges.T2}", edges.T1 + 1, edges.T2, now2, past2),
        new($"{edges.T2 + 1}-{edges.T3}", edges.T2 + 1, edges.T3, now3, past3),
        new($">{edges.T3}", edges.T3 + 1, null, now4, past4)
    ];

    public static Task<DwellSummaryDto?> TryQueryDwellSummaryFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        DateTimeOffset refDate,
        DateTimeOffset pastDate,
        (int T0, int T1, int T2, int T3) edges,
        CancellationToken ct) =>
        TryQueryDwellSummaryFromPostgresAsync(db, clientId, siteId, refDate, pastDate, edges, from: null, ct);

    public static async Task<DwellSummaryDto?> TryQueryDwellSummaryFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        DateTimeOffset refDate,
        DateTimeOffset pastDate,
        (int T0, int T1, int T2, int T3) edges,
        DateTimeOffset? from,
        CancellationToken ct)
    {
        if (!db.Database.IsNpgsql())
        {
            return null;
        }

        var connStr = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connStr))
        {
            return null;
        }

        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync(ct);

        var cteSql = BuildUnifiedContainerCteSql(filterExactContainer: false);
        var sql = $@"
{cteSql},
scored AS (
    SELECT
        (gate_in_at <= @refDate
         AND NOT ((gate_out_at IS NOT NULL AND gate_out_at <= @refDate) OR (gate_out_at IS NULL AND raw_location = 'Gate Out'))
         AND (@fromUtc IS NULL OR gate_in_at >= @fromUtc)) AS is_now,
        FLOOR(GREATEST(0, EXTRACT(EPOCH FROM (@refDate - gate_in_at)) / 86400.0))::int AS dwell_now,
        (gate_in_at <= @pastDate
         AND NOT ((gate_out_at IS NOT NULL AND gate_out_at <= @pastDate) OR (gate_out_at IS NULL AND raw_location = 'Gate Out'))
         AND (@fromUtc IS NULL OR gate_in_at >= @fromUtc)) AS is_past,
        FLOOR(GREATEST(0, EXTRACT(EPOCH FROM (@pastDate - gate_in_at)) / 86400.0))::int AS dwell_past
    FROM computed
)
SELECT
    COUNT(*) FILTER (WHERE is_now)::int AS in_yard_now,
    COALESCE(ROUND(AVG(dwell_now) FILTER (WHERE is_now)::numeric, 1), 0)::double precision AS avg_dwell_now,
    COUNT(*) FILTER (WHERE is_now AND dwell_now <= @t0)::int AS now_0,
    COUNT(*) FILTER (WHERE is_now AND dwell_now >= (@t0 + 1) AND dwell_now <= @t1)::int AS now_1,
    COUNT(*) FILTER (WHERE is_now AND dwell_now >= (@t1 + 1) AND dwell_now <= @t2)::int AS now_2,
    COUNT(*) FILTER (WHERE is_now AND dwell_now >= (@t2 + 1) AND dwell_now <= @t3)::int AS now_3,
    COUNT(*) FILTER (WHERE is_now AND dwell_now >= (@t3 + 1))::int AS now_4,
    COUNT(*) FILTER (WHERE is_past)::int AS in_yard_past,
    COUNT(*) FILTER (WHERE is_past AND dwell_past <= @t0)::int AS past_0,
    COUNT(*) FILTER (WHERE is_past AND dwell_past >= (@t0 + 1) AND dwell_past <= @t1)::int AS past_1,
    COUNT(*) FILTER (WHERE is_past AND dwell_past >= (@t1 + 1) AND dwell_past <= @t2)::int AS past_2,
    COUNT(*) FILTER (WHERE is_past AND dwell_past >= (@t2 + 1) AND dwell_past <= @t3)::int AS past_3,
    COUNT(*) FILTER (WHERE is_past AND dwell_past >= (@t3 + 1))::int AS past_4
FROM scored;";

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@nowUtc", DateTimeOffset.UtcNow);
        cmd.Parameters.AddWithValue("@refDate", refDate.ToUniversalTime());
        cmd.Parameters.AddWithValue("@pastDate", pastDate.ToUniversalTime());
        cmd.Parameters.AddWithValue("@fromUtc", from.HasValue ? from.Value.ToUniversalTime() : DBNull.Value);
        cmd.Parameters.AddWithValue("@t0", edges.T0);
        cmd.Parameters.AddWithValue("@t1", edges.T1);
        cmd.Parameters.AddWithValue("@t2", edges.T2);
        cmd.Parameters.AddWithValue("@t3", edges.T3);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return new DwellSummaryDto(
                refDate,
                0,
                0.0,
                BuildTiers(edges, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
                0);
        }

        var tiers = BuildTiers(
            edges,
            reader.GetInt32(2),
            reader.GetInt32(3),
            reader.GetInt32(4),
            reader.GetInt32(5),
            reader.GetInt32(6),
            reader.GetInt32(8),
            reader.GetInt32(9),
            reader.GetInt32(10),
            reader.GetInt32(11),
            reader.GetInt32(12));

        return new DwellSummaryDto(
            refDate,
            reader.GetInt32(0),
            reader.GetDouble(1),
            tiers,
            reader.GetInt32(7));
    }

    public static bool CanUseFastSqlForContainers(InventorySearchCriteria criteria) => true;

    public sealed record FastContainerRow(
        string RowId,
        string ContainerNo,
        string SizeType,
        string IsoCode,
        string Line,
        string FullEmpty,
        string CargoType,
        string EffectiveStatus,
        string EffectiveLocation,
        string? Block,
        string? Row,
        string? Bay,
        string? Tier,
        string EffectiveYardStatus,
        DateTimeOffset GateInAt,
        DateTimeOffset? GateOutAt,
        int DaysInYard,
        int ActiveHolds,
        bool DamageFlag,
        string SealNo,
        string CustomerName,
        string Cha,
        string BookingNo,
        string BoeNo,
        bool Hazardous,
        bool Reefer,
        DateTimeOffset LastUpdatedAt,
        string? GatePassNo,
        string[] ActiveHoldTypes,
        int TotalCount,
        string? TruckNumber = null,
        string? TaskId = "-",
        string? TaskStatus = "-",
        string? TaskDestination = "-",
        string? Zone = null,
        double? ReeferTemperatureC = null,
        bool? PowerConnected = null,
        int? MaxGrossKg = null,
        int? PayloadKg = null,
        string? ManufactureDate = null);

    public static async Task<IReadOnlyList<FastContainerRow>?> TryQueryAllContainerRowsFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        string? exactContainerNo,
        CancellationToken ct)
    {
        if (!db.Database.IsNpgsql())
        {
            return null;
        }

        var connStr = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connStr))
        {
            return null;
        }

        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var cmd = new NpgsqlCommand { Connection = conn };
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@nowUtc", now);

        var cleanExact = string.IsNullOrWhiteSpace(exactContainerNo)
            ? null
            : new string(exactContainerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

        if (!string.IsNullOrEmpty(cleanExact))
        {
            cmd.Parameters.AddWithValue("@exactContainerNo", cleanExact);
        }

        var cteSql = BuildUnifiedContainerCteSql(!string.IsNullOrEmpty(cleanExact));
        cmd.CommandText = $@"
{cteSql}
SELECT
    row_id, container_no, size_type, iso_code, line, full_empty, cargo_type,
    effective_status, effective_location, block, row_no, bay, tier, effective_yard_status,
    gate_in_at, gate_out_at, days_in_yard, active_holds, damage_flag, seal_no,
    customer_name, cha, booking_no, boe_no, hazardous, reefer, last_updated_at, gate_pass_no,
    active_hold_types,
    0::int AS total_count,
    truck_number
FROM enriched;";

        await using (cmd)
        {
            var rows = await ReadFastContainerRowsAsync(cmd, ct);
            return rows;
        }
    }

    public static async Task<(IReadOnlyList<FastContainerRow> Rows, int TotalCount)?> TryQueryContainersFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        InventorySearchCriteria criteria,
        int? limitOverride,
        int offsetOverride,
        CancellationToken ct)
    {
        if (!db.Database.IsNpgsql() || !CanUseFastSqlForContainers(criteria))
        {
            return null;
        }

        var connStr = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connStr))
        {
            return null;
        }

        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var cmd = new NpgsqlCommand { Connection = conn };
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@nowUtc", now);

        var whereClauses = BuildWhereClauses(criteria, cmd);
        var orderBy = BuildOrderByClause(criteria.Sort);

        var effectiveLimit = limitOverride ?? criteria.PageSize;
        cmd.Parameters.AddWithValue("@limitVal", effectiveLimit);
        cmd.Parameters.AddWithValue("@offsetVal", offsetOverride);

        var cteSql = BuildUnifiedContainerCteSql(filterExactContainer: false);
        cmd.CommandText = $@"
{cteSql}
SELECT
    row_id, container_no, size_type, iso_code, line, full_empty, cargo_type,
    effective_status, effective_location, block, row_no, bay, tier, effective_yard_status,
    gate_in_at, gate_out_at, days_in_yard, active_holds, damage_flag, seal_no,
    customer_name, cha, booking_no, boe_no, hazardous, reefer, last_updated_at, gate_pass_no,
    active_hold_types,
    COUNT(*) OVER()::int AS total_count,
    truck_number
FROM enriched
{whereClauses}
ORDER BY {orderBy}
LIMIT @limitVal OFFSET @offsetVal;";

        await using (cmd)
        {
            var rows = await ReadFastContainerRowsAsync(cmd, ct);
            var totalCount = rows.Count > 0 ? rows[0].TotalCount : 0;
            return (rows, totalCount);
        }
    }

    internal static string BuildUnifiedContainerCteSql(bool filterExactContainer)
    {
        var visitExactFilter = filterExactContainer
            ? " AND UPPER(REGEXP_REPLACE(COALESCE(NULLIF(vc.container_number, ''), v.container_number), '[^A-Za-z0-9]', '', 'g')) = @exactContainerNo"
            : string.Empty;
        var invExactFilter = filterExactContainer
            ? " AND UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')) = @exactContainerNo"
            : string.Empty;
        var holdExactFilter = filterExactContainer
            ? " AND UPPER(REGEXP_REPLACE(h.container_no, '[^A-Za-z0-9]', '', 'g')) = @exactContainerNo"
            : string.Empty;

        return $@"
WITH visit_event_bounds AS (
    SELECT
        ge.visit_id,
        MIN(ge.captured_at) FILTER (WHERE ge.event_type = 'GATE_IN') AS gate_in_at,
        MAX(ge.captured_at) FILTER (WHERE ge.event_type = 'GATE_OUT') AS gate_out_at
    FROM public.gate_events ge
    WHERE ge.client_id = @clientId AND ge.site_id = @siteId
    GROUP BY ge.visit_id
),
visit_containers_expanded AS (
    SELECT DISTINCT ON (UPPER(REGEXP_REPLACE(COALESCE(NULLIF(vc.container_number, ''), v.container_number), '[^A-Za-z0-9]', '', 'g')))
        v.id::text AS row_id,
        UPPER(REGEXP_REPLACE(COALESCE(NULLIF(vc.container_number, ''), v.container_number), '[^A-Za-z0-9]', '', 'g')) AS container_no,
        COALESCE(NULLIF(NULLIF(BTRIM(vc.container_size), ''), '-'), NULLIF(NULLIF(BTRIM(v.container_size), ''), '-'), '') AS size_type,
        NULLIF(BTRIM(vc.location), '') AS visit_location,
        COALESCE(v.arrived_at, ve.gate_in_at, v.created_at) AS gate_in_at,
        COALESCE(v.departed_at, ve.gate_out_at) AS gate_out_at,
        COALESCE(vc.damage_flag, FALSE) AS damage_flag,
        COALESCE(NULLIF(BTRIM(v.seal_no), ''), NULLIF(BTRIM(vc.seal_no), ''), '-') AS seal_no,
        COALESCE(NULLIF(BTRIM(v.booking_no), ''), '-') AS booking_no,
        COALESCE(vc.hazardous, FALSE) AS hazardous,
        v.gate_pass_no,
        NULLIF(BTRIM(v.truck_number), '') AS truck_number
    FROM public.visits v
    LEFT JOIN public.visit_containers vc
           ON vc.visit_id = v.id AND vc.client_id = v.client_id AND vc.site_id = v.site_id
    LEFT JOIN visit_event_bounds ve
           ON ve.visit_id = v.id
    WHERE v.client_id = @clientId
      AND v.site_id = @siteId
      AND UPPER(COALESCE(v.review_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
      AND UPPER(COALESCE(v.docs_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
      AND COALESCE(NULLIF(vc.container_number, ''), v.container_number) IS NOT NULL{visitExactFilter}
    ORDER BY
        UPPER(REGEXP_REPLACE(COALESCE(NULLIF(vc.container_number, ''), v.container_number), '[^A-Za-z0-9]', '', 'g')),
        COALESCE(v.arrived_at, ve.gate_in_at, v.created_at) DESC
),
inv_dedup AS (
    SELECT DISTINCT ON (UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')))
        ic.id::text AS row_id,
        UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')) AS container_no,
        ic.size_type,
        ic.iso_code,
        ic.line,
        ic.full_empty,
        ic.cargo_type,
        ic.status,
        ic.current_location,
        ic.block,
        ic.row,
        ic.bay,
        ic.tier,
        ic.gate_in_at,
        ic.gate_out_at,
        ic.damage_flag,
        ic.seal_no,
        ic.customer_name,
        ic.cha,
        ic.booking_no,
        ic.boe_no,
        ic.hazardous,
        ic.reefer,
        ic.updated_at
    FROM public.inventory_containers ic
    WHERE ic.client_id = @clientId AND ic.site_id = @siteId{invExactFilter}
    ORDER BY UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')), ic.updated_at DESC
),
active_holds AS (
    SELECT
        UPPER(REGEXP_REPLACE(h.container_no, '[^A-Za-z0-9]', '', 'g')) AS container_no,
        COUNT(*)::int AS active_holds,
        COALESCE(ARRAY_AGG(DISTINCT h.type ORDER BY h.type) FILTER (WHERE h.type IS NOT NULL), ARRAY[]::text[]) AS active_hold_types
    FROM public.inventory_holds h
    WHERE h.client_id = @clientId AND h.site_id = @siteId AND h.status = 'Active'{holdExactFilter}
    GROUP BY 1
),
combined AS (
    SELECT
        COALESCE(inv.row_id, vr.row_id) AS row_id,
        COALESCE(inv.container_no, vr.container_no) AS container_no,
        COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') AS size_type,
        COALESCE(
            NULLIF(NULLIF(BTRIM(inv.iso_code), ''), '-'),
            CASE
                WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') = '' THEN ''
                WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') ~* '(Reefer|(^|[^A-Za-z])RF([^A-Za-z]|$))' THEN
                    CASE WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') LIKE '%20%' THEN '22R1' ELSE '45R1' END
                WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') ~* '(Tank|(^|[^A-Za-z])TK([^A-Za-z]|$))' THEN
                    CASE WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') LIKE '%20%' THEN '22T1' ELSE '42T1' END
                WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') ~* '((^|[^A-Za-z])OT([^A-Za-z]|$)|Open ?Top)' THEN
                    CASE WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') LIKE '%20%' THEN '22U1' ELSE '42U1' END
                WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') LIKE '%45%' THEN 'L5G1'
                WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') LIKE '%20%' THEN
                    CASE WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') ~* '(^|[^A-Za-z])(HC|HQ)([^A-Za-z]|$)|HIGH.?CUBE' THEN '25G1' ELSE '22G1' END
                WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') LIKE '%40%' THEN
                    CASE WHEN COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') ~* '(^|[^A-Za-z])(HC|HQ)([^A-Za-z]|$)|HIGH.?CUBE' THEN '45G1' ELSE '42G1' END
                ELSE ''
            END
        ) AS iso_code,
        COALESCE(NULLIF(NULLIF(BTRIM(inv.line), ''), '-'), '') AS explicit_line,
        COALESCE(NULLIF(BTRIM(inv.full_empty), ''), 'Full') AS full_empty,
        COALESCE(NULLIF(BTRIM(inv.cargo_type), ''), 'Import') AS cargo_type,
        COALESCE(inv.status, 'Import') AS raw_status,
        COALESCE(inv.current_location, vr.visit_location, '-') AS raw_location,
        NULLIF(NULLIF(BTRIM(inv.block), ''), '-') AS block,
        NULLIF(NULLIF(BTRIM(inv.row), ''), '-') AS row_no,
        NULLIF(NULLIF(BTRIM(inv.bay), ''), '-') AS bay,
        NULLIF(NULLIF(BTRIM(inv.tier), ''), '-') AS tier,
        CASE
            WHEN inv.container_no IS NOT NULL THEN COALESCE(inv.gate_in_at, vr.gate_in_at, inv.updated_at)
            ELSE vr.gate_in_at
        END AS gate_in_at,
        CASE
            WHEN inv.container_no IS NOT NULL THEN COALESCE(inv.gate_out_at, vr.gate_out_at)
            ELSE vr.gate_out_at
        END AS gate_out_at,
        COALESCE(inv.damage_flag, vr.damage_flag, FALSE) AS damage_flag,
        COALESCE(NULLIF(BTRIM(inv.seal_no), ''), vr.seal_no, '-') AS seal_no,
        CASE WHEN inv.customer_name IS NOT NULL AND BTRIM(inv.customer_name) <> '' AND BTRIM(inv.customer_name) <> 'ABC Logistics' THEN BTRIM(inv.customer_name) ELSE '-' END AS customer_name,
        COALESCE(NULLIF(BTRIM(inv.cha), ''), '-') AS cha,
        COALESCE(NULLIF(BTRIM(inv.booking_no), ''), vr.booking_no, '-') AS booking_no,
        COALESCE(NULLIF(BTRIM(inv.boe_no), ''), '-') AS boe_no,
        COALESCE(inv.hazardous, FALSE) OR COALESCE(vr.hazardous, FALSE) AS hazardous,
        COALESCE(inv.reefer, FALSE)
            OR SUBSTRING(UPPER(COALESCE(NULLIF(NULLIF(BTRIM(inv.iso_code), ''), '-'), '')) FROM 3 FOR 1) = 'R'
            OR COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') ~* '(Reefer|(^|[^A-Za-z])RF([^A-Za-z]|$))' AS reefer,
        COALESCE(inv.updated_at, COALESCE(vr.gate_out_at, vr.gate_in_at)) AS last_updated_at,
        vr.gate_pass_no,
        COALESCE(ah.active_holds, 0) AS active_holds,
        COALESCE(ah.active_hold_types, ARRAY[]::text[]) AS active_hold_types,
        vr.truck_number
    FROM visit_containers_expanded vr
    FULL OUTER JOIN inv_dedup inv ON inv.container_no = vr.container_no
    LEFT JOIN active_holds ah ON ah.container_no = COALESCE(inv.container_no, vr.container_no)
),
computed AS (
    SELECT
        *,
        (gate_out_at IS NOT NULL OR raw_location = 'Gate Out') AS is_gated_out,
        FLOOR(GREATEST(0, EXTRACT(EPOCH FROM (COALESCE(gate_out_at, @nowUtc) - gate_in_at)) / 86400.0))::int AS days_in_yard
    FROM combined
    WHERE container_no IS NOT NULL
      AND LENGTH(container_no) >= 4
      AND container_no NOT LIKE 'MSCU0000000%'
      AND container_no NOT LIKE '%PENDING%'
      AND container_no NOT LIKE '%UNKNOWN%'
      AND gate_in_at IS NOT NULL
),
enriched AS (
    SELECT
        row_id,
        container_no,
        size_type,
        iso_code,
        CASE
            WHEN explicit_line <> '' THEN explicit_line
            WHEN LEFT(container_no, 3) IN ('MSC', 'MED') THEN 'MSC'
            WHEN LEFT(container_no, 3) IN ('MAE', 'MSK', 'APM') THEN 'MAERSK'
            WHEN LEFT(container_no, 3) IN ('CMA', 'CMD', 'CGX', 'ANL') THEN 'CMA CGM'
            WHEN LEFT(container_no, 3) IN ('HLC', 'HLG', 'HLX', 'SUD') THEN 'HAPAG-LLOYD'
            WHEN LEFT(container_no, 3) IN ('COS', 'CCL') THEN 'COSCO'
            WHEN LEFT(container_no, 3) IN ('EGL', 'EMC', 'EIS') THEN 'EVERGREEN'
            WHEN LEFT(container_no, 3) IN ('ONE', 'KKF', 'NYK', 'MOL') THEN 'ONE'
            WHEN LEFT(container_no, 3) IN ('YML', 'YMM') THEN 'YANG MING'
            WHEN LEFT(container_no, 3) IN ('WHL', 'WHS') THEN 'WAN HAI'
            WHEN LEFT(container_no, 3) IN ('ZIM', 'ZCS') THEN 'ZIM'
            WHEN LEFT(container_no, 3) IN ('HDM', 'HMM') THEN 'HMM'
            WHEN LEFT(container_no, 3) IN ('OOL', 'OOC') THEN 'OOCL'
            WHEN LEFT(container_no, 3) IN ('PIL', 'PCI') THEN 'PIL'
            WHEN LEFT(container_no, 3) = 'KMT' THEN 'KMTC'
            WHEN LEFT(container_no, 3) = 'TSL' THEN 'TS LINES'
            WHEN LEFT(container_no, 3) = 'SIT' THEN 'SITC'
            WHEN LEFT(container_no, 3) IN ('TGH', 'TRH') THEN 'TRITON'
            WHEN LEFT(container_no, 3) = 'TEX' THEN 'TEXTAINER'
            ELSE LEFT(container_no, 3)
        END AS line,
        full_empty,
        cargo_type,
        CASE
            WHEN is_gated_out THEN 'Gate-Out'
            WHEN active_holds > 0 THEN 'Special Hold'
            ELSE raw_status
        END AS effective_status,
        CASE
            WHEN is_gated_out THEN 'Gate Out'
            WHEN block IS NOT NULL THEN block || '-' || COALESCE(row_no, '') || '-' || COALESCE(bay, '') || '-' || COALESCE(tier, '')
            WHEN raw_location IS NOT NULL AND BTRIM(raw_location) <> '' AND raw_location <> 'In Yard' THEN raw_location
            ELSE '-'
        END AS effective_location,
        CASE WHEN is_gated_out THEN NULL ELSE block END AS block,
        CASE WHEN is_gated_out THEN NULL ELSE row_no END AS row_no,
        CASE WHEN is_gated_out THEN NULL ELSE bay END AS bay,
        CASE WHEN is_gated_out THEN NULL ELSE tier END AS tier,
        CASE
            WHEN is_gated_out THEN 'Gate Out'
            WHEN days_in_yard > 7 THEN 'Overstay'
            ELSE 'In Yard'
        END AS effective_yard_status,
        gate_in_at,
        gate_out_at,
        days_in_yard,
        active_holds,
        damage_flag,
        seal_no,
        customer_name,
        cha,
        booking_no,
        boe_no,
        hazardous,
        reefer,
        last_updated_at,
        gate_pass_no,
        active_hold_types,
        truck_number
    FROM computed
)";
    }

    private static async Task<List<FastContainerRow>> ReadFastContainerRowsAsync(
        NpgsqlCommand cmd,
        CancellationToken ct)
    {
        var rows = new List<FastContainerRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var activeHoldTypes = reader.IsDBNull(28) ? Array.Empty<string>() : reader.GetFieldValue<string[]>(28);
            var totalCount = reader.GetInt32(29);
            var truckNumber = reader.FieldCount > 30 && !reader.IsDBNull(30) ? reader.GetString(30) : null;
            rows.Add(new FastContainerRow(
                RowId: reader.GetString(0),
                ContainerNo: reader.GetString(1),
                SizeType: reader.GetString(2),
                IsoCode: reader.GetString(3),
                Line: reader.GetString(4),
                FullEmpty: reader.GetString(5),
                CargoType: reader.GetString(6),
                EffectiveStatus: reader.GetString(7),
                EffectiveLocation: reader.GetString(8),
                Block: reader.IsDBNull(9) ? null : reader.GetString(9),
                Row: reader.IsDBNull(10) ? null : reader.GetString(10),
                Bay: reader.IsDBNull(11) ? null : reader.GetString(11),
                Tier: reader.IsDBNull(12) ? null : reader.GetString(12),
                EffectiveYardStatus: reader.GetString(13),
                GateInAt: reader.GetFieldValue<DateTimeOffset>(14),
                GateOutAt: reader.IsDBNull(15) ? null : reader.GetFieldValue<DateTimeOffset>(15),
                DaysInYard: reader.GetInt32(16),
                ActiveHolds: reader.GetInt32(17),
                DamageFlag: reader.GetBoolean(18),
                SealNo: reader.GetString(19),
                CustomerName: reader.GetString(20),
                Cha: reader.GetString(21),
                BookingNo: reader.GetString(22),
                BoeNo: reader.GetString(23),
                Hazardous: reader.GetBoolean(24),
                Reefer: reader.GetBoolean(25),
                LastUpdatedAt: reader.GetFieldValue<DateTimeOffset>(26),
                GatePassNo: reader.IsDBNull(27) ? null : reader.GetString(27),
                ActiveHoldTypes: activeHoldTypes,
                TotalCount: totalCount,
                TruckNumber: truckNumber));
        }

        return rows;
    }

    internal static string BuildWhereClauses(InventorySearchCriteria criteria, NpgsqlCommand cmd)
    {
        var conditions = new List<string>();
        int pIdx = 0;
        string NextParam(object value)
        {
            var name = $"@p{pIdx++}";
            cmd.Parameters.AddWithValue(name, value);
            return name;
        }

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var clean = new string(criteria.Search.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
            if (!string.IsNullOrEmpty(clean))
            {
                var p = NextParam($"%{clean}%");
                conditions.Add($"(container_no LIKE {p} OR UPPER(REGEXP_REPLACE(booking_no, '[^A-Za-z0-9]', '', 'g')) LIKE {p} OR UPPER(REGEXP_REPLACE(boe_no, '[^A-Za-z0-9]', '', 'g')) LIKE {p})");
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.Status) && !criteria.Status.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedStatus = NormalizeYardStatusToken(criteria.Status);
            if (normalizedStatus == "IN YARD")
            {
                conditions.Add("UPPER(effective_yard_status) IN ('IN YARD', 'OVERSTAY')");
            }
            else if (normalizedStatus == "OVERSTAY")
            {
                conditions.Add("UPPER(effective_yard_status) = 'OVERSTAY'");
            }
            else if (normalizedStatus == "GATE OUT")
            {
                conditions.Add("UPPER(effective_yard_status) = 'GATE OUT'");
            }
            else
            {
                var p = NextParam(criteria.Status.Trim());
                conditions.Add($"UPPER(effective_status) = UPPER({p})");
            }
        }

        if (criteria.YardStatuses is { Count: > 0 })
        {
            var normalizedStatuses = criteria.YardStatuses
                .Where(s => !string.IsNullOrWhiteSpace(s) && !s.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
                .Select(s => NormalizeYardStatusToken(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (normalizedStatuses.Length > 0)
            {
                var p = NextParam(normalizedStatuses);
                conditions.Add($"UPPER(effective_yard_status) = ANY({p})");
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.Size) && !criteria.Size.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var sz = criteria.Size.Trim();
            if (sz == "20")
            {
                conditions.Add("(size_type ILIKE '%20%' OR LEFT(UPPER(COALESCE(iso_code, '')), 1) = '2')");
            }
            else if (sz == "40")
            {
                conditions.Add("(size_type ILIKE '%40%' OR LEFT(UPPER(COALESCE(iso_code, '')), 1) = '4')");
            }
            else if (sz == "45")
            {
                conditions.Add("(size_type ILIKE '%45%' OR LEFT(UPPER(COALESCE(iso_code, '')), 1) = 'L')");
            }
            else
            {
                var p = NextParam($"%{sz}%");
                conditions.Add($"size_type ILIKE {p}");
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.Type) && !criteria.Type.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            const string sqlReefer = "(reefer = TRUE OR SUBSTRING(UPPER(COALESCE(iso_code, '')) FROM 3 FOR 1) = 'R' OR size_type ~* '(Reefer|(^|[^A-Za-z])RF([^A-Za-z]|$))')";
            const string sqlHc = "(SUBSTRING(UPPER(COALESCE(iso_code, '')) FROM 2 FOR 1) = '5' OR size_type ~* '(^|[^A-Za-z])(HC|HQ)([^A-Za-z]|$)|HIGH.?CUBE')";
            const string sqlTank = "(SUBSTRING(UPPER(COALESCE(iso_code, '')) FROM 3 FOR 1) = 'T' OR size_type ~* '(Tank|(^|[^A-Za-z])TK([^A-Za-z]|$))')";

            var tp = criteria.Type.Trim();
            if (tp.Equals("Reefer", StringComparison.OrdinalIgnoreCase))
            {
                conditions.Add(sqlReefer);
            }
            else if (tp.Equals("HC", StringComparison.OrdinalIgnoreCase) || tp.Equals("High Cube", StringComparison.OrdinalIgnoreCase))
            {
                conditions.Add(sqlHc);
            }
            else if (tp.Equals("Tank", StringComparison.OrdinalIgnoreCase) || tp.Equals("Tanker", StringComparison.OrdinalIgnoreCase))
            {
                conditions.Add(sqlTank);
            }
            else if (tp.Equals("Dry", StringComparison.OrdinalIgnoreCase))
            {
                conditions.Add($"((SUBSTRING(UPPER(COALESCE(iso_code, '')) FROM 3 FOR 1) = 'G' OR size_type ~* '(Dry|(^|[^A-Za-z])GP([^A-Za-z]|$))') AND NOT {sqlReefer} AND NOT {sqlHc} AND NOT {sqlTank})");
            }
            else
            {
                var p = NextParam($"%{tp}%");
                conditions.Add($"size_type ILIKE {p}");
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.Line) && !criteria.Line.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var p = NextParam(criteria.Line.Trim());
            conditions.Add($"UPPER(line) = UPPER({p})");
        }

        if (!string.IsNullOrWhiteSpace(criteria.Block) && !criteria.Block.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var p = NextParam(criteria.Block.Trim());
            conditions.Add($"UPPER(COALESCE(block, '')) = UPPER({p})");
        }

        if (!string.IsNullOrWhiteSpace(criteria.Hold) && !criteria.Hold.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var wantHold = TryParseBoolFilter(criteria.Hold);
            if (wantHold.HasValue)
            {
                conditions.Add(wantHold.Value ? "active_holds > 0" : "active_holds = 0");
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.Location)
            && !criteria.Location.Trim().Equals("All", StringComparison.OrdinalIgnoreCase)
            && !criteria.Location.Trim().Equals("All locations", StringComparison.OrdinalIgnoreCase))
        {
            var loc = criteria.Location.Trim();
            if (loc.Equals("In Yard", StringComparison.OrdinalIgnoreCase))
            {
                conditions.Add("effective_yard_status <> 'Gate Out'");
            }
            else if (loc.Equals("Gate Out", StringComparison.OrdinalIgnoreCase))
            {
                conditions.Add("effective_yard_status = 'Gate Out'");
            }
            else
            {
                var p = NextParam(loc);
                conditions.Add($"UPPER(COALESCE(effective_location, '')) = UPPER({p})");
            }
        }

        if (criteria.IncludeNullYardLocation.HasValue && !criteria.IncludeNullYardLocation.Value)
        {
            conditions.Add("(block IS NOT NULL OR (effective_location IS NOT NULL AND BTRIM(effective_location) <> '' AND effective_location <> '-' AND UPPER(effective_location) NOT IN ('GATE OUT', 'IN YARD')))");
        }

        if (criteria.GateInFrom.HasValue)
        {
            var p = NextParam(criteria.GateInFrom.Value.ToUniversalTime());
            conditions.Add($"gate_in_at >= {p}");
        }
        if (criteria.GateInTo.HasValue)
        {
            var p = NextParam(criteria.GateInTo.Value.ToUniversalTime());
            conditions.Add($"gate_in_at <= {p}");
        }
        if (criteria.GateOutFrom.HasValue)
        {
            var p = NextParam(criteria.GateOutFrom.Value.ToUniversalTime());
            conditions.Add($"gate_out_at >= {p}");
        }
        if (criteria.GateOutTo.HasValue)
        {
            var p = NextParam(criteria.GateOutTo.Value.ToUniversalTime());
            conditions.Add($"gate_out_at <= {p}");
        }

        if (criteria.DwellMin.HasValue)
        {
            var p = NextParam(criteria.DwellMin.Value);
            conditions.Add($"days_in_yard >= {p}");
        }
        if (criteria.DwellMax.HasValue)
        {
            var p = NextParam(criteria.DwellMax.Value);
            conditions.Add($"days_in_yard <= {p}");
        }

        if (!string.IsNullOrWhiteSpace(criteria.Customer))
        {
            var p = NextParam($"%{criteria.Customer.Trim()}%");
            conditions.Add($"customer_name ILIKE {p}");
        }
        if (!string.IsNullOrWhiteSpace(criteria.Boe))
        {
            var p = NextParam($"%{criteria.Boe.Trim()}%");
            conditions.Add($"boe_no ILIKE {p}");
        }
        if (!string.IsNullOrWhiteSpace(criteria.Booking))
        {
            var p = NextParam($"%{criteria.Booking.Trim()}%");
            conditions.Add($"booking_no ILIKE {p}");
        }
        if (!string.IsNullOrWhiteSpace(criteria.Truck))
        {
            var cleanTruck = new string(criteria.Truck.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
            if (!string.IsNullOrEmpty(cleanTruck))
            {
                var p = NextParam($"%{cleanTruck}%");
                conditions.Add($"UPPER(REGEXP_REPLACE(COALESCE(truck_number, ''), '[^A-Za-z0-9]', '', 'g')) LIKE {p}");
            }
        }

        var wantHaz = TryParseBoolFilter(criteria.Hazardous);
        if (wantHaz.HasValue)
        {
            conditions.Add(wantHaz.Value ? "hazardous = TRUE" : "hazardous = FALSE");
        }
        var wantRef = TryParseBoolFilter(criteria.Reefer);
        if (wantRef.HasValue)
        {
            conditions.Add(wantRef.Value ? "reefer = TRUE" : "reefer = FALSE");
        }
        if (criteria.HighRisk.HasValue)
        {
            conditions.Add(criteria.HighRisk.Value
                ? "container_no IN (SELECT hr.container_no FROM public.high_risk_containers hr WHERE hr.site_id = @siteId AND hr.is_active = TRUE)"
                : "container_no NOT IN (SELECT hr.container_no FROM public.high_risk_containers hr WHERE hr.site_id = @siteId AND hr.is_active = TRUE)");
        }

        if (!string.IsNullOrWhiteSpace(criteria.ContainerNo))
        {
            var clean = new string(criteria.ContainerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
            if (!string.IsNullOrEmpty(clean))
            {
                var p = NextParam($"%{clean}%");
                conditions.Add($"container_no LIKE {p}");
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.ByCargo) && !criteria.ByCargo.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            var cargo = criteria.ByCargo.Trim();
            if (cargo.Equals("Import", StringComparison.OrdinalIgnoreCase)) conditions.Add("UPPER(cargo_type) = 'IMPORT'");
            else if (cargo.Equals("Export", StringComparison.OrdinalIgnoreCase)) conditions.Add("UPPER(cargo_type) = 'EXPORT'");
            else if (cargo.Equals("Empty", StringComparison.OrdinalIgnoreCase)) conditions.Add("UPPER(full_empty) = 'EMPTY'");
            else if (cargo.Equals("Hazardous", StringComparison.OrdinalIgnoreCase)) conditions.Add("hazardous = TRUE");
        }

        if (TryParseDwellRange(criteria.Dwell, out var dwellMin, out var dwellMax))
        {
            if (dwellMin.HasValue && dwellMax.HasValue)
            {
                conditions.Add($"days_in_yard BETWEEN {dwellMin.Value} AND {dwellMax.Value}");
            }
            else if (dwellMin.HasValue)
            {
                conditions.Add($"days_in_yard >= {dwellMin.Value}");
            }
            else if (dwellMax.HasValue)
            {
                conditions.Add($"days_in_yard <= {dwellMax.Value}");
            }
        }

        if (criteria.Date.HasValue)
        {
            var dateStart = new DateTimeOffset(criteria.Date.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var dateEnd = new DateTimeOffset(criteria.Date.Value.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);
            var p1 = NextParam(dateStart);
            var p2 = NextParam(dateEnd);
            conditions.Add($"(gate_in_at >= {p1} AND gate_in_at <= {p2})");
        }

        return conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : string.Empty;
    }

    internal static bool TryParseDwellRange(string? raw, out int? minDays, out int? maxDays)
    {
        minDays = null;
        maxDays = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var s = raw.Trim();
        if (s.Equals("All", StringComparison.OrdinalIgnoreCase)) return false;

        // Normalize en-dash / em-dash to hyphen for consistent parsing
        s = s.Replace('\u2013', '-').Replace('\u2014', '-');

        // Explicit range e.g. "0-3", "0 - 3 days", "8-15", "16-30", "0-30"
        var rangeMatch = System.Text.RegularExpressions.Regex.Match(
            s,
            @"^\s*(\d+)\s*-\s*(\d+)\s*(?:days?|d)?\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (rangeMatch.Success
            && int.TryParse(rangeMatch.Groups[1].Value, out var lo)
            && int.TryParse(rangeMatch.Groups[2].Value, out var hi)
            && lo <= hi)
        {
            minDays = lo;
            maxDays = hi;
            return true;
        }

        // Lower-bounded e.g. "> 30", ">30", ">= 15", "30+", "15+ days"
        var gtMatch = System.Text.RegularExpressions.Regex.Match(
            s,
            @"^\s*(>=|>)\s*(\d+)\s*(?:days?|d)?\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (gtMatch.Success && int.TryParse(gtMatch.Groups[2].Value, out var gtVal))
        {
            minDays = gtMatch.Groups[1].Value == ">=" ? gtVal : gtVal + 1;
            return true;
        }

        var plusMatch = System.Text.RegularExpressions.Regex.Match(
            s,
            @"^\s*(\d+)\s*\+\s*(?:days?|d)?\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (plusMatch.Success && int.TryParse(plusMatch.Groups[1].Value, out var plusVal))
        {
            minDays = plusVal + 1;
            return true;
        }

        // Upper-bounded e.g. "<= 3", "< 4"
        var ltMatch = System.Text.RegularExpressions.Regex.Match(
            s,
            @"^\s*(<=|<)\s*(\d+)\s*(?:days?|d)?\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (ltMatch.Success && int.TryParse(ltMatch.Groups[2].Value, out var ltVal))
        {
            minDays = 0;
            maxDays = ltMatch.Groups[1].Value == "<=" ? ltVal : Math.Max(0, ltVal - 1);
            return true;
        }

        return false;
    }

    internal static bool? TryParseBoolFilter(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var v = raw.Trim();
        if (v.Equals("All", StringComparison.OrdinalIgnoreCase)) return null;
        if (v.Equals("Yes", StringComparison.OrdinalIgnoreCase)
            || v.Equals("true", StringComparison.OrdinalIgnoreCase)
            || v.Equals("1", StringComparison.Ordinal)
            || v.Equals("y", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (v.Equals("No", StringComparison.OrdinalIgnoreCase)
            || v.Equals("false", StringComparison.OrdinalIgnoreCase)
            || v.Equals("0", StringComparison.Ordinal)
            || v.Equals("n", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return null;
    }

    internal static string NormalizeYardStatusToken(string raw)
    {
        var s = raw.Trim();
        if (s.Equals("Overstay", StringComparison.OrdinalIgnoreCase)) return "OVERSTAY";
        if (s.Equals("In Yard", StringComparison.OrdinalIgnoreCase) || s.Equals("InYard", StringComparison.OrdinalIgnoreCase)) return "IN YARD";
        if (s.Equals("Gate Out", StringComparison.OrdinalIgnoreCase)
            || s.Equals("Gate-Out", StringComparison.OrdinalIgnoreCase)
            || s.Equals("GateOut", StringComparison.OrdinalIgnoreCase)) return "GATE OUT";
        return s.ToUpperInvariant();
    }

    public static bool IsInYard(InventoryContainerDto c, DateTimeOffset? asOf = null)
    {
        if (!c.GateInAt.HasValue)
        {
            return false;
        }

        if (asOf.HasValue)
        {
            var refDate = asOf.Value;
            if (c.GateInAt.Value > refDate)
            {
                return false;
            }

            if (c.GateOutAt.HasValue)
            {
                return c.GateOutAt.Value > refDate;
            }

            return !string.Equals(c.CurrentLocation, "Gate Out", StringComparison.OrdinalIgnoreCase);
        }

        return !c.GateOutAt.HasValue
            && !string.Equals(c.CurrentLocation, "Gate Out", StringComparison.OrdinalIgnoreCase);
    }

    public static string ResolveEffectiveYardStatus(InventoryContainerDto item)
    {
        if (!string.IsNullOrWhiteSpace(item.YardStatus))
        {
            return NormalizeYardStatusToken(item.YardStatus);
        }

        if (item.GateOutAt.HasValue || string.Equals(item.CurrentLocation, "Gate Out", StringComparison.OrdinalIgnoreCase))
        {
            return "GATE OUT";
        }

        return item.DaysInYard > 7 ? "OVERSTAY" : "IN YARD";
    }

    public static bool MatchesStatusFilter(InventoryContainerDto item, string? statusFilter)
    {
        if (string.IsNullOrWhiteSpace(statusFilter) || statusFilter.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var normalized = NormalizeYardStatusToken(statusFilter);
        var itemYardStatus = ResolveEffectiveYardStatus(item);

        return normalized switch
        {
            "IN YARD" => itemYardStatus is "IN YARD" or "OVERSTAY",
            "OVERSTAY" => itemYardStatus == "OVERSTAY",
            "GATE OUT" => itemYardStatus == "GATE OUT",
            _ => string.Equals(item.Status, statusFilter.Trim(), StringComparison.OrdinalIgnoreCase)
        };
    }

    public static bool MatchesSizeFilter(string? sizeType, string? isoCode, string? sizeFilter)
    {
        if (string.IsNullOrWhiteSpace(sizeFilter) || sizeFilter.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var s = sizeType?.Trim() ?? string.Empty;
        var iso = isoCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrEmpty(s) && string.IsNullOrEmpty(iso))
        {
            return false;
        }

        var sz = sizeFilter.Trim();
        return sz switch
        {
            "20" => s.Contains("20", StringComparison.OrdinalIgnoreCase) || iso.StartsWith('2'),
            "40" => s.Contains("40", StringComparison.OrdinalIgnoreCase) || iso.StartsWith('4'),
            "45" => s.Contains("45", StringComparison.OrdinalIgnoreCase) || iso.StartsWith('L'),
            _ => s.Contains(sz, StringComparison.OrdinalIgnoreCase)
        };
    }

    public static bool IsReeferContainer(bool reeferFlag, string? isoCode, string? sizeType)
    {
        if (reeferFlag) return true;
        var iso = isoCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (iso.Length >= 3 && iso[2] == 'R') return true;
        return ContainsWordToken(sizeType, "Reefer") || ContainsWordToken(sizeType, "RF");
    }

    public static bool IsHighCubeContainer(string? isoCode, string? sizeType)
    {
        var iso = isoCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (iso.Length >= 2 && iso[1] == '5') return true;
        var s = sizeType?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(s)) return false;
        return ContainsWordToken(s, "HC")
            || ContainsWordToken(s, "HQ")
            || s.Contains("HIGH CUBE", StringComparison.OrdinalIgnoreCase)
            || s.Contains("HIGH-CUBE", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsTankContainer(string? isoCode, string? sizeType)
    {
        var iso = isoCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (iso.Length >= 3 && iso[2] == 'T') return true;
        return ContainsWordToken(sizeType, "Tank")
            || ContainsWordToken(sizeType, "Tanker")
            || ContainsWordToken(sizeType, "TK");
    }

    public static bool IsDryContainer(bool reeferFlag, string? isoCode, string? sizeType)
    {
        if (IsReeferContainer(reeferFlag, isoCode, sizeType)
            || IsHighCubeContainer(isoCode, sizeType)
            || IsTankContainer(isoCode, sizeType))
        {
            return false;
        }

        var iso = isoCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (iso.Length >= 3 && iso[2] == 'G')
        {
            return true;
        }

        var s = sizeType?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(s) || s == "-")
        {
            return false;
        }

        if (ContainsWordToken(s, "Dry") || ContainsWordToken(s, "GP"))
        {
            return true;
        }

        // Recorded standard sizes (e.g. "20", "40'", "40ft") when ISO code wasn't populated in memory
        return string.IsNullOrEmpty(iso)
            && (s.Contains("20", StringComparison.OrdinalIgnoreCase) || s.Contains("40", StringComparison.OrdinalIgnoreCase))
            && !ContainsWordToken(s, "OT")
            && !ContainsWordToken(s, "FR")
            && !s.Contains("Open", StringComparison.OrdinalIgnoreCase)
            && !s.Contains("Flat", StringComparison.OrdinalIgnoreCase)
            && !s.Contains("Bulk", StringComparison.OrdinalIgnoreCase);
    }

    public static bool MatchesTypeFilter(bool reeferFlag, string? isoCode, string? sizeType, string? typeFilter)
    {
        if (string.IsNullOrWhiteSpace(typeFilter) || typeFilter.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var tp = typeFilter.Trim();
        if (tp.Equals("Reefer", StringComparison.OrdinalIgnoreCase))
        {
            return IsReeferContainer(reeferFlag, isoCode, sizeType);
        }

        if (tp.Equals("HC", StringComparison.OrdinalIgnoreCase) || tp.Equals("High Cube", StringComparison.OrdinalIgnoreCase))
        {
            return IsHighCubeContainer(isoCode, sizeType);
        }

        if (tp.Equals("Tank", StringComparison.OrdinalIgnoreCase) || tp.Equals("Tanker", StringComparison.OrdinalIgnoreCase))
        {
            return IsTankContainer(isoCode, sizeType);
        }

        if (tp.Equals("Dry", StringComparison.OrdinalIgnoreCase))
        {
            return IsDryContainer(reeferFlag, isoCode, sizeType);
        }

        return !string.IsNullOrWhiteSpace(sizeType) && sizeType.Contains(tp, StringComparison.OrdinalIgnoreCase);
    }

    public static string DeriveIsoCode(string? sizeType)
    {
        var s = sizeType?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(s) || s == "-")
        {
            return string.Empty;
        }

        var is20 = s.Contains("20", StringComparison.OrdinalIgnoreCase);
        var is45 = s.Contains("45", StringComparison.OrdinalIgnoreCase);
        var isHc = IsHighCubeContainer(null, s);

        if (IsReeferContainer(false, null, s)) return is20 ? "22R1" : "45R1";
        if (IsTankContainer(null, s)) return is20 ? "22T1" : "42T1";
        if (ContainsWordToken(s, "OT") || s.Contains("Open", StringComparison.OrdinalIgnoreCase)) return is20 ? "22U1" : "42U1";
        if (is45) return "L5G1";
        if (is20) return isHc ? "25G1" : "22G1";
        if (s.Contains("40", StringComparison.OrdinalIgnoreCase)) return isHc ? "45G1" : "42G1";
        return string.Empty;
    }

    private static bool ContainsWordToken(string? text, string token)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        int idx = 0;
        while ((idx = text.IndexOf(token, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var startOk = idx == 0 || !char.IsLetter(text[idx - 1]);
            var endIdx = idx + token.Length;
            var endOk = endIdx == text.Length || !char.IsLetter(text[endIdx]);
            if (startOk && endOk) return true;
            idx++;
        }
        return false;
    }

    internal static string BuildOrderByClause(string? sort)
    {
        const string typeRankExpr =
            "CASE " +
            "WHEN (reefer = TRUE OR SUBSTRING(UPPER(COALESCE(iso_code, '')) FROM 3 FOR 1) = 'R' OR size_type ~* '(Reefer|(^|[^A-Za-z])RF([^A-Za-z]|$))') THEN 3 " +
            "WHEN (SUBSTRING(UPPER(COALESCE(iso_code, '')) FROM 3 FOR 1) = 'T' OR size_type ~* '(Tank|(^|[^A-Za-z])TK([^A-Za-z]|$))') THEN 4 " +
            "WHEN (SUBSTRING(UPPER(COALESCE(iso_code, '')) FROM 2 FOR 1) = '5' OR size_type ~* '(^|[^A-Za-z])(HC|HQ)([^A-Za-z]|$)|HIGH.?CUBE') THEN 2 " +
            "WHEN (SUBSTRING(UPPER(COALESCE(iso_code, '')) FROM 3 FOR 1) = 'G' OR size_type ~* '(Dry|(^|[^A-Za-z])GP([^A-Za-z]|$))') THEN 1 " +
            "ELSE 5 END";

        var key = sort?.Trim().ToLowerInvariant() ?? "gatein_desc";
        return key switch
        {
            "dwelldesc" or "dwell_desc" => "days_in_yard DESC, gate_in_at ASC, container_no ASC",
            "dwellasc" or "dwell_asc" => "days_in_yard ASC, gate_in_at DESC, container_no ASC",
            "gatein_asc" or "gateinasc" or "date_asc" or "date: oldest first" or "date: oldest" or "oldest" => "gate_in_at ASC, container_no ASC",
            "gatein_desc" or "gateindesc" or "date_desc" or "date: newest first" or "date: newest" or "newest" => "gate_in_at DESC, container_no ASC",
            "containerno_asc" or "container no: a-z" or "container_asc" => "container_no ASC",
            "containerno_desc" or "container no: z-a" or "container_desc" => "container_no DESC",
            "size" or "size_asc" => "size_type ASC, container_no ASC",
            "size_desc" => "size_type DESC, container_no ASC",
            "location" or "location_asc" => "effective_location ASC, container_no ASC",
            "location_desc" => "effective_location DESC, container_no ASC",
            "type" or "type_asc" => $"{typeRankExpr} ASC, container_no ASC",
            "type_desc" => $"{typeRankExpr} DESC, container_no ASC",
            "status" or "status_asc" => "effective_yard_status ASC, container_no ASC",
            "status_desc" => "effective_yard_status DESC, container_no ASC",
            "cargo" or "cargo_asc" => "cargo_type ASC, container_no ASC",
            "cargo_desc" => "cargo_type DESC, container_no ASC",
            "line" or "line_asc" => "line ASC, container_no ASC",
            "line_desc" => "line DESC, container_no ASC",
            "customer" or "customer_asc" => "customer_name ASC, container_no ASC",
            "customer_desc" => "customer_name DESC, container_no ASC",
            "hold" or "hold_asc" => "(CASE WHEN active_holds > 0 THEN 1 ELSE 0 END) ASC, active_holds ASC, container_no ASC",
            "hold_desc" => "(CASE WHEN active_holds > 0 THEN 0 ELSE 1 END) ASC, active_holds DESC, container_no ASC",
            "gateout" or "gateout_asc" => "gate_out_at ASC NULLS LAST, container_no ASC",
            "gateout_desc" => "gate_out_at DESC NULLS LAST, container_no ASC",
            _ => "gate_in_at DESC, container_no ASC"
        };
    }

    public static bool MatchesYardStatuses(InventoryContainerDto item, IReadOnlyList<string>? yardStatuses)
    {
        if (yardStatuses is null || yardStatuses.Count == 0)
        {
            return true;
        }

        var normalized = yardStatuses
            .Where(s => !string.IsNullOrWhiteSpace(s) && !s.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
            .Select(NormalizeYardStatusToken)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (normalized.Count == 0)
        {
            return true;
        }

        var itemStatus = string.IsNullOrWhiteSpace(item.YardStatus)
            ? (item.GateOutAt.HasValue || item.CurrentLocation == "Gate Out" ? "GATE OUT" : (item.DaysInYard > 7 ? "OVERSTAY" : "IN YARD"))
            : NormalizeYardStatusToken(item.YardStatus);

        return normalized.Contains(itemStatus);
    }

    private static int GetTypeSortRank(InventoryContainerDto item)
    {
        if (IsDryContainer(item.Reefer, item.IsoCode, item.SizeType)) return 1;
        if (IsHighCubeContainer(item.IsoCode, item.SizeType)) return 2;
        if (IsReeferContainer(item.Reefer, item.IsoCode, item.SizeType)) return 3;
        if (IsTankContainer(item.IsoCode, item.SizeType)) return 4;
        return 5;
    }

    public static IEnumerable<InventoryContainerDto> ApplySorting(IEnumerable<InventoryContainerDto> items, string? sort)
    {
        var key = sort?.Trim().ToLowerInvariant() ?? "gatein_desc";
        return key switch
        {
            "dwelldesc" or "dwell_desc" => items
                .OrderByDescending(x => x.DaysInYard)
                .ThenBy(x => x.GateInAt ?? DateTimeOffset.MaxValue)
                .ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "dwellasc" or "dwell_asc" => items
                .OrderBy(x => x.DaysInYard)
                .ThenByDescending(x => x.GateInAt ?? DateTimeOffset.MinValue)
                .ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "gatein_asc" or "gateinasc" or "date_asc" or "date: oldest first" or "date: oldest" or "oldest" => items
                .OrderBy(x => x.GateInAt ?? DateTimeOffset.MinValue)
                .ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "gatein_desc" or "gateindesc" or "date_desc" or "date: newest first" or "date: newest" or "newest" => items
                .OrderByDescending(x => x.GateInAt ?? DateTimeOffset.MinValue)
                .ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "containerno_asc" or "container no: a-z" or "container_asc" => items.OrderBy(x => x.ContainerNo, StringComparer.Ordinal),
            "containerno_desc" or "container no: z-a" or "container_desc" => items.OrderByDescending(x => x.ContainerNo, StringComparer.Ordinal),
            "size" or "size_asc" => items.OrderBy(x => x.SizeType, StringComparer.Ordinal).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "size_desc" => items.OrderByDescending(x => x.SizeType, StringComparer.Ordinal).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "location" or "location_asc" => items.OrderBy(x => x.CurrentLocation, StringComparer.Ordinal).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "location_desc" => items.OrderByDescending(x => x.CurrentLocation, StringComparer.Ordinal).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "type" or "type_asc" => items.OrderBy(GetTypeSortRank).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "type_desc" => items.OrderByDescending(GetTypeSortRank).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "status" or "status_asc" => items.OrderBy(x => x.YardStatus, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "status_desc" => items.OrderByDescending(x => x.YardStatus, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "cargo" or "cargo_asc" => items.OrderBy(x => x.CargoType, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "cargo_desc" => items.OrderByDescending(x => x.CargoType, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "line" or "line_asc" => items.OrderBy(x => x.Line, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "line_desc" => items.OrderByDescending(x => x.Line, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "customer" or "customer_asc" => items.OrderBy(x => x.CustomerName ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "customer_desc" => items.OrderByDescending(x => x.CustomerName ?? string.Empty, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "hold" or "hold_asc" => items.OrderBy(x => x.ResolvedActiveHoldCount > 0 ? 1 : 0).ThenBy(x => x.ResolvedActiveHoldCount).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "hold_desc" => items.OrderBy(x => x.ResolvedActiveHoldCount > 0 ? 0 : 1).ThenByDescending(x => x.ResolvedActiveHoldCount).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "gateout" or "gateout_asc" => items.OrderBy(x => x.GateOutAt ?? DateTimeOffset.MaxValue).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            "gateout_desc" => items.OrderByDescending(x => x.GateOutAt ?? DateTimeOffset.MinValue).ThenBy(x => x.ContainerNo, StringComparer.Ordinal),
            _ => items.OrderByDescending(x => x.GateInAt ?? DateTimeOffset.MinValue).ThenBy(x => x.ContainerNo, StringComparer.Ordinal)
        };
    }

    public static byte[] BuildDwellExportCsv(
        IEnumerable<(string ContainerNo, string? IsoCode, string SizeType, string YardStatus, int DaysInYard, DateTimeOffset? GateInAt)> rows,
        int totalMatchingCount)
    {
        if (totalMatchingCount > MaxExportRows)
        {
            throw new InventoryApiException(
                400,
                $"Too many rows ({totalMatchingCount:N0}) match the current filter. Please apply a narrower filter (maximum {MaxExportRows:N0} rows).");
        }

        var sb = new StringBuilder();
        sb.AppendLine("Container No,ISO Code,Size/Type,Yard Status,Dwell Days,Gate In");

        foreach (var r in rows)
        {
            var gateInIso = r.GateInAt.HasValue
                ? r.GateInAt.Value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                : "";

            sb.AppendLine(string.Join(",",
                EscapeCsv(r.ContainerNo),
                EscapeCsv(r.IsoCode ?? ""),
                EscapeCsv(r.SizeType),
                EscapeCsv(r.YardStatus),
                r.DaysInYard.ToString(CultureInfo.InvariantCulture),
                EscapeCsv(gateInIso)));
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }
}
