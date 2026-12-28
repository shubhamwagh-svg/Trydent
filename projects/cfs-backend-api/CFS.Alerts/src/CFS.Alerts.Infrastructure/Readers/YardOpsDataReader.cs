using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.DTOs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Alerts.Infrastructure.Readers;

/// <summary>
/// Verified read-only PostgreSQL reader against CFS.YardOps (cfs_yardops).
/// Column and table names match YardOpsDbContext & database/001..010 SQL schemas verbatim.
/// </summary>
public sealed class YardOpsDataReader : IYardOpsDataReader, IAsyncDisposable, IDisposable
{
    private readonly NpgsqlDataSource? _dataSource;
    private readonly ILogger<YardOpsDataReader> _logger;

    public YardOpsDataReader(IConfiguration configuration, ILogger<YardOpsDataReader> logger)
    {
        _logger = logger;
        _dataSource = ConnectionStringResolver.CreateOptionalDataSource(configuration, "YardOps", "cfs_yardops", logger);
    }

    public async Task<ServiceProbeResult> CheckHealthAsync(CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            return new ServiceProbeResult("CFS.YardOps", false, "YardOps database connection string is not configured.");
        }

        try
        {
            await using var cmd = _dataSource.CreateCommand("SELECT 1;");
            await cmd.ExecuteScalarAsync(ct);
            return new ServiceProbeResult("CFS.YardOps", true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "CFS.YardOps health probe failed.");
            return new ServiceProbeResult("CFS.YardOps", false, ex.Message);
        }
    }

    public async Task<YardOpsEvaluationSnapshot> GetSiteSnapshotAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset lookbackSince,
        CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            throw new InvalidOperationException("CFS.YardOps data source is not configured.");
        }

        var tasks = await ReadTasksAsync(clientId, siteId, lookbackSince, ct);
        var events = await ReadYardEventsAsync(clientId, siteId, lookbackSince, ct);
        var placements = await ReadActivePlacementsAsync(clientId, siteId, ct);
        var approvals = await ReadApprovalsAsync(clientId, siteId, lookbackSince, ct);
        var audits = await ReadTaskAuditsAsync(clientId, siteId, lookbackSince, ct);
        var zones = await ReadZonesAsync(siteId, ct);
        var holds = await ReadYardHoldsAsync(clientId, siteId, ct);
        var equipment = await ReadEquipmentAsync(clientId, siteId, ct);

        return new YardOpsEvaluationSnapshot(tasks, events, placements, approvals, audits, zones, holds, equipment);
    }

    private async Task<List<YardTaskSnapshot>> ReadTasksAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<YardTaskSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, type, priority, status, container_no, source, destination,
                   equipment_id, operator_id, operator_name, due, sla,
                   created_at, created_by, updated_at, completed_at, override_reason, group_id, notes
            FROM public.yard_tasks
            WHERE client_id = @clientId AND site_id = @siteId AND is_deleted = false
              AND (status NOT IN ('COMPLETED','CANCELLED','FAILED') OR updated_at >= @since)
            ORDER BY updated_at DESC
            LIMIT 2000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("since", since);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new YardTaskSnapshot(
                r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.GetString(4), r.GetString(5), r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.IsDBNull(9) ? null : r.GetString(9),
                r.IsDBNull(10) ? null : r.GetFieldValue<DateTimeOffset>(10),
                r.GetString(11),
                r.GetFieldValue<DateTimeOffset>(12),
                r.GetString(13),
                r.GetFieldValue<DateTimeOffset>(14),
                r.IsDBNull(15) ? null : r.GetFieldValue<DateTimeOffset>(15),
                r.IsDBNull(16) ? null : r.GetString(16),
                r.IsDBNull(17) ? null : r.GetString(17),
                r.IsDBNull(18) ? null : r.GetString(18)));
        }
        return list;
    }

    private async Task<List<YardEventSnapshot>> ReadYardEventsAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<YardEventSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT e.id, e.visit_id, e.event_type, e.event_status, e.device_id,
                   e.captured_at, e.event_timestamp, e.created_at, e.container_number, e.container_confidence,
                   e.accuracy_meters, e.fix_type, e.hdop, e.distance_mm, e.sensor_type, e.sensor_id,
                   e.parking_spot_id, e.parking_spot_name, e.tier, e.task_id, e.is_gate_out,
                   ST_Y(e.gps_point), ST_X(e.gps_point),
                   COALESCE((SELECT array_agg(img.url) FROM public.yard_event_images img WHERE img.yard_event_id = e.id), ARRAY[]::text[])
            FROM public.yard_events e
            WHERE e.client_id = @clientId AND e.site_id = @siteId AND e.event_timestamp >= @since
            ORDER BY e.event_timestamp DESC
            LIMIT 2000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("since", since);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new YardEventSnapshot(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetString(4),
                r.GetFieldValue<DateTimeOffset>(5), r.GetFieldValue<DateTimeOffset>(6), r.GetFieldValue<DateTimeOffset>(7),
                r.GetString(8), r.GetDouble(9),
                r.IsDBNull(10) ? null : r.GetDouble(10),
                r.IsDBNull(11) ? null : r.GetString(11),
                r.IsDBNull(12) ? null : r.GetDouble(12),
                r.IsDBNull(13) ? null : r.GetDouble(13),
                r.IsDBNull(14) ? null : r.GetString(14),
                r.IsDBNull(15) ? null : r.GetString(15),
                r.IsDBNull(16) ? null : r.GetGuid(16),
                r.IsDBNull(17) ? null : r.GetString(17),
                r.IsDBNull(18) ? null : r.GetString(18),
                r.IsDBNull(19) ? null : r.GetString(19),
                r.GetBoolean(20),
                r.IsDBNull(21) ? null : r.GetDouble(21),
                r.IsDBNull(22) ? null : r.GetDouble(22),
                r.IsDBNull(23) ? [] : r.GetFieldValue<string[]>(23)));
        }
        return list;
    }

    private async Task<List<YardPlacementSnapshot>> ReadActivePlacementsAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var list = new List<YardPlacementSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, container_number, bay, row_code, logical_stack_number, tier, parking_location, placed_at
            FROM public.container_placements
            WHERE client_id = @clientId AND site_id = @siteId AND removed_at IS NULL
            LIMIT 5000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new YardPlacementSnapshot(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.GetInt32(4), r.GetInt32(5), r.GetString(6), r.GetFieldValue<DateTimeOffset>(7)));
        }
        return list;
    }

    private async Task<List<YardTaskApprovalSnapshot>> ReadApprovalsAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<YardTaskApprovalSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, task_id, container_no, from_slot, to_slot, reason, status, requested_by, created_at, decided_by
            FROM public.task_approvals
            WHERE client_id = @clientId AND site_id = @siteId
              AND (status = 'PENDING' OR created_at >= @since)
            ORDER BY created_at DESC
            LIMIT 1000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("since", since);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new YardTaskApprovalSnapshot(
                r.GetGuid(0), r.IsDBNull(1) ? null : r.GetString(1),
                r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
                r.GetString(6), r.GetString(7), r.GetFieldValue<DateTimeOffset>(8),
                r.IsDBNull(9) ? null : r.GetString(9)));
        }
        return list;
    }

    private async Task<List<YardTaskAuditSnapshot>> ReadTaskAuditsAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<YardTaskAuditSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, task_id, entity, action, details, performed_by, performed_at
            FROM public.task_audit_logs
            WHERE client_id = @clientId AND site_id = @siteId AND performed_at >= @since
            ORDER BY performed_at DESC
            LIMIT 1000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("since", since);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new YardTaskAuditSnapshot(
                r.GetGuid(0), r.IsDBNull(1) ? null : r.GetString(1),
                r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
                r.GetFieldValue<DateTimeOffset>(6)));
        }
        return list;
    }

    private async Task<List<YardZoneSnapshot>> ReadZonesAsync(Guid siteId, CancellationToken ct)
    {
        var list = new List<YardZoneSnapshot>();
        try
        {
            await using var cmd = _dataSource!.CreateCommand(@"
                SELECT z.zone_id, z.zone_name, c.category_code, c.category_name, z.blocks
                FROM public.zones z
                INNER JOIN public.zone_categories c ON c.id = z.category_id
                WHERE z.site_id = @siteId AND z.status = 'Active';");
            cmd.Parameters.AddWithValue("siteId", siteId);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new YardZoneSnapshot(
                    r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                    r.IsDBNull(4) ? [] : r.GetFieldValue<string[]>(4)));
            }
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            _logger.LogDebug("public.zones table not found in cfs_yardops.");
        }
        return list;
    }

    private async Task<List<YardHoldSnapshot>> ReadYardHoldsAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var list = new List<YardHoldSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, container_no, type, reason, is_active, since
            FROM public.container_holds
            WHERE client_id = @clientId AND site_id = @siteId AND is_active = true;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new YardHoldSnapshot(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.GetBoolean(4), r.GetFieldValue<DateTimeOffset>(5)));
        }
        return list;
    }

    private async Task<List<string>> ReadEquipmentAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var list = new List<string>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT equipment_id FROM public.yard_equipment
            WHERE client_id = @clientId AND site_id = @siteId AND status = 'Active';");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(r.GetString(0));
        }
        return list;
    }

    public ValueTask DisposeAsync() => _dataSource is not null ? _dataSource.DisposeAsync() : ValueTask.CompletedTask;
    public void Dispose() => _dataSource?.Dispose();
}
