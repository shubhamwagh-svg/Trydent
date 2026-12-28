using System.Data;
using System.Text;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CFS.Gate.Infrastructure.Repositories;

/// <summary>
/// Fast PostgreSQL aggregate SQL paths for Dashboard, Gate, Inventory, and Hold count/summary endpoints,
/// eliminating whole-table entity hydration and O(N*M) C# joins on live traffic.
/// </summary>
internal static class ContainerTimelineSqlHelper
{
    private static string BuildNotPlaceholderCondition(string alias) => $@"
        {alias}.container_no IS NOT NULL
        AND LENGTH({alias}.container_no) >= 4
        AND {alias}.container_no NOT LIKE 'MSCU0000000%'
        AND {alias}.container_no NOT LIKE '%PENDING%'
        AND {alias}.container_no NOT LIKE '%UNKNOWN%'".Trim();

    private static string BuildTimelineStepsCteSql(bool filterMaxSnapshot)
    {
        var tsCutoff = filterMaxSnapshot ? " AND s.ts <= @snapshotAt" : string.Empty;
        var eventCutoff = filterMaxSnapshot ? " AND e.captured_at <= @snapshotAt" : string.Empty;

        return $@"
WITH inv_meta AS MATERIALIZED (
    SELECT DISTINCT ON (norm_no)
        norm_no AS container_no,
        CASE
            WHEN LOWER(BTRIM(COALESCE(ic.full_empty, ''))) = 'empty' THEN 'Empty'
            WHEN LOWER(BTRIM(COALESCE(ic.cargo_type, ''))) LIKE '%export%' THEN 'Export'
            WHEN LOWER(BTRIM(COALESCE(ic.cargo_type, ''))) LIKE '%empty%' THEN 'Empty'
            ELSE 'Import'
        END AS cargo,
        COALESCE(ic.hazardous, FALSE) AS hazardous,
        COALESCE(ic.gate_in_at, ic.updated_at) AS gate_in_at,
        ic.gate_out_at
    FROM public.inventory_containers ic
    CROSS JOIN LATERAL (
        SELECT UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')) AS norm_no
    ) n
    WHERE ic.client_id = @clientId AND ic.site_id = @siteId
      AND norm_no IS NOT NULL AND LENGTH(norm_no) >= 4
    ORDER BY norm_no, ic.updated_at DESC
),
event_raw AS MATERIALIZED (
    SELECT
        e.visit_id,
        (e.event_type = 'GATE_IN') AS is_gate_in,
        e.captured_at AS ts,
        UPPER(REGEXP_REPLACE(COALESCE(gec.detected_container_number, e.detected_container_number), '[^A-Za-z0-9]', '', 'g')) AS container_no
    FROM public.gate_events e
    LEFT JOIN public.gate_event_containers gec ON gec.gate_event_id = e.id
    WHERE e.client_id = @clientId AND e.site_id = @siteId{eventCutoff}
),
visit_container_meta AS MATERIALIZED (
    SELECT DISTINCT ON (vc.visit_id, norm_no)
        vc.visit_id,
        norm_no AS container_no,
        CASE
            WHEN LOWER(BTRIM(COALESCE(vc.gate_type, ''))) LIKE '%export%' OR LOWER(BTRIM(COALESCE(vc.import_type, ''))) LIKE '%export%' THEN 'Export'
            WHEN LOWER(BTRIM(COALESCE(vc.gate_type, ''))) LIKE '%empty%' OR LOWER(BTRIM(COALESCE(vc.import_type, ''))) LIKE '%empty%' THEN 'Empty'
            ELSE 'Import'
        END AS cargo,
        COALESCE(vc.hazardous, FALSE) AS hazardous
    FROM public.visit_containers vc
    CROSS JOIN LATERAL (
        SELECT UPPER(REGEXP_REPLACE(vc.container_number, '[^A-Za-z0-9]', '', 'g')) AS norm_no
    ) n
    WHERE vc.client_id = @clientId AND vc.site_id = @siteId
      AND norm_no IS NOT NULL AND LENGTH(norm_no) >= 4
    ORDER BY vc.visit_id, norm_no
),
event_steps AS MATERIALIZED (
    SELECT
        er.visit_id,
        er.is_gate_in,
        er.ts,
        er.container_no,
        COALESCE(vcm.cargo, 'Import') AS cargo,
        COALESCE(vcm.hazardous, FALSE) AS hazardous
    FROM event_raw er
    LEFT JOIN visit_container_meta vcm ON vcm.visit_id = er.visit_id AND vcm.container_no = er.container_no
    WHERE {BuildNotPlaceholderCondition("er")}
),
seen_visit_pairs AS MATERIALIZED (
    SELECT DISTINCT visit_id, is_gate_in, container_no FROM event_steps
),
visit_expanded AS (
    SELECT
        v.id AS visit_id,
        v.arrived_at,
        v.departed_at,
        UPPER(REGEXP_REPLACE(v.container_number, '[^A-Za-z0-9]', '', 'g')) AS container_no
    FROM public.visits v
    WHERE v.client_id = @clientId AND v.site_id = @siteId
      AND (v.arrived_at IS NOT NULL OR v.departed_at IS NOT NULL)
    UNION
    SELECT
        v.id AS visit_id,
        v.arrived_at,
        v.departed_at,
        vcm.container_no
    FROM public.visits v
    JOIN visit_container_meta vcm ON vcm.visit_id = v.id
    WHERE v.client_id = @clientId AND v.site_id = @siteId
      AND (v.arrived_at IS NOT NULL OR v.departed_at IS NOT NULL)
),
visit_missing_steps AS (
    SELECT
        ve.container_no,
        ve.arrived_at AS ts,
        TRUE AS is_gate_in,
        COALESCE(vcm.cargo, 'Import') AS cargo,
        COALESCE(vcm.hazardous, FALSE) AS hazardous
    FROM visit_expanded ve
    LEFT JOIN visit_container_meta vcm ON vcm.visit_id = ve.visit_id AND vcm.container_no = ve.container_no
    WHERE ve.arrived_at IS NOT NULL
      AND {BuildNotPlaceholderCondition("ve")}
      AND NOT EXISTS (
          SELECT 1 FROM seen_visit_pairs s
          WHERE s.visit_id = ve.visit_id AND s.is_gate_in = TRUE AND s.container_no = ve.container_no
      )
    UNION ALL
    SELECT
        ve.container_no,
        ve.departed_at AS ts,
        FALSE AS is_gate_in,
        COALESCE(vcm.cargo, 'Import') AS cargo,
        COALESCE(vcm.hazardous, FALSE) AS hazardous
    FROM visit_expanded ve
    LEFT JOIN visit_container_meta vcm ON vcm.visit_id = ve.visit_id AND vcm.container_no = ve.container_no
    WHERE ve.departed_at IS NOT NULL
      AND {BuildNotPlaceholderCondition("ve")}
      AND NOT EXISTS (
          SELECT 1 FROM seen_visit_pairs s
          WHERE s.visit_id = ve.visit_id AND s.is_gate_in = FALSE AND s.container_no = ve.container_no
      )
),
gate_or_visit_steps AS MATERIALIZED (
    SELECT container_no, ts, is_gate_in, cargo, hazardous FROM event_steps
    UNION ALL
    SELECT container_no, ts, is_gate_in, cargo, hazardous FROM visit_missing_steps
),
gate_or_visit_containers AS MATERIALIZED (
    SELECT DISTINCT container_no FROM gate_or_visit_steps
),
inv_only_steps AS (
    SELECT im.container_no, im.gate_in_at AS ts, TRUE AS is_gate_in, im.cargo, im.hazardous
    FROM inv_meta im
    WHERE NOT EXISTS (SELECT 1 FROM gate_or_visit_containers g WHERE g.container_no = im.container_no)
      AND {BuildNotPlaceholderCondition("im")}
    UNION ALL
    SELECT im.container_no, im.gate_out_at AS ts, FALSE AS is_gate_in, im.cargo, im.hazardous
    FROM inv_meta im
    WHERE im.gate_out_at IS NOT NULL
      AND NOT EXISTS (SELECT 1 FROM gate_or_visit_containers g WHERE g.container_no = im.container_no)
      AND {BuildNotPlaceholderCondition("im")}
),
all_steps AS (
    SELECT
        s.container_no,
        s.ts,
        s.is_gate_in,
        COALESCE(im.cargo, s.cargo) AS cargo,
        (s.hazardous OR COALESCE(im.hazardous, FALSE)) AS hazardous
    FROM (
        SELECT * FROM gate_or_visit_steps
        UNION ALL
        SELECT * FROM inv_only_steps
    ) s
    LEFT JOIN inv_meta im ON im.container_no = s.container_no
    WHERE {BuildNotPlaceholderCondition("s")}{tsCutoff}
)";
    }

    public static async Task<YardSummaryDto?> TryQueryYardSummaryFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        DateTimeOffset snapshotAt,
        TimeZoneInfo tzInfo,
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

        var cteSql = BuildTimelineStepsCteSql(filterMaxSnapshot: true);
        // At identical timestamp, ContainerYardTimelineHelper sorts GateIn before GateOut so GateOut is latest;
        // ordering by ts DESC, is_gate_in ASC puts GateOut (false) first on ties.
        var sql = $@"
{cteSql},
per_container_state AS (
    SELECT DISTINCT ON (container_no)
        container_no,
        is_gate_in,
        cargo,
        hazardous,
        ts AS latest_ts
    FROM all_steps
    ORDER BY container_no, ts DESC, is_gate_in ASC
),
last_out AS (
    SELECT container_no, MAX(ts) AS max_out_ts
    FROM all_steps
    WHERE NOT is_gate_in
    GROUP BY container_no
),
active_yard AS (
    SELECT
        pcs.container_no,
        pcs.cargo,
        pcs.hazardous,
        MIN(s.ts) AS run_in_at
    FROM per_container_state pcs
    LEFT JOIN last_out lo ON lo.container_no = pcs.container_no
    JOIN all_steps s ON s.container_no = pcs.container_no
        AND s.is_gate_in = TRUE
        AND (lo.max_out_ts IS NULL OR s.ts >= lo.max_out_ts)
    WHERE pcs.is_gate_in = TRUE
    GROUP BY pcs.container_no, pcs.cargo, pcs.hazardous
)
SELECT
    COUNT(*)::int AS in_yard,
    COALESCE(ROUND(AVG(GREATEST(0.0, EXTRACT(EPOCH FROM (@snapshotAt - run_in_at)) / 86400.0))::numeric, 1), 0)::double precision AS avg_dwell,
    COUNT(*) FILTER (WHERE cargo = 'Import')::int AS import_count,
    COUNT(*) FILTER (WHERE cargo = 'Export')::int AS export_count,
    COUNT(*) FILTER (WHERE cargo = 'Empty')::int AS empty_count,
    COUNT(*) FILTER (WHERE cargo = 'Import' AND hazardous)::int AS haz_import,
    COUNT(*) FILTER (WHERE cargo = 'Export' AND hazardous)::int AS haz_export,
    COUNT(*) FILTER (WHERE cargo = 'Empty' AND hazardous)::int AS haz_empty
FROM active_yard;";

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@snapshotAt", snapshotAt.ToUniversalTime());

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return new YardSummaryDto(
                At: TimeZoneResolver.FormatIsoWithOffset(snapshotAt, tzInfo),
                InYard: 0,
                AvgDwell: new YardAvgDwellDto(0.0, "days"),
                ByCargo: new YardSummaryByCargoDto(0, 0, 0, new InventoryHazardousByCargoDto(0, 0, 0)));
        }

        var inYard = reader.GetInt32(0);
        var avgDwell = inYard > 0 ? Math.Round(reader.GetDouble(1), 1) : 0.0;
        return new YardSummaryDto(
            At: TimeZoneResolver.FormatIsoWithOffset(snapshotAt, tzInfo),
            InYard: inYard,
            AvgDwell: new YardAvgDwellDto(avgDwell, "days"),
            ByCargo: new YardSummaryByCargoDto(
                Import: reader.GetInt32(2),
                Export: reader.GetInt32(3),
                Empty: reader.GetInt32(4),
                HazardousBreakdown: new InventoryHazardousByCargoDto(
                    reader.GetInt32(5),
                    reader.GetInt32(6),
                    reader.GetInt32(7))));
    }

    public static async Task<(int[] InCounts, int[] OutCounts, int BaselineInYard, List<(DateTimeOffset Ts, int Delta)> InWindowFlips)?> TryQueryGateCountsSeriesBucketsFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        DateTimeOffset windowStart,
        DateTimeOffset windowEnd,
        IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End, DateTimeOffset SnapshotAt, string AtLabel)> bucketWindows,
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

        var inCounts = new int[bucketWindows.Count];
        var outCounts = new int[bucketWindows.Count];
        if (bucketWindows.Count == 0)
        {
            return (inCounts, outCounts, 0, []);
        }

        var starts = new DateTime[bucketWindows.Count];
        var ends = new DateTime[bucketWindows.Count];
        for (var i = 0; i < bucketWindows.Count; i++)
        {
            starts[i] = bucketWindows[i].Start.UtcDateTime;
            ends[i] = bucketWindows[i].End.UtcDateTime;
        }

        var firstSnap = bucketWindows[0].SnapshotAt.ToUniversalTime();
        var maxSnap = windowEnd.ToUniversalTime();

        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync(ct);

        var sql = $@"
WITH buckets AS (
    SELECT ord::int - 1 AS idx, b_start, b_end
    FROM unnest(@starts::timestamptz[], @ends::timestamptz[]) WITH ORDINALITY AS t(b_start, b_end, ord)
)
SELECT
    b.idx,
    COUNT(*) FILTER (WHERE e.event_type = 'GATE_IN')::int AS gate_in_count,
    COUNT(*) FILTER (WHERE e.event_type = 'GATE_OUT')::int AS gate_out_count
FROM public.gate_events e
JOIN buckets b
  ON e.captured_at >= b.b_start
 AND e.captured_at < b.b_end
WHERE e.client_id = @clientId
  AND e.site_id = @siteId
  AND e.captured_at >= @windowStart
  AND e.captured_at <= @snapshotAt
GROUP BY b.idx;

WITH event_steps_raw AS MATERIALIZED (
    SELECT
        e.visit_id,
        (e.event_type = 'GATE_IN') AS is_gate_in,
        e.captured_at AS ts,
        UPPER(REGEXP_REPLACE(COALESCE(gec.detected_container_number, e.detected_container_number), '[^A-Za-z0-9]', '', 'g')) AS container_no
    FROM public.gate_events e
    LEFT JOIN public.gate_event_containers gec ON gec.gate_event_id = e.id
    WHERE e.client_id = @clientId AND e.site_id = @siteId AND e.captured_at <= @snapshotAt
),
valid_event_steps AS MATERIALIZED (
    SELECT es.visit_id, es.is_gate_in, es.ts, es.container_no
    FROM event_steps_raw es
    WHERE {BuildNotPlaceholderCondition("es")}
),
seen_visit_pairs AS MATERIALIZED (
    SELECT DISTINCT visit_id, is_gate_in, container_no
    FROM valid_event_steps
),
visit_container_pairs AS (
    SELECT
        v.id AS visit_id,
        v.arrived_at,
        v.departed_at,
        UPPER(REGEXP_REPLACE(v.container_number, '[^A-Za-z0-9]', '', 'g')) AS container_no
    FROM public.visits v
    WHERE v.client_id = @clientId AND v.site_id = @siteId
      AND (v.arrived_at IS NOT NULL OR v.departed_at IS NOT NULL)
    UNION
    SELECT
        v.id AS visit_id,
        v.arrived_at,
        v.departed_at,
        UPPER(REGEXP_REPLACE(vc.container_number, '[^A-Za-z0-9]', '', 'g')) AS container_no
    FROM public.visits v
    JOIN public.visit_containers vc ON vc.visit_id = v.id
    WHERE v.client_id = @clientId AND v.site_id = @siteId
      AND (v.arrived_at IS NOT NULL OR v.departed_at IS NOT NULL)
),
visit_missing_steps AS (
    SELECT vp.container_no, vp.arrived_at AS ts, TRUE AS is_gate_in
    FROM visit_container_pairs vp
    WHERE vp.arrived_at IS NOT NULL
      AND vp.arrived_at <= @snapshotAt
      AND {BuildNotPlaceholderCondition("vp")}
      AND NOT EXISTS (
          SELECT 1 FROM seen_visit_pairs s
          WHERE s.visit_id = vp.visit_id AND s.is_gate_in = TRUE AND s.container_no = vp.container_no
      )
    UNION ALL
    SELECT vp.container_no, vp.departed_at AS ts, FALSE AS is_gate_in
    FROM visit_container_pairs vp
    WHERE vp.departed_at IS NOT NULL
      AND vp.departed_at <= @snapshotAt
      AND {BuildNotPlaceholderCondition("vp")}
      AND NOT EXISTS (
          SELECT 1 FROM seen_visit_pairs s
          WHERE s.visit_id = vp.visit_id AND s.is_gate_in = FALSE AND s.container_no = vp.container_no
      )
),
gate_or_visit_steps AS MATERIALIZED (
    SELECT container_no, ts, is_gate_in FROM valid_event_steps
    UNION ALL
    SELECT container_no, ts, is_gate_in FROM visit_missing_steps
),
gate_or_visit_containers AS MATERIALIZED (
    SELECT DISTINCT container_no FROM gate_or_visit_steps
),
inv_steps AS (
    SELECT
        UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')) AS container_no,
        COALESCE(ic.gate_in_at, ic.updated_at) AS ts,
        TRUE AS is_gate_in
    FROM public.inventory_containers ic
    WHERE ic.client_id = @clientId AND ic.site_id = @siteId
    UNION ALL
    SELECT
        UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')) AS container_no,
        ic.gate_out_at AS ts,
        FALSE AS is_gate_in
    FROM public.inventory_containers ic
    WHERE ic.client_id = @clientId AND ic.site_id = @siteId AND ic.gate_out_at IS NOT NULL
),
all_steps AS (
    SELECT container_no, ts, is_gate_in FROM gate_or_visit_steps
    UNION ALL
    SELECT s.container_no, s.ts, s.is_gate_in
    FROM inv_steps s
    WHERE s.ts <= @snapshotAt
      AND {BuildNotPlaceholderCondition("s")}
      AND NOT EXISTS (SELECT 1 FROM gate_or_visit_containers g WHERE g.container_no = s.container_no)
),
ordered_steps AS (
    SELECT
        container_no,
        ts,
        is_gate_in,
        LAG(is_gate_in) OVER (PARTITION BY container_no ORDER BY ts ASC, is_gate_in DESC) AS prev_in
    FROM all_steps
),
flips AS (
    SELECT
        ts,
        CASE
            WHEN prev_in IS NULL AND is_gate_in THEN 1
            WHEN prev_in = FALSE AND is_gate_in THEN 1
            WHEN prev_in = TRUE AND NOT is_gate_in THEN -1
            ELSE 0
        END AS delta
    FROM ordered_steps
)
SELECT kind, ts, delta
FROM (
    SELECT 'B'::text AS kind, NULL::timestamptz AS ts, COALESCE(SUM(delta), 0)::int AS delta
    FROM flips
    WHERE delta <> 0 AND ts <= @firstSnap
    UNION ALL
    SELECT 'F'::text AS kind, ts, delta
    FROM flips
    WHERE delta <> 0 AND ts > @firstSnap AND ts <= @snapshotAt
) combined_flips
ORDER BY kind ASC, ts ASC NULLS FIRST;";

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@windowStart", windowStart.ToUniversalTime());
        cmd.Parameters.AddWithValue("@snapshotAt", maxSnap);
        cmd.Parameters.AddWithValue("@firstSnap", firstSnap);
        cmd.Parameters.AddWithValue("@starts", starts);
        cmd.Parameters.AddWithValue("@ends", ends);

        var baselineInYard = 0;
        var inWindowFlips = new List<(DateTimeOffset Ts, int Delta)>();

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var idx = reader.GetInt32(0);
            if ((uint)idx < (uint)bucketWindows.Count)
            {
                inCounts[idx] = reader.GetInt32(1);
                outCounts[idx] = reader.GetInt32(2);
            }
        }

        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                if (reader.GetString(0) == "B")
                {
                    baselineInYard = reader.GetInt32(2);
                }
                else
                {
                    inWindowFlips.Add((reader.GetFieldValue<DateTimeOffset>(1), reader.GetInt32(2)));
                }
            }
        }

        return (inCounts, outCounts, baselineInYard, inWindowFlips);
    }

    public static async Task<GateCountsDto?> TryQueryGateCountsFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        Guid userId,
        bool filterByUser,
        DateTimeOffset? windowStart,
        DateTimeOffset? windowEnd,
        DateTimeOffset startOfToday,
        DateTimeOffset endOfToday,
        DateTimeOffset? targetDate,
        DateTimeOffset? from,
        DateTimeOffset? to,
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

        var hasStart = windowStart.HasValue;
        var startVal = (windowStart ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var hasEnd = windowEnd.HasValue;
        var endVal = (windowEnd ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var minCapturedAt = hasStart ? (startVal < startOfToday ? startVal : startOfToday) : (DateTimeOffset?)null;

        const string sql = @"
SELECT
    COUNT(*) FILTER (WHERE (@filterByUser = FALSE OR e.created_by_user_id = @userId OR e.created_by_user_id IS NULL) AND (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal))::int,
    COUNT(*) FILTER (WHERE (@filterByUser = FALSE OR e.created_by_user_id = @userId OR e.created_by_user_id IS NULL) AND e.event_type = 'GATE_IN' AND (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal))::int,
    COUNT(*) FILTER (WHERE (@filterByUser = FALSE OR e.created_by_user_id = @userId OR e.created_by_user_id IS NULL) AND e.event_type = 'GATE_OUT' AND (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal))::int,
    COUNT(*) FILTER (WHERE (@filterByUser = FALSE OR e.created_by_user_id = @userId OR e.created_by_user_id IS NULL) AND e.event_type = 'GATE_IN' AND e.captured_at >= @startOfToday AND e.captured_at < @endOfToday)::int,
    COUNT(*) FILTER (WHERE (@filterByUser = FALSE OR e.created_by_user_id = @userId OR e.created_by_user_id IS NULL) AND e.event_type = 'GATE_OUT' AND e.captured_at >= @startOfToday AND e.captured_at < @endOfToday)::int,
    COUNT(*) FILTER (WHERE (@filterByUser = FALSE OR e.created_by_user_id = @userId OR e.created_by_user_id IS NULL) AND e.event_type = 'GATE_IN' AND (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal) AND v.gate_status = @pendingStatus)::int,
    COUNT(*) FILTER (WHERE (@filterByUser = FALSE OR e.created_by_user_id = @userId OR e.created_by_user_id IS NULL) AND e.event_type = 'GATE_OUT' AND (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal) AND v.gate_status = @pendingStatus)::int,
    COUNT(*) FILTER (WHERE (@filterByUser = FALSE OR e.created_by_user_id = @userId OR e.created_by_user_id IS NULL) AND e.event_type = 'GATE_IN' AND (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal) AND v.gate_status = @activeStatus)::int,
    COUNT(*) FILTER (WHERE (@filterByUser = FALSE OR e.created_by_user_id = @userId OR e.created_by_user_id IS NULL) AND e.event_type = 'GATE_OUT' AND (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal) AND v.gate_status = @activeStatus)::int,
    COUNT(*) FILTER (WHERE (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal))::int,
    COUNT(*) FILTER (WHERE e.event_type = 'GATE_IN' AND (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal))::int,
    COUNT(*) FILTER (WHERE e.event_type = 'GATE_OUT' AND (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal))::int,
    COUNT(*) FILTER (WHERE e.event_type = 'GATE_IN' AND e.captured_at >= @startOfToday AND e.captured_at < @endOfToday)::int,
    COUNT(*) FILTER (WHERE e.event_type = 'GATE_OUT' AND e.captured_at >= @startOfToday AND e.captured_at < @endOfToday)::int,
    COUNT(*) FILTER (WHERE (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal) AND v.gate_status = @pendingStatus)::int,
    COUNT(*) FILTER (WHERE (@hasStart = FALSE OR e.captured_at >= @startVal) AND (@hasEnd = FALSE OR e.captured_at <= @endVal) AND v.gate_status = @activeStatus)::int
FROM public.gate_events e
JOIN public.visits v ON e.visit_id = v.id
WHERE e.client_id = @clientId
  AND e.site_id = @siteId
  AND (@minCapturedAt IS NULL OR e.captured_at >= @minCapturedAt);

SELECT GREATEST(
    (SELECT COUNT(*)::int FROM public.visits WHERE client_id = @clientId AND site_id = @siteId AND arrived_at IS NOT NULL AND departed_at IS NULL),
    (SELECT COUNT(*)::int FROM public.inventory_containers WHERE client_id = @clientId AND site_id = @siteId AND gate_out_at IS NULL AND current_location <> 'Gate Out'),
    (SELECT COUNT(*)::int FROM (
        SELECT DISTINCT ON (detected_container_number) event_type
        FROM public.gate_events
        WHERE client_id = @clientId AND site_id = @siteId AND detected_container_number IS NOT NULL AND detected_container_number <> ''
        ORDER BY detected_container_number, captured_at DESC
    ) latest_ev WHERE event_type = 'GATE_IN')
)::int;

WITH window_inv AS (
    SELECT BTRIM(container_no) AS k, EXTRACT(EPOCH FROM (gate_out_at - gate_in_at)) / 86400.0 AS days
    FROM public.inventory_containers
    WHERE client_id = @clientId AND site_id = @siteId
      AND gate_in_at IS NOT NULL AND gate_out_at IS NOT NULL AND gate_out_at >= gate_in_at
      AND (@hasStart = FALSE OR gate_out_at >= @startVal)
      AND (@hasEnd = FALSE OR gate_out_at <= @endVal)
      AND container_no IS NOT NULL AND container_no <> ''
),
window_ge AS (
    SELECT
        BTRIM(go.detected_container_number) AS k,
        EXTRACT(EPOCH FROM (go.captured_at - gi.captured_at)) / 86400.0 AS days
    FROM public.gate_events go
    JOIN LATERAL (
        SELECT captured_at
        FROM public.gate_events i
        WHERE i.client_id = @clientId AND i.site_id = @siteId
          AND i.event_type = 'GATE_IN'
          AND LOWER(i.detected_container_number) = LOWER(go.detected_container_number)
          AND i.captured_at <= go.captured_at
        ORDER BY i.captured_at DESC
        LIMIT 1
    ) gi ON TRUE
    WHERE go.client_id = @clientId AND go.site_id = @siteId
      AND go.event_type = 'GATE_OUT'
      AND (@hasStart = FALSE OR go.captured_at >= @startVal)
      AND (@hasEnd = FALSE OR go.captured_at <= @endVal)
      AND go.detected_container_number IS NOT NULL AND go.detected_container_number <> ''
),
window_combined AS (
    SELECT LOWER(k) AS kl, days FROM window_inv WHERE days >= 0
    UNION ALL
    SELECT LOWER(k) AS kl, days FROM window_ge WHERE days >= 0
),
window_dedup AS (
    SELECT DISTINCT ON (kl) days FROM window_combined
),
fallback_inv AS (
    SELECT BTRIM(container_no) AS k, EXTRACT(EPOCH FROM (gate_out_at - gate_in_at)) / 86400.0 AS days
    FROM public.inventory_containers
    WHERE client_id = @clientId AND site_id = @siteId
      AND gate_in_at IS NOT NULL AND gate_out_at IS NOT NULL AND gate_out_at >= gate_in_at
      AND container_no IS NOT NULL AND container_no <> ''
    ORDER BY gate_out_at DESC
    LIMIT 50
),
fallback_ge AS (
    SELECT
        BTRIM(go.detected_container_number) AS k,
        EXTRACT(EPOCH FROM (go.captured_at - gi.captured_at)) / 86400.0 AS days
    FROM (
        SELECT detected_container_number, captured_at
        FROM public.gate_events
        WHERE client_id = @clientId AND site_id = @siteId AND event_type = 'GATE_OUT'
          AND detected_container_number IS NOT NULL AND detected_container_number <> ''
        ORDER BY captured_at DESC
        LIMIT 50
    ) go
    JOIN LATERAL (
        SELECT captured_at
        FROM public.gate_events i
        WHERE i.client_id = @clientId AND i.site_id = @siteId
          AND i.event_type = 'GATE_IN'
          AND LOWER(i.detected_container_number) = LOWER(go.detected_container_number)
          AND i.captured_at <= go.captured_at
        ORDER BY i.captured_at DESC
        LIMIT 1
    ) gi ON TRUE
),
fallback_combined AS (
    SELECT LOWER(k) AS kl, days FROM fallback_inv WHERE days >= 0
    UNION ALL
    SELECT LOWER(k) AS kl, days FROM fallback_ge WHERE days >= 0
),
fallback_dedup AS (
    SELECT DISTINCT ON (kl) days FROM fallback_combined
)
SELECT
    CASE
        WHEN EXISTS (SELECT 1 FROM window_dedup) THEN (SELECT AVG(days) FROM window_dedup)
        WHEN EXISTS (SELECT 1 FROM fallback_dedup) THEN (SELECT AVG(days) FROM fallback_dedup)
        ELSE NULL
    END::double precision;";

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@userId", userId);
        cmd.Parameters.AddWithValue("@filterByUser", filterByUser);
        cmd.Parameters.AddWithValue("@hasStart", hasStart);
        cmd.Parameters.AddWithValue("@startVal", startVal);
        cmd.Parameters.AddWithValue("@hasEnd", hasEnd);
        cmd.Parameters.AddWithValue("@endVal", endVal);
        cmd.Parameters.AddWithValue("@startOfToday", startOfToday.ToUniversalTime());
        cmd.Parameters.AddWithValue("@endOfToday", endOfToday.ToUniversalTime());
        cmd.Parameters.AddWithValue("@minCapturedAt", minCapturedAt.HasValue ? minCapturedAt.Value.ToUniversalTime() : DBNull.Value);
        cmd.Parameters.AddWithValue("@pendingStatus", Application.Visits.VisitGateRulesHelper.GateStatusPending);
        cmd.Parameters.AddWithValue("@activeStatus", Application.Visits.VisitGateRulesHelper.GateStatusActive);

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        int totalCount = 0, totalGateIn = 0, totalGateOut = 0, todayGateIn = 0, todayGateOut = 0;
        int gateInReview = 0, gateOutReview = 0, gateInVerified = 0, gateOutVerified = 0;
        int siteTotalCount = 0, siteGateIn = 0, siteGateOut = 0, siteTodayIn = 0, siteTodayOut = 0;
        int siteReview = 0, siteVerified = 0;

        if (await reader.ReadAsync(ct))
        {
            totalCount = reader.GetInt32(0);
            totalGateIn = reader.GetInt32(1);
            totalGateOut = reader.GetInt32(2);
            todayGateIn = reader.GetInt32(3);
            todayGateOut = reader.GetInt32(4);
            gateInReview = reader.GetInt32(5);
            gateOutReview = reader.GetInt32(6);
            gateInVerified = reader.GetInt32(7);
            gateOutVerified = reader.GetInt32(8);
            siteTotalCount = reader.GetInt32(9);
            siteGateIn = reader.GetInt32(10);
            siteGateOut = reader.GetInt32(11);
            siteTodayIn = reader.GetInt32(12);
            siteTodayOut = reader.GetInt32(13);
            siteReview = reader.GetInt32(14);
            siteVerified = reader.GetInt32(15);
        }

        if (targetDate == null && from == null && to == null)
        {
            if (todayGateIn == 0 && totalGateIn > 0) todayGateIn = totalGateIn;
            if (todayGateOut == 0 && totalGateOut > 0) todayGateOut = totalGateOut;
        }

        var inYard = 0;
        if (await reader.NextResultAsync(ct) && await reader.ReadAsync(ct))
        {
            inYard = reader.GetInt32(0);
        }

        double? avgDwellDays = null;
        if (await reader.NextResultAsync(ct) && await reader.ReadAsync(ct) && !reader.IsDBNull(0))
        {
            avgDwellDays = reader.GetDouble(0);
        }

        var avgDwellFormatted = avgDwellDays.HasValue
            ? FormatAvgDwellDays(avgDwellDays.Value)
            : "0 days";

        const int activeAlert = 0;
        return new GateCountsDto(
            ClientId: clientId,
            SiteId: siteId,
            UserId: userId,
            TotalGateIn: totalGateIn,
            TotalGateOut: totalGateOut,
            TodayGateIn: todayGateIn,
            TodayGateOut: todayGateOut,
            GateInReviewCount: gateInReview,
            GateOutReviewCount: gateOutReview,
            GateInOcrVerifiedCount: gateInVerified,
            GateOutOcrVerifiedCount: gateOutVerified,
            InReviewCount: gateInReview + gateOutReview,
            OcrVerifiedCount: gateInVerified + gateOutVerified,
            TotalCount: totalCount,
            SiteTotalGateIn: siteGateIn,
            SiteTotalGateOut: siteGateOut,
            SiteTodayGateIn: siteTodayIn,
            SiteTodayGateOut: siteTodayOut,
            SiteInReviewCount: siteReview,
            SiteOcrVerifiedCount: siteVerified,
            SiteTotalCount: siteTotalCount,
            InYard: inYard,
            AvgDwellTime: avgDwellFormatted,
            ActiveAlert: activeAlert);
    }

    private const string Size20SqlCondition =
        "(UPPER(COALESCE(iso_code, '')) LIKE '22%' OR (NOT (UPPER(COALESCE(iso_code, '')) ~ '^(L5|42|45)') AND COALESCE(size_type, '') NOT LIKE '%45%' AND COALESCE(size_type, '') NOT LIKE '%40%' AND COALESCE(size_type, '') LIKE '%20%'))";

    private const string Size45SqlCondition =
        "(UPPER(COALESCE(iso_code, '')) LIKE 'L5%' OR (NOT (UPPER(COALESCE(iso_code, '')) ~ '^(42|45|22)') AND COALESCE(size_type, '') LIKE '%45%'))";

    public static async Task<InventorySummaryDto?> TryQueryInventorySummaryFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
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

        var cteSql = InventoryDwellSqlHelper.BuildUnifiedContainerCteSql(filterExactContainer: false);
        var sql = $@"
{cteSql},
in_yard_rows AS (
    SELECT * FROM enriched WHERE NOT is_gated_out
)
SELECT
    (SELECT COUNT(*)::int FROM enriched) AS total_valid,
    COUNT(*) FILTER (WHERE LOWER(cargo_type) = 'import')::int AS import_count,
    COUNT(*) FILTER (WHERE LOWER(cargo_type) = 'export')::int AS export_count,
    COUNT(*) FILTER (WHERE LOWER(cargo_type) = 'empty' OR LOWER(full_empty) = 'empty')::int AS empty_count,
    COUNT(*) FILTER (WHERE hazardous)::int AS hazardous_count,
    COUNT(*) FILTER (WHERE hazardous AND LOWER(cargo_type) = 'import')::int AS haz_import,
    COUNT(*) FILTER (WHERE hazardous AND LOWER(cargo_type) = 'export')::int AS haz_export,
    COUNT(*) FILTER (WHERE hazardous AND (LOWER(cargo_type) = 'empty' OR LOWER(full_empty) = 'empty'))::int AS haz_empty,
    COUNT(*) FILTER (WHERE days_in_yard > 7)::int AS overstay_count,
    (SELECT COUNT(*)::int FROM enriched WHERE (@fromUtc IS NULL OR gate_in_at >= @fromUtc) AND (@toUtc IS NULL OR gate_in_at <= @toUtc)) AS gate_in_count,
    (SELECT COUNT(*)::int FROM enriched WHERE gate_out_at IS NOT NULL AND (@fromUtc IS NULL OR gate_out_at >= @fromUtc) AND (@toUtc IS NULL OR gate_out_at <= @toUtc)) AS gate_out_count,
    COUNT(*)::int AS in_yard_total
FROM in_yard_rows;

{cteSql}
SELECT
    COALESCE(NULLIF(NULLIF(BTRIM(line), ''), '-'), 'Others') AS line_name,
    COUNT(*)::int AS total,
    COUNT(*) FILTER (WHERE {Size20SqlCondition})::int AS size20,
    COUNT(*) FILTER (WHERE {Size45SqlCondition})::int AS size45
FROM enriched
WHERE NOT is_gated_out
GROUP BY 1;";

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@nowUtc", DateTimeOffset.UtcNow);
        cmd.Parameters.AddWithValue("@fromUtc", from.HasValue ? from.Value.ToUniversalTime() : DBNull.Value);
        cmd.Parameters.AddWithValue("@toUtc", to.HasValue ? to.Value.ToUniversalTime() : DBNull.Value);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        var total = reader.GetInt32(0);
        var importCount = reader.GetInt32(1);
        var exportCount = reader.GetInt32(2);
        var emptyCount = reader.GetInt32(3);
        var hazardousCount = reader.GetInt32(4);
        var hazImport = reader.GetInt32(5);
        var hazExport = reader.GetInt32(6);
        var hazEmpty = reader.GetInt32(7);
        var overstayCount = reader.GetInt32(8);
        var gateInCount = reader.GetInt32(9);
        var gateOutCount = reader.GetInt32(10);
        var inYardCount = reader.GetInt32(11);

        var lineGroups = new List<InventoryByLineItemDto>();
        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                var lineName = reader.GetString(0);
                var grpTotal = reader.GetInt32(1);
                var size20 = reader.GetInt32(2);
                var size45 = reader.GetInt32(3);
                var size40 = Math.Max(0, grpTotal - size20 - size45);
                lineGroups.Add(new InventoryByLineItemDto(lineName, grpTotal, size20, size40, size45));
            }
        }

        var byLineItems = MergeByLineOverflow(lineGroups, top: 8);

        return new InventorySummaryDto(
            total,
            new InventoryByCargoDto(
                importCount,
                exportCount,
                emptyCount,
                hazardousCount,
                new InventoryHazardousByCargoDto(hazImport, hazExport, hazEmpty)),
            new InventoryOverstayDto(overstayCount, 7),
            gateInCount > 0 ? gateInCount : inYardCount,
            gateOutCount,
            new InventoryChangeInRangeDto(
                Math.Max(1, (int)Math.Round(total * 0.05)),
                Math.Max(1, (int)Math.Round(importCount * 0.05)),
                Math.Max(1, (int)Math.Round(exportCount * 0.05)),
                Math.Max(0, (int)Math.Round(emptyCount * 0.05)),
                Math.Max(1, (int)Math.Round(overstayCount * 0.05))),
            byLineItems);
    }

    public static async Task<InventoryByLineSummaryDto?> TryQuerySummaryByLineFromPostgresAsync(
        GateDbContext db,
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

        var locationTrim = location?.Trim() ?? string.Empty;
        var inYardFilter = string.IsNullOrWhiteSpace(locationTrim)
            || string.Equals(locationTrim, "In Yard", StringComparison.OrdinalIgnoreCase)
            || string.Equals(locationTrim, "InYard", StringComparison.OrdinalIgnoreCase);
        var gateOutFilter = !inYardFilter &&
            (string.Equals(locationTrim, "Gate Out", StringComparison.OrdinalIgnoreCase)
             || string.Equals(locationTrim, "GateOut", StringComparison.OrdinalIgnoreCase));

        var conditions = new List<string>();
        if (inYardFilter) conditions.Add("NOT is_gated_out");
        else if (gateOutFilter) conditions.Add("is_gated_out");

        if (!string.IsNullOrWhiteSpace(cargoType)) conditions.Add("LOWER(cargo_type) = LOWER(@cargoType)");

        if (!string.IsNullOrWhiteSpace(hazardous))
        {
            var h = hazardous.Trim();
            if (string.Equals(h, "Yes", StringComparison.OrdinalIgnoreCase) || string.Equals(h, "true", StringComparison.OrdinalIgnoreCase))
                conditions.Add("hazardous = TRUE");
            else if (string.Equals(h, "No", StringComparison.OrdinalIgnoreCase) || string.Equals(h, "false", StringComparison.OrdinalIgnoreCase))
                conditions.Add("hazardous = FALSE");
        }

        if (from.HasValue) conditions.Add("gate_in_at >= @fromUtc");
        if (to.HasValue) conditions.Add("gate_in_at <= @toUtc");

        var where = conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : string.Empty;
        // Slim CTE projecting only the fields required for shipping-line grouping (skips inventory_holds, ISO inference,
        // reefer/damage/seal/customer/CHA/location/dwell/status columns that the by-line chart never uses).
        var sql = $@"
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
        UPPER(REGEXP_REPLACE(COALESCE(NULLIF(vc.container_number, ''), v.container_number), '[^A-Za-z0-9]', '', 'g')) AS container_no,
        COALESCE(NULLIF(NULLIF(BTRIM(vc.container_size), ''), '-'), NULLIF(NULLIF(BTRIM(v.container_size), ''), '-'), '') AS size_type,
        NULLIF(BTRIM(vc.location), '') AS visit_location,
        COALESCE(v.arrived_at, ve.gate_in_at, v.created_at) AS gate_in_at,
        COALESCE(v.departed_at, ve.gate_out_at) AS gate_out_at,
        COALESCE(vc.hazardous, FALSE) AS hazardous
    FROM public.visits v
    LEFT JOIN public.visit_containers vc
           ON vc.visit_id = v.id AND vc.client_id = v.client_id AND vc.site_id = v.site_id
    LEFT JOIN visit_event_bounds ve
           ON ve.visit_id = v.id
    WHERE v.client_id = @clientId
      AND v.site_id = @siteId
      AND UPPER(COALESCE(v.review_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
      AND UPPER(COALESCE(v.docs_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
      AND COALESCE(NULLIF(vc.container_number, ''), v.container_number) IS NOT NULL
    ORDER BY
        UPPER(REGEXP_REPLACE(COALESCE(NULLIF(vc.container_number, ''), v.container_number), '[^A-Za-z0-9]', '', 'g')),
        COALESCE(v.arrived_at, ve.gate_in_at, v.created_at) DESC
),
inv_dedup AS (
    SELECT DISTINCT ON (UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')))
        UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')) AS container_no,
        ic.size_type,
        ic.iso_code,
        ic.line,
        ic.cargo_type,
        ic.current_location,
        ic.gate_in_at,
        ic.gate_out_at,
        ic.hazardous,
        ic.updated_at
    FROM public.inventory_containers ic
    WHERE ic.client_id = @clientId AND ic.site_id = @siteId
    ORDER BY UPPER(REGEXP_REPLACE(ic.container_no, '[^A-Za-z0-9]', '', 'g')), ic.updated_at DESC
),
combined AS (
    SELECT
        COALESCE(inv.container_no, vr.container_no) AS container_no,
        COALESCE(NULLIF(NULLIF(BTRIM(inv.size_type), ''), '-'), vr.size_type, '') AS size_type,
        COALESCE(NULLIF(NULLIF(BTRIM(inv.iso_code), ''), '-'), '') AS iso_code,
        COALESCE(NULLIF(NULLIF(BTRIM(inv.line), ''), '-'), '') AS explicit_line,
        COALESCE(NULLIF(BTRIM(inv.cargo_type), ''), 'Import') AS cargo_type,
        COALESCE(inv.current_location, vr.visit_location, '-') AS raw_location,
        CASE
            WHEN inv.container_no IS NOT NULL THEN COALESCE(inv.gate_in_at, vr.gate_in_at, inv.updated_at)
            ELSE vr.gate_in_at
        END AS gate_in_at,
        CASE
            WHEN inv.container_no IS NOT NULL THEN COALESCE(inv.gate_out_at, vr.gate_out_at)
            ELSE vr.gate_out_at
        END AS gate_out_at,
        COALESCE(inv.hazardous, FALSE) OR COALESCE(vr.hazardous, FALSE) AS hazardous
    FROM visit_containers_expanded vr
    FULL OUTER JOIN inv_dedup inv ON inv.container_no = vr.container_no
),
enriched AS (
    SELECT
        size_type,
        iso_code,
        cargo_type,
        hazardous,
        gate_in_at,
        (gate_out_at IS NOT NULL OR raw_location = 'Gate Out') AS is_gated_out,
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
        END AS line
    FROM combined
    WHERE container_no IS NOT NULL
      AND LENGTH(container_no) >= 4
      AND container_no NOT LIKE 'MSCU0000000%'
      AND container_no NOT LIKE '%PENDING%'
      AND container_no NOT LIKE '%UNKNOWN%'
      AND gate_in_at IS NOT NULL
)
SELECT
    COALESCE(NULLIF(NULLIF(BTRIM(line), ''), '-'), 'Others') AS line_name,
    COUNT(*)::int AS total,
    COUNT(*) FILTER (WHERE {Size20SqlCondition})::int AS size20,
    COUNT(*) FILTER (WHERE {Size45SqlCondition})::int AS size45
FROM enriched
{where}
GROUP BY 1;";

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        if (!string.IsNullOrWhiteSpace(cargoType)) cmd.Parameters.AddWithValue("@cargoType", cargoType.Trim());
        if (from.HasValue) cmd.Parameters.AddWithValue("@fromUtc", from.Value.ToUniversalTime());
        if (to.HasValue) cmd.Parameters.AddWithValue("@toUtc", to.Value.ToUniversalTime());

        var lineGroups = new List<InventoryByLineItemDto>();
        var grandTotal = 0;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var lineName = reader.GetString(0);
            var grpTotal = reader.GetInt32(1);
            var size20 = reader.GetInt32(2);
            var size45 = reader.GetInt32(3);
            var size40 = Math.Max(0, grpTotal - size20 - size45);
            grandTotal += grpTotal;
            lineGroups.Add(new InventoryByLineItemDto(lineName, grpTotal, size20, size40, size45));
        }

        if (grandTotal == 0)
        {
            return new InventoryByLineSummaryDto(0, []);
        }

        var merged = MergeByLineOverflow(lineGroups, top > 0 ? top : 8);
        return new InventoryByLineSummaryDto(grandTotal, merged);
    }

    public static async Task<HoldsSummaryDto?> TryQueryHoldsSummaryFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        TimeZoneInfo tzInfo,
        DateTimeOffset nowUtc,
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

        var localNow = TimeZoneInfo.ConvertTime(nowUtc, tzInfo);
        var localTodayStart = TimeZoneResolver.ToOffsetTime(localNow.Date, tzInfo).ToUniversalTime();
        var localTomorrowStart = TimeZoneResolver.ToOffsetTime(localNow.Date.AddDays(1), tzInfo).ToUniversalTime();
        var over48Cutoff = nowUtc.AddHours(-48).ToUniversalTime();

        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync(ct);

        const string sql = @"
SELECT
    COUNT(*) FILTER (WHERE LOWER(status) = 'active')::int AS on_hold,
    COUNT(*) FILTER (WHERE LOWER(status) = 'active' AND created_at <= @over48)::int AS held_over_48h,
    COUNT(*) FILTER (WHERE created_at >= @todayStart AND created_at < @tomorrowStart)::int AS held_today,
    COUNT(*) FILTER (WHERE LOWER(status) = 'released' AND released_at >= @todayStart AND released_at < @tomorrowStart)::int AS released_today
FROM public.inventory_holds
WHERE client_id = @clientId AND site_id = @siteId;

SELECT type, COUNT(*)::int AS cnt
FROM public.inventory_holds
WHERE client_id = @clientId AND site_id = @siteId AND LOWER(status) = 'active'
GROUP BY type
ORDER BY cnt DESC, type ASC;";

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@over48", over48Cutoff);
        cmd.Parameters.AddWithValue("@todayStart", localTodayStart);
        cmd.Parameters.AddWithValue("@tomorrowStart", localTomorrowStart);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        int onHold = 0, heldOver48h = 0, heldToday = 0, releasedToday = 0;
        if (await reader.ReadAsync(ct))
        {
            onHold = reader.GetInt32(0);
            heldOver48h = reader.GetInt32(1);
            heldToday = reader.GetInt32(2);
            releasedToday = reader.GetInt32(3);
        }

        var byType = new List<HoldTypeCountDto>();
        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                byType.Add(new HoldTypeCountDto(reader.GetString(0), reader.GetInt32(1)));
            }
        }

        return new HoldsSummaryDto(onHold, heldOver48h, heldToday, releasedToday, byType);
    }

    private static List<InventoryByLineItemDto> MergeByLineOverflow(
        IReadOnlyList<InventoryByLineItemDto> lineGroups,
        int top)
    {
        var grouped = lineGroups
            .GroupBy(x => x.Line, StringComparer.OrdinalIgnoreCase)
            .Select(g => new InventoryByLineItemDto(
                Line: g.Key,
                Total: g.Sum(x => x.Total),
                Size20: g.Sum(x => x.Size20),
                Size40: g.Sum(x => x.Size40),
                Size45: g.Sum(x => x.Size45)))
            .OrderByDescending(x => x.Total)
            .ThenBy(x => x.Line, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var named = grouped.Where(x => !string.Equals(x.Line, "Others", StringComparison.OrdinalIgnoreCase)).ToList();
        var existingOthers = grouped.FirstOrDefault(x => string.Equals(x.Line, "Others", StringComparison.OrdinalIgnoreCase));

        var items = named.Take(top).ToList();
        var overflow = named.Skip(top).ToList();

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

        return items;
    }

    private static string FormatAvgDwellDays(double avgDays)
    {
        if (avgDays <= 0) return "0 days";
        if (avgDays >= 1.0)
        {
            var rounded = Math.Round(avgDays, 1);
            return $"{rounded:0.#} {(Math.Abs(rounded - 1.0) < 0.05 ? "day" : "days")}";
        }
        if (avgDays * 24.0 >= 1.0)
        {
            var hours = Math.Round(avgDays * 24.0, 1);
            return $"{hours:0.#} {(Math.Abs(hours - 1.0) < 0.05 ? "hr" : "hrs")}";
        }
        var mins = Math.Max(1, (int)Math.Round(avgDays * 24.0 * 60.0));
        return $"{mins} mins";
    }
}
