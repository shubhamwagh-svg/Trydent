using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.DTOs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Alerts.Infrastructure.Readers;

/// <summary>
/// Verified read-only PostgreSQL reader against CFS.Gate (cfs_gate).
/// Column and table names match CFS.Gate/database/001..011 SQL schemas verbatim.
/// </summary>
public sealed class GateDataReader : IGateDataReader, IAsyncDisposable, IDisposable
{
    private readonly NpgsqlDataSource? _dataSource;
    private readonly ILogger<GateDataReader> _logger;

    public GateDataReader(IConfiguration configuration, ILogger<GateDataReader> logger)
    {
        _logger = logger;
        _dataSource = ConnectionStringResolver.CreateOptionalDataSource(configuration, "Gate", "cfs_gate", logger);
    }

    public async Task<ServiceProbeResult> CheckHealthAsync(CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            return new ServiceProbeResult("CFS.Gate", false, "Gate database connection string is not configured.");
        }

        try
        {
            await using var cmd = _dataSource.CreateCommand("SELECT 1;");
            await cmd.ExecuteScalarAsync(ct);
            return new ServiceProbeResult("CFS.Gate", true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "CFS.Gate health probe failed.");
            return new ServiceProbeResult("CFS.Gate", false, ex.Message);
        }
    }

    public async Task<IReadOnlyList<TenantSiteScope>> GetActiveTenantsAsync(CancellationToken ct = default)
    {
        if (_dataSource is null) return [];

        var list = new List<TenantSiteScope>();
        try
        {
            await using var cmd = _dataSource.CreateCommand(@"
                SELECT DISTINCT client_id, site_id FROM public.visits
                UNION
                SELECT DISTINCT client_id, site_id FROM public.inventory_containers
                UNION
                SELECT DISTINCT client_id, site_id FROM public.gate_devices;");
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new TenantSiteScope(r.GetGuid(0), r.GetGuid(1)));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate active tenants from CFS.Gate.");
        }
        return list;
    }

    public async Task<GateEvaluationSnapshot> GetSiteSnapshotAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset lookbackSince,
        CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            throw new InvalidOperationException("CFS.Gate data source is not configured.");
        }

        var visits = await ReadVisitsAsync(clientId, siteId, lookbackSince, ct);
        var events = await ReadGateEventsAsync(clientId, siteId, lookbackSince, ct);
        var gatePasses = await ReadGatePassesAsync(clientId, siteId, lookbackSince, ct);
        var inventory = await ReadInventoryContainersAsync(clientId, siteId, ct);
        var holds = await ReadHoldsAsync(clientId, siteId, ct);
        var customs = await ReadCustomsAsync(clientId, siteId, ct);
        var moves = await ReadInventoryMovesAsync(clientId, siteId, lookbackSince, ct);
        var audits = await ReadInventoryAuditsAsync(clientId, siteId, lookbackSince, ct);
        var docs = await ReadDocumentsAsync(clientId, siteId, ct);
        var telemetry = await ReadDeviceTelemetryAsync(clientId, siteId, lookbackSince, ct);
        var devices = await ReadRegisteredDevicesAsync(clientId, siteId, ct);

        return new GateEvaluationSnapshot(
            visits, events, gatePasses, inventory, holds, customs, moves, audits, docs, telemetry, devices);
    }

    private async Task<List<GateVisitSnapshot>> ReadVisitsAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<GateVisitSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT v.id, v.visit_number, v.container_number, v.container_number_confidence,
                   v.truck_number, v.truck_number_confidence, COALESCE(v.source, 'OCR'),
                   v.gate_pass_no, v.docs_status, v.review_status, v.seal_no, v.task_id,
                   v.arrived_at, v.departed_at, v.created_at,
                   COALESCE(vc.damage_flag, false), COALESCE(vc.on_hold, false), vc.trailer_number
            FROM public.visits v
            LEFT JOIN LATERAL (
                SELECT damage_flag, on_hold, trailer_number
                FROM public.visit_containers
                WHERE visit_id = v.id
                ORDER BY created_at ASC
                LIMIT 1
            ) vc ON true
            WHERE v.client_id = @clientId AND v.site_id = @siteId
              AND (v.updated_at >= @since OR v.departed_at IS NULL)
            ORDER BY v.created_at DESC
            LIMIT 1000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("since", since);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GateVisitSnapshot(
                r.GetGuid(0),
                r.GetString(1),
                r.GetString(2),
                r.IsDBNull(3) ? null : Convert.ToDouble(r.GetDecimal(3)),
                r.GetString(4),
                r.IsDBNull(5) ? null : Convert.ToDouble(r.GetDecimal(5)),
                r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.IsDBNull(9) ? null : r.GetString(9),
                r.IsDBNull(10) ? null : r.GetString(10),
                r.IsDBNull(11) ? null : r.GetString(11),
                r.IsDBNull(12) ? null : r.GetFieldValue<DateTimeOffset>(12),
                r.IsDBNull(13) ? null : r.GetFieldValue<DateTimeOffset>(13),
                r.GetFieldValue<DateTimeOffset>(14),
                r.GetBoolean(15),
                r.GetBoolean(16),
                r.IsDBNull(17) ? null : r.GetString(17)));
        }
        return list;
    }

    private async Task<List<GateEventSnapshot>> ReadGateEventsAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<GateEventSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT e.id, e.visit_id, v.visit_number, e.event_type, e.device_id,
                   e.captured_at, e.received_at, e.created_by_user_id,
                   e.detected_container_number, e.detected_container_confidence,
                   e.detected_truck_number, e.detected_truck_confidence,
                   COALESCE((SELECT array_agg(img.image_url) FROM public.gate_event_images img WHERE img.gate_event_id = e.id), ARRAY[]::text[])
            FROM public.gate_events e
            INNER JOIN public.visits v ON v.id = e.visit_id
            WHERE e.client_id = @clientId AND e.site_id = @siteId AND e.captured_at >= @since
            ORDER BY e.captured_at DESC
            LIMIT 1000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("since", since);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GateEventSnapshot(
                r.GetGuid(0),
                r.GetGuid(1),
                r.GetString(2),
                r.GetString(3),
                r.GetString(4),
                r.GetFieldValue<DateTimeOffset>(5),
                r.GetFieldValue<DateTimeOffset>(6),
                r.IsDBNull(7) ? null : r.GetGuid(7),
                r.GetString(8),
                r.IsDBNull(9) ? null : Convert.ToDouble(r.GetDecimal(9)),
                r.GetString(10),
                r.IsDBNull(11) ? null : Convert.ToDouble(r.GetDecimal(11)),
                r.IsDBNull(12) ? [] : r.GetFieldValue<string[]>(12)));
        }
        return list;
    }

    private async Task<List<GatePassSnapshot>> ReadGatePassesAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<GatePassSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, gate_pass_number, container_number, gate_type, status, created_at
            FROM public.gate_passes
            WHERE client_id = @clientId AND site_id = @siteId AND updated_at >= @since
            ORDER BY created_at DESC
            LIMIT 1000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("since", since.AddDays(-7));

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GatePassSnapshot(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetFieldValue<DateTimeOffset>(5)));
        }
        return list;
    }

    private async Task<List<GateInventoryContainerSnapshot>> ReadInventoryContainersAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var list = new List<GateInventoryContainerSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, container_no, current_location, yard_status, block, bay, row, tier, zone,
                   seal_no, customer_name, damage_flag, hazardous, gate_in_at, gate_out_at, created_at
            FROM public.inventory_containers
            WHERE client_id = @clientId AND site_id = @siteId
              AND (gate_out_at IS NULL OR updated_at >= NOW() - INTERVAL '2 days')
            ORDER BY created_at DESC
            LIMIT 5000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GateInventoryContainerSnapshot(
                r.GetGuid(0),
                r.GetString(1),
                r.GetString(2),
                r.GetString(3),
                r.IsDBNull(4) ? null : r.GetString(4),
                r.IsDBNull(5) ? null : r.GetString(5),
                r.IsDBNull(6) ? null : r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.IsDBNull(9) ? null : r.GetString(9),
                r.IsDBNull(10) ? null : r.GetString(10),
                r.GetBoolean(11),
                r.GetBoolean(12),
                r.IsDBNull(13) ? null : r.GetFieldValue<DateTimeOffset>(13),
                r.IsDBNull(14) ? null : r.GetFieldValue<DateTimeOffset>(14),
                r.GetFieldValue<DateTimeOffset>(15)));
        }
        return list;
    }

    private async Task<List<GateHoldSnapshot>> ReadHoldsAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var list = new List<GateHoldSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, container_no, ref, type, reason, status, created_by, created_at, released_by, released_at
            FROM public.inventory_holds
            WHERE client_id = @clientId AND site_id = @siteId
              AND (status = 'Active' OR released_at >= NOW() - INTERVAL '2 days')
            ORDER BY created_at DESC
            LIMIT 2000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GateHoldSnapshot(
                r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetString(5), r.GetString(6), r.GetFieldValue<DateTimeOffset>(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                r.IsDBNull(9) ? null : r.GetFieldValue<DateTimeOffset>(9)));
        }
        return list;
    }

    private async Task<List<GateCustomsSnapshot>> ReadCustomsAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var list = new List<GateCustomsSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT container_no, customs_status, bill_of_entry
            FROM public.inventory_customs
            WHERE client_id = @clientId AND site_id = @siteId
            LIMIT 3000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GateCustomsSnapshot(r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2)));
        }
        return list;
    }

    private async Task<List<GateInventoryMoveSnapshot>> ReadInventoryMovesAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<GateInventoryMoveSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, container_no, job_id, from_block, to_block, reason, operator, equipment, moved_at
            FROM public.inventory_moves
            WHERE client_id = @clientId AND site_id = @siteId AND moved_at >= @since
            ORDER BY moved_at DESC
            LIMIT 1000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("since", since);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GateInventoryMoveSnapshot(
                r.GetGuid(0), r.GetString(1), r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3),
                r.GetString(4),
                r.IsDBNull(5) ? null : r.GetString(5),
                r.IsDBNull(6) ? null : r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7),
                r.GetFieldValue<DateTimeOffset>(8)));
        }
        return list;
    }

    private async Task<List<GateAuditSnapshot>> ReadInventoryAuditsAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<GateAuditSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT id, container_no, at, actor, action, text, previous_container_no, reason
            FROM public.inventory_audits
            WHERE client_id = @clientId AND site_id = @siteId AND at >= @since
            ORDER BY at DESC
            LIMIT 1000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);
        cmd.Parameters.AddWithValue("since", since);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GateAuditSnapshot(
                r.GetGuid(0), r.GetString(1), r.GetFieldValue<DateTimeOffset>(2),
                r.GetString(3), r.GetString(4), r.GetString(5),
                r.IsDBNull(6) ? null : r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7)));
        }
        return list;
    }

    private async Task<List<GateDocumentSnapshot>> ReadDocumentsAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var list = new List<GateDocumentSnapshot>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT container_no, type, uploaded_at
            FROM public.inventory_documents
            WHERE client_id = @clientId AND site_id = @siteId
            ORDER BY uploaded_at DESC
            LIMIT 3000;");
        cmd.Parameters.AddWithValue("clientId", clientId);
        cmd.Parameters.AddWithValue("siteId", siteId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new GateDocumentSnapshot(r.GetString(0), r.GetString(1), r.GetFieldValue<DateTimeOffset>(2)));
        }
        return list;
    }

    private async Task<List<GateDeviceTelemetrySnapshot>> ReadDeviceTelemetryAsync(Guid clientId, Guid siteId, DateTimeOffset since, CancellationToken ct)
    {
        var list = new List<GateDeviceTelemetrySnapshot>();
        try
        {
            await using var cmd = _dataSource!.CreateCommand(@"
                SELECT device_id, location, total_cameras, cameras_on, cameras_off, cameras_json::text, timestamp, received_at, event_id
                FROM public.device
                WHERE client_id = @clientId AND site_id = @siteId AND received_at >= @since
                ORDER BY timestamp DESC, received_at DESC
                LIMIT 500;");
            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);
            cmd.Parameters.AddWithValue("since", since);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new GateDeviceTelemetrySnapshot(
                    r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4),
                    r.GetString(5), r.GetFieldValue<DateTimeOffset>(6), r.GetFieldValue<DateTimeOffset>(7),
                    r.IsDBNull(8) ? null : r.GetString(8)));
            }
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            _logger.LogDebug("public.device table not yet created in cfs_gate; skipping telemetry read.");
        }
        return list;
    }

    private async Task<List<string>> ReadRegisteredDevicesAsync(Guid clientId, Guid siteId, CancellationToken ct)
    {
        var list = new List<string>();
        await using var cmd = _dataSource!.CreateCommand(@"
            SELECT device_id FROM public.gate_devices
            WHERE client_id = @clientId AND site_id = @siteId AND is_active = true;");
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
