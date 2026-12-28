using System.Collections.Concurrent;
using System.Text.Json;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace CFS.Gate.Infrastructure.Repositories;

internal static class InventoryCurrentTableHelper
{
    private static readonly SemaphoreSlim SchemaLock = new(1, 1);
    private static volatile bool _schemaEnsured;

    private static readonly ConcurrentDictionary<string, DateTimeOffset> InitializedSites = new();
    private static readonly ConcurrentDictionary<string, DateTimeOffset> LastTaskSyncBySite = new();

    private static readonly TimeSpan TaskSyncCooldown = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CountCacheTtl = TimeSpan.FromSeconds(10);

    public static void InvalidateSite(Guid clientId, Guid siteId)
    {
        var key = BuildSiteKey(clientId, siteId);
        LastTaskSyncBySite.TryRemove(key, out _);
    }

    public static async Task EnsureSchemaAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        if (_schemaEnsured) return;

        await SchemaLock.WaitAsync(ct);
        try
        {
            if (_schemaEnsured) return;

            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 15;
            cmd.CommandText = @"
                CREATE TABLE IF NOT EXISTS public.inventory_container_current (
                    client_id UUID NOT NULL,
                    site_id UUID NOT NULL,
                    container_no VARCHAR(20) NOT NULL,
                    row_id VARCHAR(100) NOT NULL,
                    size_type VARCHAR(50) NOT NULL DEFAULT '',
                    iso_code VARCHAR(20) NOT NULL DEFAULT '',
                    line VARCHAR(60) NOT NULL DEFAULT '',
                    full_empty VARCHAR(20) NOT NULL DEFAULT 'Full',
                    cargo_type VARCHAR(30) NOT NULL DEFAULT 'Import',
                    effective_status VARCHAR(40) NOT NULL DEFAULT 'Import',
                    effective_location VARCHAR(150) NOT NULL DEFAULT '-',
                    block VARCHAR(20),
                    row_no VARCHAR(20),
                    bay VARCHAR(20),
                    tier VARCHAR(20),
                    zone VARCHAR(100),
                    effective_yard_status VARCHAR(30) NOT NULL DEFAULT 'In Yard',
                    gate_in_at TIMESTAMPTZ NOT NULL,
                    gate_out_at TIMESTAMPTZ,
                    active_holds INT NOT NULL DEFAULT 0,
                    active_hold_types TEXT[] NOT NULL DEFAULT ARRAY[]::TEXT[],
                    damage_flag BOOLEAN NOT NULL DEFAULT FALSE,
                    seal_no VARCHAR(60) NOT NULL DEFAULT '-',
                    customer_name VARCHAR(200) NOT NULL DEFAULT '-',
                    cha VARCHAR(150) NOT NULL DEFAULT '-',
                    booking_no VARCHAR(100) NOT NULL DEFAULT '-',
                    boe_no VARCHAR(100) NOT NULL DEFAULT '-',
                    hazardous BOOLEAN NOT NULL DEFAULT FALSE,
                    reefer BOOLEAN NOT NULL DEFAULT FALSE,
                    last_updated_at TIMESTAMPTZ NOT NULL,
                    gate_pass_no VARCHAR(100),
                    truck_number VARCHAR(50),
                    task_id VARCHAR(50),
                    task_status VARCHAR(30),
                    task_destination VARCHAR(150),
                    reefer_temperature_c DOUBLE PRECISION,
                    power_connected BOOLEAN,
                    max_gross_kg INT,
                    payload_kg INT,
                    manufacture_date VARCHAR(20),
                    PRIMARY KEY (client_id, site_id, container_no)
                );

                CREATE INDEX IF NOT EXISTS ix_icc_site_gate_in
                    ON public.inventory_container_current (client_id, site_id, gate_in_at DESC, container_no ASC);
                CREATE INDEX IF NOT EXISTS ix_icc_site_gate_out
                    ON public.inventory_container_current (client_id, site_id, gate_out_at DESC, container_no ASC);
                CREATE INDEX IF NOT EXISTS ix_icc_site_yard_status
                    ON public.inventory_container_current (client_id, site_id, effective_yard_status);
                CREATE INDEX IF NOT EXISTS ix_icc_site_line
                    ON public.inventory_container_current (client_id, site_id, line);
                CREATE INDEX IF NOT EXISTS ix_icc_site_block
                    ON public.inventory_container_current (client_id, site_id, block);
                CREATE INDEX IF NOT EXISTS ix_icc_site_size_type
                    ON public.inventory_container_current (client_id, site_id, size_type);
                CREATE INDEX IF NOT EXISTS ix_icc_site_cargo_type
                    ON public.inventory_container_current (client_id, site_id, cargo_type);
                CREATE INDEX IF NOT EXISTS ix_icc_site_location
                    ON public.inventory_container_current (client_id, site_id, effective_location);
                CREATE INDEX IF NOT EXISTS ix_icc_site_holds
                    ON public.inventory_container_current (client_id, site_id, active_holds);

                ALTER TABLE public.inventory_customs
                    ALTER COLUMN customs_status DROP NOT NULL;";
            await cmd.ExecuteNonQueryAsync(ct);

            try
            {
                await using var trgmCmd = conn.CreateCommand();
                trgmCmd.CommandTimeout = 10;
                trgmCmd.CommandText = @"
                    CREATE EXTENSION IF NOT EXISTS pg_trgm;
                    CREATE INDEX IF NOT EXISTS ix_icc_container_trgm
                        ON public.inventory_container_current USING GIN (container_no gin_trgm_ops);
                    CREATE INDEX IF NOT EXISTS ix_icc_booking_trgm
                        ON public.inventory_container_current USING GIN (booking_no gin_trgm_ops);
                    CREATE INDEX IF NOT EXISTS ix_icc_boe_trgm
                        ON public.inventory_container_current USING GIN (boe_no gin_trgm_ops);
                    CREATE INDEX IF NOT EXISTS ix_icc_truck_trgm
                        ON public.inventory_container_current USING GIN (truck_number gin_trgm_ops);";
                await trgmCmd.ExecuteNonQueryAsync(ct);
            }
            catch
            {
                // Non-fatal if DB role lacks CREATE EXTENSION privilege; standard B-tree indexes remain active.
            }

            _schemaEnsured = true;
        }
        finally
        {
            SchemaLock.Release();
        }
    }

    public static async Task EnsureSiteReadyAndSyncTasksAsync(
        GateDbContext db,
        NpgsqlConnection conn,
        Guid clientId,
        Guid siteId,
        IYardTaskLocationReader? yardTaskReader,
        CancellationToken ct)
    {
        await EnsureSchemaAsync(conn, ct);

        var siteKey = BuildSiteKey(clientId, siteId);
        if (!InitializedSites.ContainsKey(siteKey))
        {
            bool hasRows;
            await using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.CommandText = "SELECT EXISTS (SELECT 1 FROM public.inventory_container_current WHERE client_id = @clientId AND site_id = @siteId);";
                checkCmd.Parameters.AddWithValue("clientId", clientId);
                checkCmd.Parameters.AddWithValue("siteId", siteId);
                hasRows = Convert.ToBoolean(await checkCmd.ExecuteScalarAsync(ct));
            }

            if (!hasRows)
            {
                await UpsertContainersAsync(db, clientId, siteId, null, yardTaskReader, ct, existingConn: conn);
            }

            InitializedSites[siteKey] = DateTimeOffset.UtcNow;
            LastTaskSyncBySite[siteKey] = DateTimeOffset.UtcNow;
            return;
        }

        if (yardTaskReader is not null)
        {
            var now = DateTimeOffset.UtcNow;
            var lastSync = LastTaskSyncBySite.GetOrAdd(siteKey, now.AddMinutes(-1));
            if ((now - lastSync) >= TaskSyncCooldown)
            {
                LastTaskSyncBySite[siteKey] = now;
                try
                {
                    var changedTasks = await yardTaskReader.GetUpdatedTaskLocationsAsync(
                        clientId, siteId, lastSync.AddSeconds(-10), ct);
                    if (changedTasks.Count > 0)
                    {
                        var blockZones = await yardTaskReader.GetBlockZonesAsync(siteId, ct);
                        await ApplyTaskLocationUpdatesAsync(conn, clientId, siteId, changedTasks, blockZones, ct);
                    }
                }
                catch
                {
                    // Keep query fast even if YardOps DB is momentarily unreachable.
                }
            }
        }
    }

    public static async Task UpsertContainersAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string>? containerNos,
        IYardTaskLocationReader? yardTaskReader,
        CancellationToken ct,
        NpgsqlConnection? existingConn = null)
    {
        if (!db.Database.IsNpgsql()) return;

        var connStr = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connStr)) return;

        var cleanList = containerNos?
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(NormalizeCleanContainerNo)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (containerNos is not null && (cleanList is null || cleanList.Length == 0))
        {
            return;
        }

        var ownsConn = existingConn is null;
        var conn = existingConn ?? new NpgsqlConnection(connStr);
        try
        {
            if (ownsConn) await conn.OpenAsync(ct);
            await EnsureSchemaAsync(conn, ct);

            var taskMap = new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase);
            var blockZones = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (yardTaskReader is not null)
            {
                try
                {
                    taskMap = await yardTaskReader.GetLatestTaskLocationsAsync(
                        clientId,
                        siteId,
                        cleanList is { Length: > 0 } ? cleanList : null,
                        ct);
                    blockZones = await yardTaskReader.GetBlockZonesAsync(siteId, ct);
                }
                catch
                {
                    // Fallback gracefully without blocking Gate writes
                }
            }

            // Read base unified rows using the CTE helper
            IReadOnlyList<InventoryDwellSqlHelper.FastContainerRow>? baseRows;
            if (cleanList is { Length: 1 })
            {
                baseRows = await InventoryDwellSqlHelper.TryQueryAllContainerRowsFromPostgresAsync(
                    db, clientId, siteId, cleanList[0], ct);
            }
            else
            {
                baseRows = await InventoryDwellSqlHelper.TryQueryAllContainerRowsFromPostgresAsync(
                    db, clientId, siteId, exactContainerNo: null, ct);

                if (cleanList is { Length: > 0 } && baseRows is not null)
                {
                    var filterSet = cleanList.ToHashSet(StringComparer.OrdinalIgnoreCase);
                    baseRows = baseRows.Where(r => filterSet.Contains(r.ContainerNo)).ToArray();
                }
            }

            if (baseRows is null || baseRows.Count == 0)
            {
                if (cleanList is { Length: > 0 })
                {
                    await using var delCmd = conn.CreateCommand();
                    delCmd.CommandText = "DELETE FROM public.inventory_container_current WHERE client_id = @clientId AND site_id = @siteId AND container_no = ANY(@containerNos);";
                    delCmd.Parameters.AddWithValue("clientId", clientId);
                    delCmd.Parameters.AddWithValue("siteId", siteId);
                    delCmd.Parameters.AddWithValue("containerNos", cleanList);
                    await delCmd.ExecuteNonQueryAsync(ct);
                    GateSiteSummaryCache.InvalidateSite(clientId, siteId);
                }
                return;
            }

            // Load optional real metadata columns from public.inventory_containers
            var invMetaMap = await LoadInventoryContainerMetadataAsync(conn, clientId, siteId, cleanList, ct);

            const int batchSize = 500;
            for (var i = 0; i < baseRows.Count; i += batchSize)
            {
                var batch = baseRows.Skip(i).Take(batchSize).ToArray();
                await ExecuteUpsertBatchAsync(conn, clientId, siteId, batch, taskMap, blockZones, invMetaMap, ct);
            }

            GateSiteSummaryCache.InvalidateSite(clientId, siteId);
            if (cleanList is null)
            {
                InitializedSites[BuildSiteKey(clientId, siteId)] = DateTimeOffset.UtcNow;
                LastTaskSyncBySite[BuildSiteKey(clientId, siteId)] = DateTimeOffset.UtcNow;
            }
        }
        finally
        {
            if (ownsConn) await conn.DisposeAsync();
        }
    }

    public static async Task DeleteContainerFromCurrentAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        if (!db.Database.IsNpgsql() || string.IsNullOrWhiteSpace(containerNo)) return;
        var connStr = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connStr)) return;

        var cleanNo = NormalizeCleanContainerNo(containerNo);
        if (string.IsNullOrEmpty(cleanNo)) return;

        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync(ct);
        await EnsureSchemaAsync(conn, ct);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM public.inventory_container_current WHERE client_id = @clientId AND site_id = @siteId AND container_no = @containerNo;";
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("containerNo", cleanNo);
        await cmd.ExecuteNonQueryAsync(ct);

        GateSiteSummaryCache.InvalidateSite(clientId, siteId);
    }

    public static async Task<(IReadOnlyList<InventoryDwellSqlHelper.FastContainerRow> Rows, int TotalCount)?> TryQueryFromCurrentTableAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        InventorySearchCriteria criteria,
        int limit,
        int offset,
        IYardTaskLocationReader? yardTaskReader,
        CancellationToken ct)
    {
        if (!db.Database.IsNpgsql()) return null;
        var connStr = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connStr)) return null;

        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync(ct);

        await EnsureSiteReadyAndSyncTasksAsync(db, conn, clientId, siteId, yardTaskReader, ct);

        var now = DateTimeOffset.UtcNow;
        var cmd = new NpgsqlCommand { Connection = conn };
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@nowUtc", now);

        var whereClauses = InventoryDwellSqlHelper.BuildWhereClauses(criteria, cmd);
        var orderBy = InventoryDwellSqlHelper.BuildOrderByClause(criteria.Sort);

        const string baseProjection = @"
WITH projected AS (
    SELECT
        row_id,
        container_no,
        size_type,
        iso_code,
        line,
        full_empty,
        cargo_type,
        effective_status,
        effective_location,
        block,
        row_no,
        bay,
        tier,
        zone,
        CASE
            WHEN (gate_out_at IS NOT NULL OR effective_yard_status = 'Gate Out' OR effective_location = 'Gate Out') THEN 'Gate Out'
            WHEN FLOOR(GREATEST(0, EXTRACT(EPOCH FROM (@nowUtc - gate_in_at)) / 86400.0))::int > 7 THEN 'Overstay'
            ELSE 'In Yard'
        END AS effective_yard_status,
        gate_in_at,
        gate_out_at,
        FLOOR(GREATEST(0, EXTRACT(EPOCH FROM (COALESCE(gate_out_at, @nowUtc) - gate_in_at)) / 86400.0))::int AS days_in_yard,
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
        truck_number,
        task_id,
        task_status,
        task_destination,
        reefer_temperature_c,
        power_connected,
        max_gross_kg,
        payload_kg,
        manufacture_date
    FROM public.inventory_container_current
    WHERE client_id = @clientId AND site_id = @siteId
)";

        var countCacheKey = BuildFilterCacheKey(criteria);
        int totalCount;
        if (GateSiteSummaryCache.TryGet<int>(clientId, siteId, "iccCount", countCacheKey, out var cachedCount))
        {
            totalCount = cachedCount;
        }
        else
        {
            await using var countCmd = new NpgsqlCommand { Connection = conn };
            foreach (NpgsqlParameter p in cmd.Parameters)
            {
                countCmd.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.Value));
            }
            countCmd.CommandText = $"{baseProjection}\nSELECT COUNT(*)::int FROM projected\n{whereClauses};";
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
            GateSiteSummaryCache.Set(clientId, siteId, "iccCount", countCacheKey, totalCount, CountCacheTtl);
        }

        cmd.Parameters.AddWithValue("@limitVal", limit);
        cmd.Parameters.AddWithValue("@offsetVal", offset);

        cmd.CommandText = $@"
{baseProjection}
SELECT
    row_id, container_no, size_type, iso_code, line, full_empty, cargo_type,
    effective_status, effective_location, block, row_no, bay, tier, effective_yard_status,
    gate_in_at, gate_out_at, days_in_yard, active_holds, damage_flag, seal_no,
    customer_name, cha, booking_no, boe_no, hazardous, reefer, last_updated_at, gate_pass_no,
    active_hold_types, truck_number, task_id, task_status, task_destination,
    zone, reefer_temperature_c, power_connected, max_gross_kg, payload_kg, manufacture_date
FROM projected
{whereClauses}
ORDER BY {orderBy}
LIMIT @limitVal OFFSET @offsetVal;";

        var rows = new List<InventoryDwellSqlHelper.FastContainerRow>();
        await using (cmd)
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new InventoryDwellSqlHelper.FastContainerRow(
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
                    ActiveHoldTypes: reader.IsDBNull(28) ? Array.Empty<string>() : reader.GetFieldValue<string[]>(28),
                    TotalCount: totalCount,
                    TruckNumber: reader.IsDBNull(29) ? null : reader.GetString(29),
                    TaskId: reader.IsDBNull(30) ? "-" : reader.GetString(30),
                    TaskStatus: reader.IsDBNull(31) ? "-" : reader.GetString(31),
                    TaskDestination: reader.IsDBNull(32) ? "-" : reader.GetString(32),
                    Zone: reader.IsDBNull(33) ? null : reader.GetString(33),
                    ReeferTemperatureC: reader.IsDBNull(34) ? null : reader.GetDouble(34),
                    PowerConnected: reader.IsDBNull(35) ? null : reader.GetBoolean(35),
                    MaxGrossKg: reader.IsDBNull(36) ? null : reader.GetInt32(36),
                    PayloadKg: reader.IsDBNull(37) ? null : reader.GetInt32(37),
                    ManufactureDate: reader.IsDBNull(38) ? null : reader.GetString(38)));
            }
        }

        return (rows, totalCount);
    }

    public static async Task<(IReadOnlyList<(string EventName, DateTimeOffset EventAt, InventoryDwellSqlHelper.FastContainerRow Container)> Items, int TotalCount)?> TryQueryContainerEventsFromPostgresAsync(
        GateDbContext db,
        Guid clientId,
        Guid siteId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        InventorySearchCriteria criteria,
        int limit,
        int offset,
        IYardTaskLocationReader? yardTaskReader,
        CancellationToken ct)
    {
        if (!db.Database.IsNpgsql()) return null;
        var connStr = db.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connStr)) return null;

        await using var conn = new NpgsqlConnection(connStr);
        await conn.OpenAsync(ct);

        await EnsureSiteReadyAndSyncTasksAsync(db, conn, clientId, siteId, yardTaskReader, ct);

        var now = DateTimeOffset.UtcNow;
        var cmd = new NpgsqlCommand { Connection = conn };
        cmd.Parameters.AddWithValue("@clientId", clientId);
        cmd.Parameters.AddWithValue("@siteId", siteId);
        cmd.Parameters.AddWithValue("@nowUtc", now);
        cmd.Parameters.AddWithValue("@fromUtc", NpgsqlDbType.TimestampTz, (object?)from?.ToUniversalTime() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@toUtc", NpgsqlDbType.TimestampTz, (object?)to?.ToUniversalTime() ?? DBNull.Value);

        var whereClauses = InventoryDwellSqlHelper.BuildWhereClauses(criteria, cmd);
        var innerOrder = BuildEventOrderByClause(criteria.Sort);

        const string eventCte = @"
WITH projected_icc AS (
    SELECT
        row_id,
        container_no,
        size_type,
        iso_code,
        line,
        full_empty,
        cargo_type,
        effective_status,
        effective_location,
        block,
        row_no,
        bay,
        tier,
        zone,
        CASE
            WHEN (gate_out_at IS NOT NULL OR effective_yard_status = 'Gate Out' OR effective_location = 'Gate Out') THEN 'Gate Out'
            WHEN FLOOR(GREATEST(0, EXTRACT(EPOCH FROM (@nowUtc - gate_in_at)) / 86400.0))::int > 7 THEN 'Overstay'
            ELSE 'In Yard'
        END AS effective_yard_status,
        gate_in_at,
        gate_out_at,
        FLOOR(GREATEST(0, EXTRACT(EPOCH FROM (COALESCE(gate_out_at, @nowUtc) - gate_in_at)) / 86400.0))::int AS days_in_yard,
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
        truck_number,
        task_id,
        task_status,
        task_destination,
        reefer_temperature_c,
        power_connected,
        max_gross_kg,
        payload_kg,
        manufacture_date
    FROM public.inventory_container_current
    WHERE client_id = @clientId AND site_id = @siteId
),
filtered_icc AS (
    SELECT * FROM projected_icc
    {0}
),
container_events AS (
    SELECT
        'Gate In'::text AS event_name,
        COALESCE(v.arrived_at, ge.captured_at) AS event_at,
        icc.*
    FROM public.gate_events ge
    INNER JOIN public.visits v ON v.id = ge.visit_id AND v.client_id = ge.client_id AND v.site_id = ge.site_id
    INNER JOIN filtered_icc icc ON icc.container_no = UPPER(REGEXP_REPLACE(COALESCE(NULLIF(ge.detected_container_number, ''), v.container_number), '[^A-Za-z0-9]', '', 'g'))
    WHERE ge.client_id = @clientId
      AND ge.site_id = @siteId
      AND ge.event_type = 'GATE_IN'
      AND UPPER(COALESCE(v.review_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
      AND (@fromUtc IS NULL OR COALESCE(v.arrived_at, ge.captured_at) >= @fromUtc)
      AND (@toUtc IS NULL OR COALESCE(v.arrived_at, ge.captured_at) <= @toUtc)

    UNION ALL

    SELECT
        'Gate Out'::text AS event_name,
        COALESCE(v.departed_at, ge.captured_at) AS event_at,
        icc.*
    FROM public.gate_events ge
    INNER JOIN public.visits v ON v.id = ge.visit_id AND v.client_id = ge.client_id AND v.site_id = ge.site_id
    INNER JOIN filtered_icc icc ON icc.container_no = UPPER(REGEXP_REPLACE(COALESCE(NULLIF(ge.detected_container_number, ''), v.container_number), '[^A-Za-z0-9]', '', 'g'))
    WHERE ge.client_id = @clientId
      AND ge.site_id = @siteId
      AND ge.event_type = 'GATE_OUT'
      AND UPPER(COALESCE(v.review_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
      AND (@fromUtc IS NULL OR COALESCE(v.departed_at, ge.captured_at) >= @fromUtc)
      AND (@toUtc IS NULL OR COALESCE(v.departed_at, ge.captured_at) <= @toUtc)

    UNION ALL

    SELECT
        'Gate In'::text AS event_name,
        icc.gate_in_at AS event_at,
        icc.*
    FROM filtered_icc icc
    WHERE (@fromUtc IS NULL OR icc.gate_in_at >= @fromUtc)
      AND (@toUtc IS NULL OR icc.gate_in_at <= @toUtc)
      AND NOT EXISTS (
          SELECT 1 FROM public.gate_events ge
          WHERE ge.client_id = @clientId AND ge.site_id = @siteId AND ge.event_type = 'GATE_IN'
            AND UPPER(REGEXP_REPLACE(COALESCE(ge.detected_container_number, ''), '[^A-Za-z0-9]', '', 'g')) = icc.container_no
      )

    UNION ALL

    SELECT
        'Gate Out'::text AS event_name,
        icc.gate_out_at AS event_at,
        icc.*
    FROM filtered_icc icc
    WHERE icc.gate_out_at IS NOT NULL
      AND (@fromUtc IS NULL OR icc.gate_out_at >= @fromUtc)
      AND (@toUtc IS NULL OR icc.gate_out_at <= @toUtc)
      AND NOT EXISTS (
          SELECT 1 FROM public.gate_events ge
          WHERE ge.client_id = @clientId AND ge.site_id = @siteId AND ge.event_type = 'GATE_OUT'
            AND UPPER(REGEXP_REPLACE(COALESCE(ge.detected_container_number, ''), '[^A-Za-z0-9]', '', 'g')) = icc.container_no
      )
)";

        var formattedCte = string.Format(eventCte, whereClauses);

        int totalCount;
        await using (var countCmd = new NpgsqlCommand { Connection = conn })
        {
            foreach (NpgsqlParameter p in cmd.Parameters)
            {
                countCmd.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.Value));
            }
            countCmd.CommandText = $"{formattedCte}\nSELECT COUNT(*)::int FROM container_events;";
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));
        }

        cmd.Parameters.AddWithValue("@limitVal", limit);
        cmd.Parameters.AddWithValue("@offsetVal", offset);
        cmd.CommandText = $@"
{formattedCte}
SELECT
    event_name, event_at,
    row_id, container_no, size_type, iso_code, line, full_empty, cargo_type,
    effective_status, effective_location, block, row_no, bay, tier, effective_yard_status,
    gate_in_at, gate_out_at, days_in_yard, active_holds, damage_flag, seal_no,
    customer_name, cha, booking_no, boe_no, hazardous, reefer, last_updated_at, gate_pass_no,
    active_hold_types, truck_number, task_id, task_status, task_destination,
    zone, reefer_temperature_c, power_connected, max_gross_kg, payload_kg, manufacture_date
FROM container_events
ORDER BY {innerOrder}
LIMIT @limitVal OFFSET @offsetVal;";

        var rows = new List<(string, DateTimeOffset, InventoryDwellSqlHelper.FastContainerRow)>();
        await using (cmd)
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                var eventName = reader.GetString(0);
                var eventAt = reader.GetFieldValue<DateTimeOffset>(1);
                var row = new InventoryDwellSqlHelper.FastContainerRow(
                    RowId: reader.GetString(2),
                    ContainerNo: reader.GetString(3),
                    SizeType: reader.GetString(4),
                    IsoCode: reader.GetString(5),
                    Line: reader.GetString(6),
                    FullEmpty: reader.GetString(7),
                    CargoType: reader.GetString(8),
                    EffectiveStatus: reader.GetString(9),
                    EffectiveLocation: reader.GetString(10),
                    Block: reader.IsDBNull(11) ? null : reader.GetString(11),
                    Row: reader.IsDBNull(12) ? null : reader.GetString(12),
                    Bay: reader.IsDBNull(13) ? null : reader.GetString(13),
                    Tier: reader.IsDBNull(14) ? null : reader.GetString(14),
                    EffectiveYardStatus: reader.GetString(15),
                    GateInAt: reader.GetFieldValue<DateTimeOffset>(16),
                    GateOutAt: reader.IsDBNull(17) ? null : reader.GetFieldValue<DateTimeOffset>(17),
                    DaysInYard: reader.GetInt32(18),
                    ActiveHolds: reader.GetInt32(19),
                    DamageFlag: reader.GetBoolean(20),
                    SealNo: reader.GetString(21),
                    CustomerName: reader.GetString(22),
                    Cha: reader.GetString(23),
                    BookingNo: reader.GetString(24),
                    BoeNo: reader.GetString(25),
                    Hazardous: reader.GetBoolean(26),
                    Reefer: reader.GetBoolean(27),
                    LastUpdatedAt: reader.GetFieldValue<DateTimeOffset>(28),
                    GatePassNo: reader.IsDBNull(29) ? null : reader.GetString(29),
                    ActiveHoldTypes: reader.IsDBNull(30) ? Array.Empty<string>() : reader.GetFieldValue<string[]>(30),
                    TotalCount: totalCount,
                    TruckNumber: reader.IsDBNull(31) ? null : reader.GetString(31),
                    TaskId: reader.IsDBNull(32) ? "-" : reader.GetString(32),
                    TaskStatus: reader.IsDBNull(33) ? "-" : reader.GetString(33),
                    TaskDestination: reader.IsDBNull(34) ? "-" : reader.GetString(34),
                    Zone: reader.IsDBNull(35) ? null : reader.GetString(35),
                    ReeferTemperatureC: reader.IsDBNull(36) ? null : reader.GetDouble(36),
                    PowerConnected: reader.IsDBNull(37) ? null : reader.GetBoolean(37),
                    MaxGrossKg: reader.IsDBNull(38) ? null : reader.GetInt32(38),
                    PayloadKg: reader.IsDBNull(39) ? null : reader.GetInt32(39),
                    ManufactureDate: reader.IsDBNull(40) ? null : reader.GetString(40));

                rows.Add((eventName, eventAt, row));
            }
        }

        return (rows, totalCount);
    }

    private static string BuildEventOrderByClause(string? sort)
    {
        var key = sort?.Trim().ToLowerInvariant() ?? "date_desc";
        if (string.IsNullOrEmpty(key) || key is "date_desc" or "gatein_desc" or "gateindesc" or "event_desc" or "newest")
        {
            return "event_at DESC, container_no ASC";
        }
        if (key is "date_asc" or "gatein_asc" or "gateinasc" or "event_asc" or "oldest")
        {
            return "event_at ASC, container_no ASC";
        }

        var inner = InventoryDwellSqlHelper.BuildOrderByClause(sort);
        return $"{inner}, event_at DESC";
    }

    private static async Task ApplyTaskLocationUpdatesAsync(
        NpgsqlConnection conn,
        Guid clientId,
        Guid siteId,
        Dictionary<string, ContainerTaskLocationInfo> changedTasks,
        Dictionary<string, string> blockZones,
        CancellationToken ct)
    {
        foreach (var (containerNo, t) in changedTasks)
        {
            var isCompleted = string.Equals(t.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase);
            var hasDest = isCompleted
                && !string.IsNullOrWhiteSpace(t.Destination)
                && !t.Destination.Equals("GATE", StringComparison.OrdinalIgnoreCase)
                && t.Destination != "-";

            var slot = hasDest ? ParseSlot(t.Destination) : null;
            var block = slot?.Block;
            string? zone = null;
            if (!string.IsNullOrWhiteSpace(block) && blockZones.TryGetValue(block, out var z))
            {
                zone = z;
            }

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                UPDATE public.inventory_container_current
                SET
                    task_id = @taskId,
                    task_status = @taskStatus,
                    task_destination = @taskDest,
                    block = CASE WHEN effective_yard_status = 'Gate Out' OR gate_out_at IS NOT NULL THEN NULL ELSE COALESCE(@block, block) END,
                    row_no = CASE WHEN effective_yard_status = 'Gate Out' OR gate_out_at IS NOT NULL THEN NULL ELSE COALESCE(@rowNo, row_no) END,
                    bay = CASE WHEN effective_yard_status = 'Gate Out' OR gate_out_at IS NOT NULL THEN NULL ELSE COALESCE(@bay, bay) END,
                    tier = CASE WHEN effective_yard_status = 'Gate Out' OR gate_out_at IS NOT NULL THEN NULL ELSE COALESCE(@tier, tier) END,
                    zone = CASE WHEN effective_yard_status = 'Gate Out' OR gate_out_at IS NOT NULL THEN NULL ELSE COALESCE(@zone, zone) END,
                    effective_location = CASE
                        WHEN effective_yard_status = 'Gate Out' OR gate_out_at IS NOT NULL THEN 'Gate Out'
                        WHEN @hasDest THEN @taskDest
                        ELSE effective_location
                    END,
                    last_updated_at = GREATEST(last_updated_at, @updatedAt)
                WHERE client_id = @clientId
                  AND site_id = @siteId
                  AND container_no = @containerNo;";

            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);
            cmd.Parameters.AddWithValue("containerNo", NormalizeCleanContainerNo(containerNo));
            cmd.Parameters.AddWithValue("taskId", string.IsNullOrWhiteSpace(t.TaskId) ? "-" : t.TaskId);
            cmd.Parameters.AddWithValue("taskStatus", string.IsNullOrWhiteSpace(t.Status) ? "-" : t.Status);
            cmd.Parameters.AddWithValue("taskDest", string.IsNullOrWhiteSpace(t.Destination) ? "-" : t.Destination);
            cmd.Parameters.AddWithValue("hasDest", hasDest);
            cmd.Parameters.AddWithValue("block", (object?)block ?? DBNull.Value);
            cmd.Parameters.AddWithValue("rowNo", (object?)slot?.Row ?? DBNull.Value);
            cmd.Parameters.AddWithValue("bay", (object?)slot?.Bay ?? DBNull.Value);
            cmd.Parameters.AddWithValue("tier", (object?)slot?.Tier ?? DBNull.Value);
            cmd.Parameters.AddWithValue("zone", (object?)zone ?? DBNull.Value);
            cmd.Parameters.AddWithValue("updatedAt", DateTimeOffset.UtcNow);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        GateSiteSummaryCache.InvalidateSite(clientId, siteId);
    }

    private sealed record InventoryMetaRow(
        string? Zone,
        double? TemperatureC,
        bool? PowerConnected,
        int? MaxGrossKg,
        int? PayloadKg,
        string? ManufactureDate);

    private static async Task<Dictionary<string, InventoryMetaRow>> LoadInventoryContainerMetadataAsync(
        NpgsqlConnection conn,
        Guid clientId,
        Guid siteId,
        string[]? containerNos,
        CancellationToken ct)
    {
        var map = new Dictionary<string, InventoryMetaRow>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT DISTINCT ON (UPPER(REGEXP_REPLACE(container_no, '[^A-Za-z0-9]', '', 'g')))
                UPPER(REGEXP_REPLACE(container_no, '[^A-Za-z0-9]', '', 'g')) AS clean_no,
                zone,
                temperature_c,
                power_connected,
                max_gross_kg,
                payload_kg,
                manufacture_date
            FROM public.inventory_containers
            WHERE client_id = @clientId
              AND site_id = @siteId"
            + (containerNos is { Length: > 0 }
                ? "\n              AND UPPER(REGEXP_REPLACE(container_no, '[^A-Za-z0-9]', '', 'g')) = ANY(@containerNos)"
                : string.Empty)
            + "\n            ORDER BY UPPER(REGEXP_REPLACE(container_no, '[^A-Za-z0-9]', '', 'g')), updated_at DESC;";

        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        if (containerNos is { Length: > 0 })
        {
            cmd.Parameters.AddWithValue("containerNos", containerNos);
        }

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var cn = reader.GetString(0);
            map[cn] = new InventoryMetaRow(
                Zone: reader.IsDBNull(1) ? null : reader.GetString(1),
                TemperatureC: reader.IsDBNull(2) ? null : reader.GetDouble(2),
                PowerConnected: reader.IsDBNull(3) ? null : reader.GetBoolean(3),
                MaxGrossKg: reader.IsDBNull(4) ? null : reader.GetInt32(4),
                PayloadKg: reader.IsDBNull(5) ? null : reader.GetInt32(5),
                ManufactureDate: reader.IsDBNull(6) ? null : reader.GetString(6));
        }

        return map;
    }

    private static async Task ExecuteUpsertBatchAsync(
        NpgsqlConnection conn,
        Guid clientId,
        Guid siteId,
        IReadOnlyList<InventoryDwellSqlHelper.FastContainerRow> batch,
        Dictionary<string, ContainerTaskLocationInfo> taskMap,
        Dictionary<string, string> blockZones,
        Dictionary<string, InventoryMetaRow> invMetaMap,
        CancellationToken ct)
    {
        if (batch.Count == 0) return;

        var n = batch.Count;
        var containerNos = new string[n];
        var rowIds = new string[n];
        var sizeTypes = new string[n];
        var isoCodes = new string[n];
        var lines = new string[n];
        var fullEmpties = new string[n];
        var cargoTypes = new string[n];
        var effectiveStatuses = new string[n];
        var effectiveLocations = new string[n];
        var blocks = new string?[n];
        var rowNos = new string?[n];
        var bays = new string?[n];
        var tiers = new string?[n];
        var zones = new string?[n];
        var effectiveYardStatuses = new string[n];
        var gateInAts = new DateTimeOffset[n];
        var gateOutAts = new DateTimeOffset?[n];
        var activeHolds = new int[n];
        var holdTypesJson = new string[n];
        var damageFlags = new bool[n];
        var sealNos = new string[n];
        var customerNames = new string[n];
        var chas = new string[n];
        var bookingNos = new string[n];
        var boeNos = new string[n];
        var hazardousFlags = new bool[n];
        var reeferFlags = new bool[n];
        var lastUpdatedAts = new DateTimeOffset[n];
        var gatePassNos = new string?[n];
        var truckNumbers = new string?[n];
        var taskIds = new string[n];
        var taskStatuses = new string[n];
        var taskDestinations = new string[n];
        var tempCs = new double?[n];
        var powerConns = new bool?[n];
        var maxGrossKgs = new int?[n];
        var payloadKgs = new int?[n];
        var mfgDates = new string?[n];

        for (var i = 0; i < n; i++)
        {
            var r = batch[i];
            taskMap.TryGetValue(r.ContainerNo, out var t);
            invMetaMap.TryGetValue(r.ContainerNo, out var meta);

            var taskId = !string.IsNullOrWhiteSpace(t?.TaskId) ? t.TaskId : "-";
            var taskStatus = !string.IsNullOrWhiteSpace(t?.Status) ? t.Status : "-";
            var taskDest = !string.IsNullOrWhiteSpace(t?.Destination) ? t.Destination : "-";

            var hasSlot = !string.IsNullOrWhiteSpace(r.Block) && r.Block != "-";
            var isGatedOut = r.EffectiveLocation == "Gate Out" || r.GateOutAt.HasValue;
            var isTaskCompleted = string.Equals(taskStatus, "COMPLETED", StringComparison.OrdinalIgnoreCase);
            var hasTaskDest = isTaskCompleted
                && !string.IsNullOrWhiteSpace(taskDest)
                && !taskDest.Equals("GATE", StringComparison.OrdinalIgnoreCase)
                && taskDest != "-";
            var taskSlot = hasTaskDest ? ParseSlot(taskDest) : null;

            var effectiveLocation = isGatedOut
                ? "Gate Out"
                : (taskSlot is not null && !string.IsNullOrWhiteSpace(taskSlot.Block)
                    ? taskDest
                    : (hasSlot
                        ? $"{r.Block}-{r.Row}-{r.Bay}-{r.Tier}"
                        : (!string.IsNullOrWhiteSpace(r.EffectiveLocation) && r.EffectiveLocation != "In Yard" && r.EffectiveLocation != "-"
                            ? r.EffectiveLocation
                            : (hasTaskDest ? taskDest : r.EffectiveLocation))));

            var effectiveSlot = isGatedOut
                ? null
                : (taskSlot is not null && !string.IsNullOrWhiteSpace(taskSlot.Block)
                    ? taskSlot
                    : (hasSlot
                        ? new YardSlotDto(r.Block!, r.Row ?? "-", r.Bay ?? "-", r.Tier ?? "-")
                        : ParseSlot(effectiveLocation)));

            var effectiveStatus = effectiveLocation == "Gate Out"
                ? "Gate-Out"
                : (r.ActiveHolds > 0 ? "Special Hold" : r.EffectiveStatus);

            string? zone = meta?.Zone;
            if (string.IsNullOrWhiteSpace(zone) && effectiveSlot?.Block is not null && blockZones.TryGetValue(effectiveSlot.Block, out var mappedZone))
            {
                zone = mappedZone;
            }

            containerNos[i] = r.ContainerNo;
            rowIds[i] = r.RowId;
            sizeTypes[i] = r.SizeType;
            isoCodes[i] = r.IsoCode;
            lines[i] = r.Line;
            fullEmpties[i] = r.FullEmpty;
            cargoTypes[i] = r.CargoType;
            effectiveStatuses[i] = effectiveStatus;
            effectiveLocations[i] = effectiveLocation;
            blocks[i] = effectiveSlot?.Block;
            rowNos[i] = effectiveSlot?.Row;
            bays[i] = effectiveSlot?.Bay;
            tiers[i] = effectiveSlot?.Tier;
            zones[i] = zone;
            effectiveYardStatuses[i] = isGatedOut ? "Gate Out" : r.EffectiveYardStatus;
            gateInAts[i] = r.GateInAt;
            gateOutAts[i] = r.GateOutAt;
            activeHolds[i] = r.ActiveHolds;
            holdTypesJson[i] = JsonSerializer.Serialize(r.ActiveHoldTypes ?? Array.Empty<string>());
            damageFlags[i] = r.DamageFlag;
            sealNos[i] = r.SealNo;
            customerNames[i] = r.CustomerName;
            chas[i] = r.Cha;
            bookingNos[i] = r.BookingNo;
            boeNos[i] = r.BoeNo;
            hazardousFlags[i] = r.Hazardous;
            reeferFlags[i] = r.Reefer;
            lastUpdatedAts[i] = r.LastUpdatedAt;
            gatePassNos[i] = r.GatePassNo;
            truckNumbers[i] = r.TruckNumber;
            taskIds[i] = taskId;
            taskStatuses[i] = taskStatus;
            taskDestinations[i] = taskDest;
            tempCs[i] = meta?.TemperatureC;
            powerConns[i] = meta is not null && (meta.PowerConnected == true || meta.TemperatureC.HasValue)
                ? meta.PowerConnected
                : null;
            maxGrossKgs[i] = meta?.MaxGrossKg;
            payloadKgs[i] = meta?.PayloadKg;
            mfgDates[i] = meta?.ManufactureDate;
        }

        await using var cmd = conn.CreateCommand();
        cmd.CommandTimeout = 30;
        cmd.CommandText = @"
            INSERT INTO public.inventory_container_current (
                client_id, site_id, container_no, row_id, size_type, iso_code, line,
                full_empty, cargo_type, effective_status, effective_location,
                block, row_no, bay, tier, zone, effective_yard_status,
                gate_in_at, gate_out_at, active_holds, active_hold_types,
                damage_flag, seal_no, customer_name, cha, booking_no, boe_no,
                hazardous, reefer, last_updated_at, gate_pass_no, truck_number,
                task_id, task_status, task_destination,
                reefer_temperature_c, power_connected, max_gross_kg, payload_kg, manufacture_date
            )
            SELECT
                @clientId, @siteId, u.container_no, u.row_id, u.size_type, u.iso_code, u.line,
                u.full_empty, u.cargo_type, u.effective_status, u.effective_location,
                u.block, u.row_no, u.bay, u.tier, u.zone, u.effective_yard_status,
                u.gate_in_at, u.gate_out_at, u.active_holds,
                COALESCE(ARRAY(SELECT jsonb_array_elements_text(u.hold_types_json::jsonb)), ARRAY[]::TEXT[]),
                u.damage_flag, u.seal_no, u.customer_name, u.cha, u.booking_no, u.boe_no,
                u.hazardous, u.reefer, u.last_updated_at, u.gate_pass_no, u.truck_number,
                u.task_id, u.task_status, u.task_destination,
                u.reefer_temperature_c, u.power_connected, u.max_gross_kg, u.payload_kg, u.manufacture_date
            FROM UNNEST(
                @containerNos::varchar[], @rowIds::varchar[], @sizeTypes::varchar[], @isoCodes::varchar[], @lines::varchar[],
                @fullEmpties::varchar[], @cargoTypes::varchar[], @effectiveStatuses::varchar[], @effectiveLocations::varchar[],
                @blocks::varchar[], @rowNos::varchar[], @bays::varchar[], @tiers::varchar[], @zones::varchar[], @effectiveYardStatuses::varchar[],
                @gateInAts::timestamptz[], @gateOutAts::timestamptz[], @activeHolds::int[], @holdTypesJson::text[],
                @damageFlags::boolean[], @sealNos::varchar[], @customerNames::varchar[], @chas::varchar[], @bookingNos::varchar[], @boeNos::varchar[],
                @hazardousFlags::boolean[], @reeferFlags::boolean[], @lastUpdatedAts::timestamptz[], @gatePassNos::varchar[], @truckNumbers::varchar[],
                @taskIds::varchar[], @taskStatuses::varchar[], @taskDestinations::varchar[],
                @tempCs::double precision[], @powerConns::boolean[], @maxGrossKgs::int[], @payloadKgs::int[], @mfgDates::varchar[]
            ) AS u(
                container_no, row_id, size_type, iso_code, line,
                full_empty, cargo_type, effective_status, effective_location,
                block, row_no, bay, tier, zone, effective_yard_status,
                gate_in_at, gate_out_at, active_holds, hold_types_json,
                damage_flag, seal_no, customer_name, cha, booking_no, boe_no,
                hazardous, reefer, last_updated_at, gate_pass_no, truck_number,
                task_id, task_status, task_destination,
                reefer_temperature_c, power_connected, max_gross_kg, payload_kg, manufacture_date
            )
            ON CONFLICT (client_id, site_id, container_no) DO UPDATE SET
                row_id = EXCLUDED.row_id,
                size_type = EXCLUDED.size_type,
                iso_code = EXCLUDED.iso_code,
                line = EXCLUDED.line,
                full_empty = EXCLUDED.full_empty,
                cargo_type = EXCLUDED.cargo_type,
                effective_status = EXCLUDED.effective_status,
                effective_location = EXCLUDED.effective_location,
                block = EXCLUDED.block,
                row_no = EXCLUDED.row_no,
                bay = EXCLUDED.bay,
                tier = EXCLUDED.tier,
                zone = EXCLUDED.zone,
                effective_yard_status = EXCLUDED.effective_yard_status,
                gate_in_at = EXCLUDED.gate_in_at,
                gate_out_at = EXCLUDED.gate_out_at,
                active_holds = EXCLUDED.active_holds,
                active_hold_types = EXCLUDED.active_hold_types,
                damage_flag = EXCLUDED.damage_flag,
                seal_no = EXCLUDED.seal_no,
                customer_name = EXCLUDED.customer_name,
                cha = EXCLUDED.cha,
                booking_no = EXCLUDED.booking_no,
                boe_no = EXCLUDED.boe_no,
                hazardous = EXCLUDED.hazardous,
                reefer = EXCLUDED.reefer,
                last_updated_at = EXCLUDED.last_updated_at,
                gate_pass_no = EXCLUDED.gate_pass_no,
                truck_number = EXCLUDED.truck_number,
                task_id = EXCLUDED.task_id,
                task_status = EXCLUDED.task_status,
                task_destination = EXCLUDED.task_destination,
                reefer_temperature_c = EXCLUDED.reefer_temperature_c,
                power_connected = EXCLUDED.power_connected,
                max_gross_kg = EXCLUDED.max_gross_kg,
                payload_kg = EXCLUDED.payload_kg,
                manufacture_date = EXCLUDED.manufacture_date;";

        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("containerNos", containerNos);
        cmd.Parameters.AddWithValue("rowIds", rowIds);
        cmd.Parameters.AddWithValue("sizeTypes", sizeTypes);
        cmd.Parameters.AddWithValue("isoCodes", isoCodes);
        cmd.Parameters.AddWithValue("lines", lines);
        cmd.Parameters.AddWithValue("fullEmpties", fullEmpties);
        cmd.Parameters.AddWithValue("cargoTypes", cargoTypes);
        cmd.Parameters.AddWithValue("effectiveStatuses", effectiveStatuses);
        cmd.Parameters.AddWithValue("effectiveLocations", effectiveLocations);
        cmd.Parameters.AddWithValue("blocks", NpgsqlDbType.Array | NpgsqlDbType.Varchar, blocks);
        cmd.Parameters.AddWithValue("rowNos", NpgsqlDbType.Array | NpgsqlDbType.Varchar, rowNos);
        cmd.Parameters.AddWithValue("bays", NpgsqlDbType.Array | NpgsqlDbType.Varchar, bays);
        cmd.Parameters.AddWithValue("tiers", NpgsqlDbType.Array | NpgsqlDbType.Varchar, tiers);
        cmd.Parameters.AddWithValue("zones", NpgsqlDbType.Array | NpgsqlDbType.Varchar, zones);
        cmd.Parameters.AddWithValue("effectiveYardStatuses", effectiveYardStatuses);
        cmd.Parameters.AddWithValue("gateInAts", gateInAts);
        cmd.Parameters.AddWithValue("gateOutAts", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz, gateOutAts);
        cmd.Parameters.AddWithValue("activeHolds", activeHolds);
        cmd.Parameters.AddWithValue("holdTypesJson", holdTypesJson);
        cmd.Parameters.AddWithValue("damageFlags", damageFlags);
        cmd.Parameters.AddWithValue("sealNos", sealNos);
        cmd.Parameters.AddWithValue("customerNames", customerNames);
        cmd.Parameters.AddWithValue("chas", chas);
        cmd.Parameters.AddWithValue("bookingNos", bookingNos);
        cmd.Parameters.AddWithValue("boeNos", boeNos);
        cmd.Parameters.AddWithValue("hazardousFlags", hazardousFlags);
        cmd.Parameters.AddWithValue("reeferFlags", reeferFlags);
        cmd.Parameters.AddWithValue("lastUpdatedAts", lastUpdatedAts);
        cmd.Parameters.AddWithValue("gatePassNos", NpgsqlDbType.Array | NpgsqlDbType.Varchar, gatePassNos);
        cmd.Parameters.AddWithValue("truckNumbers", NpgsqlDbType.Array | NpgsqlDbType.Varchar, truckNumbers);
        cmd.Parameters.AddWithValue("taskIds", taskIds);
        cmd.Parameters.AddWithValue("taskStatuses", taskStatuses);
        cmd.Parameters.AddWithValue("taskDestinations", taskDestinations);
        cmd.Parameters.AddWithValue("tempCs", NpgsqlDbType.Array | NpgsqlDbType.Double, tempCs);
        cmd.Parameters.AddWithValue("powerConns", NpgsqlDbType.Array | NpgsqlDbType.Boolean, powerConns);
        cmd.Parameters.AddWithValue("maxGrossKgs", NpgsqlDbType.Array | NpgsqlDbType.Integer, maxGrossKgs);
        cmd.Parameters.AddWithValue("payloadKgs", NpgsqlDbType.Array | NpgsqlDbType.Integer, payloadKgs);
        cmd.Parameters.AddWithValue("mfgDates", NpgsqlDbType.Array | NpgsqlDbType.Varchar, mfgDates);

        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static YardSlotDto? ParseSlot(string? location)
    {
        if (string.IsNullOrWhiteSpace(location) ||
            location.Equals("In Yard", StringComparison.OrdinalIgnoreCase) ||
            location.Equals("Gate Out", StringComparison.OrdinalIgnoreCase) ||
            location.Equals("GATE", StringComparison.OrdinalIgnoreCase) ||
            location == "-")
        {
            return null;
        }

        var parts = location.Split('-', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 4)
        {
            return new YardSlotDto(parts[0], parts[2], parts[1], parts[3]);
        }

        return null;
    }

    private static string BuildSiteKey(Guid clientId, Guid siteId) => $"{clientId:N}|{siteId:N}";

    private static string NormalizeCleanContainerNo(string raw) =>
        new(raw.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string BuildFilterCacheKey(InventorySearchCriteria criteria)
    {
        var yardStatuses = criteria.YardStatuses is { Count: > 0 }
            ? string.Join(",", criteria.YardStatuses.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            : string.Empty;

        return JsonSerializer.Serialize(new
        {
            criteria.Search,
            criteria.Status,
            criteria.Size,
            criteria.Type,
            criteria.Line,
            criteria.Block,
            criteria.Hold,
            criteria.Location,
            criteria.GateInFrom,
            criteria.GateInTo,
            criteria.GateOutFrom,
            criteria.GateOutTo,
            criteria.DwellMin,
            criteria.DwellMax,
            criteria.Customer,
            criteria.Boe,
            criteria.Booking,
            criteria.Truck,
            criteria.Hazardous,
            criteria.Reefer,
            criteria.ContainerNo,
            criteria.ByCargo,
            criteria.Dwell,
            criteria.Date,
            criteria.IncludeNullYardLocation,
            yardStatuses,
            criteria.HighRisk
        });
    }
}
