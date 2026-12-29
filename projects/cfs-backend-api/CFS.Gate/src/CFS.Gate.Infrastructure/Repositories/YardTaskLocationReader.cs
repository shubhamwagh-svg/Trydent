using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Common.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Gate.Infrastructure.Repositories;

public sealed class YardTaskLocationReader : IYardTaskLocationReader
{
    private readonly string? _connectionString;
    private readonly ILogger<YardTaskLocationReader> _logger;

    public YardTaskLocationReader(IConfiguration configuration, ILogger<YardTaskLocationReader> logger)
    {
        _logger = logger;
        _connectionString = YardOpsConnectionStringHelper.Resolve(configuration, logger);
    }

    public async Task<Dictionary<string, ContainerTaskLocationInfo>> GetLatestTaskLocationsAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string>? containerNumbers,
        CancellationToken ct)
    {
        var result = new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            return result;
        }

        var normalizedList = containerNumbers?
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim().ToUpperInvariant())
            .Distinct()
            .ToArray();

        var hasContainers = normalizedList != null && normalizedList.Length > 0;

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            var scopeClauses = new List<string> { "is_deleted = false" };
            if (clientId != Guid.Empty) scopeClauses.Add("client_id = @clientId");
            if (siteId != Guid.Empty) scopeClauses.Add("site_id = @siteId");
            if (hasContainers) scopeClauses.Add("UPPER(container_no) = ANY(@containerNos)");

            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 3;
            cmd.CommandText = $@"
                SELECT DISTINCT ON (UPPER(container_no))
                    id AS task_id,
                    UPPER(container_no) AS container_no,
                    destination,
                    source,
                    status,
                    type,
                    created_at
                FROM public.yard_tasks
                WHERE {string.Join(" AND ", scopeClauses)}
                ORDER BY UPPER(container_no), (CASE WHEN status = 'CANCELLED' THEN 1 ELSE 0 END), created_at DESC;";
            if (clientId != Guid.Empty) cmd.Parameters.AddWithValue("clientId", clientId);
            if (siteId != Guid.Empty) cmd.Parameters.AddWithValue("siteId", siteId);
            if (hasContainers) cmd.Parameters.AddWithValue("containerNos", normalizedList!);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var taskId = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
                var contNo = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                var dest = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
                var src = reader.IsDBNull(3) ? null : reader.GetString(3);
                var status = reader.IsDBNull(4) ? string.Empty : reader.GetString(4);
                var type = reader.IsDBNull(5) ? null : reader.GetString(5);
                var createdAt = reader.IsDBNull(6) ? DateTimeOffset.UtcNow : reader.GetFieldValue<DateTimeOffset>(6);

                if (!string.IsNullOrWhiteSpace(contNo))
                {
                    result[contNo] = new ContainerTaskLocationInfo(
                        taskId,
                        contNo,
                        dest,
                        src,
                        status,
                        type,
                        createdAt);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query YardOps tasks for container locations. Falling back to default inventory location.");
        }

        return result;
    }

    public async Task ReleasePlacementsOnGateOutAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> containerNumbers,
        DateTimeOffset releasedAt,
        string? eventId,
        CancellationToken ct,
        string? visitNumber = null)
    {
        var normVisit = string.IsNullOrWhiteSpace(visitNumber) ? null : visitNumber.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(_connectionString) || (containerNumbers.Count == 0 && normVisit is null))
        {
            return;
        }

        var normalizedList = containerNumbers
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim().ToUpperInvariant())
            .Where(c => !c.StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase))
            .Distinct()
            .ToArray();

        if (normalizedList.Length == 0 && normVisit is null)
        {
            return;
        }

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            if (normalizedList.Length > 0)
            {
                await using var tx = await conn.BeginTransactionAsync(ct);

                const string releaseCellsSql = @"
                    UPDATE public.placement_cells pc
                    SET released_at = COALESCE(pc.released_at, @releasedAt)
                    FROM public.container_placements cp
                    WHERE pc.placement_id = cp.id
                      AND pc.released_at IS NULL
                      AND cp.removed_at IS NULL
                      AND (cp.client_id = @clientId OR @clientId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND (cp.site_id = @siteId OR @siteId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND UPPER(cp.container_number) = ANY(@containerNos);";

                await using (var cmdCells = conn.CreateCommand())
                {
                    cmdCells.Transaction = tx;
                    cmdCells.CommandText = releaseCellsSql;
                    cmdCells.Parameters.AddWithValue("releasedAt", releasedAt);
                    cmdCells.Parameters.AddWithValue("clientId", clientId);
                    cmdCells.Parameters.AddWithValue("siteId", siteId);
                    cmdCells.Parameters.AddWithValue("containerNos", normalizedList);
                    await cmdCells.ExecuteNonQueryAsync(ct);
                }

                const string releasePlacementsSql = @"
                    UPDATE public.container_placements cp
                    SET removed_at = @releasedAt,
                        removed_by_event_id = COALESCE(cp.removed_by_event_id, @eventId)
                    WHERE cp.removed_at IS NULL
                      AND (cp.client_id = @clientId OR @clientId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND (cp.site_id = @siteId OR @siteId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND UPPER(cp.container_number) = ANY(@containerNos);";

                await using (var cmdPlacements = conn.CreateCommand())
                {
                    cmdPlacements.Transaction = tx;
                    cmdPlacements.CommandText = releasePlacementsSql;
                    cmdPlacements.Parameters.AddWithValue("releasedAt", releasedAt);
                    cmdPlacements.Parameters.AddWithValue("eventId", string.IsNullOrWhiteSpace(eventId) ? "GATE_OUT" : eventId);
                    cmdPlacements.Parameters.AddWithValue("clientId", clientId);
                    cmdPlacements.Parameters.AddWithValue("siteId", siteId);
                    cmdPlacements.Parameters.AddWithValue("containerNos", normalizedList);
                    await cmdPlacements.ExecuteNonQueryAsync(ct);
                }

                await tx.CommitAsync(ct);
            }

            try
            {
                const string markYardEventsGateOutSql = @"
                    UPDATE public.yard_events ye
                    SET is_gate_out = TRUE
                    WHERE ye.is_gate_out = FALSE
                      AND (ye.client_id = @clientId OR @clientId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND (ye.site_id = @siteId OR @siteId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND ye.event_timestamp <= @releasedAt
                      AND (
                          (COALESCE(array_length(@containerNos, 1), 0) > 0 AND UPPER(TRIM(ye.container_number)) = ANY(@containerNos))
                          OR (@visitNo IS NOT NULL AND UPPER(TRIM(ye.visit_id)) = @visitNo)
                      );";

                await using var cmdYardEvents = conn.CreateCommand();
                cmdYardEvents.CommandText = markYardEventsGateOutSql;
                cmdYardEvents.Parameters.AddWithValue("clientId", clientId);
                cmdYardEvents.Parameters.AddWithValue("siteId", siteId);
                cmdYardEvents.Parameters.AddWithValue("releasedAt", releasedAt);
                cmdYardEvents.Parameters.AddWithValue("containerNos", normalizedList);
                var visitParam = cmdYardEvents.Parameters.Add("visitNo", NpgsqlTypes.NpgsqlDbType.Text);
                visitParam.Value = (object?)normVisit ?? DBNull.Value;
                await cmdYardEvents.ExecuteNonQueryAsync(ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to update yard_events.is_gate_out on gate-out.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to release YardOps parking spot placements on gate-out.");
        }
    }

    public async Task ExecuteRenameWithCoordinatorAsync(
        Guid clientId,
        Guid siteId,
        string oldContainerNo,
        string newContainerNo,
        string actorName,
        string reason,
        Func<Task> commitGateTransactionAsync,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            await commitGateTransactionAsync();
            return;
        }

        var oldNorm = oldContainerNo.Trim().ToUpperInvariant();
        var newNorm = newContainerNo.Trim().ToUpperInvariant();

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var txYardOps = await conn.BeginTransactionAsync(ct);

        try
        {
            // Guard: ensure target container does not already occupy an active yard placement
            await using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.Transaction = txYardOps;
                checkCmd.CommandText = @"
                    SELECT COUNT(1)
                    FROM public.container_placements
                    WHERE removed_at IS NULL
                      AND (client_id = @clientId OR @clientId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND (site_id = @siteId OR @siteId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND UPPER(TRIM(container_number)) = @newNo;";
                checkCmd.Parameters.AddWithValue("clientId", clientId);
                checkCmd.Parameters.AddWithValue("siteId", siteId);
                checkCmd.Parameters.AddWithValue("newNo", newNorm);
                var countObj = await checkCmd.ExecuteScalarAsync(ct);
                if (Convert.ToInt64(countObj ?? 0) > 0)
                {
                    throw InventoryApiException.Conflict($"{newNorm} is already in inventory");
                }
            }

            // 1. Update yard_tasks (open and closed) and collect task ids for audit logging
            var updatedTaskIds = new List<string>();
            await using (var tasksCmd = conn.CreateCommand())
            {
                tasksCmd.Transaction = txYardOps;
                tasksCmd.CommandText = @"
                    UPDATE public.yard_tasks
                    SET container_no = @newNo,
                        updated_at = NOW()
                    WHERE (client_id = @clientId OR @clientId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND (site_id = @siteId OR @siteId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND UPPER(TRIM(container_no)) = @oldNo
                    RETURNING id;";
                tasksCmd.Parameters.AddWithValue("clientId", clientId);
                tasksCmd.Parameters.AddWithValue("siteId", siteId);
                tasksCmd.Parameters.AddWithValue("oldNo", oldNorm);
                tasksCmd.Parameters.AddWithValue("newNo", newNorm);

                await using var reader = await tasksCmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    if (!reader.IsDBNull(0))
                    {
                        updatedTaskIds.Add(reader.GetString(0));
                    }
                }
            }

            foreach (var taskId in updatedTaskIds)
            {
                await using var auditCmd = conn.CreateCommand();
                auditCmd.Transaction = txYardOps;
                auditCmd.CommandText = @"
                    INSERT INTO public.task_audit_logs
                        (id, client_id, site_id, task_id, entity, action, details, performed_by, performed_at)
                    VALUES
                        (@id, @clientId, @siteId, @taskId, 'task', 'CONTAINER_RENAMED', @details, @performedBy, NOW());";
                auditCmd.Parameters.AddWithValue("id", Guid.NewGuid());
                auditCmd.Parameters.AddWithValue("clientId", clientId);
                auditCmd.Parameters.AddWithValue("siteId", siteId);
                auditCmd.Parameters.AddWithValue("taskId", taskId);
                auditCmd.Parameters.AddWithValue("details", $"Container number changed from {oldNorm} to {newNorm}. Reason: {reason}");
                auditCmd.Parameters.AddWithValue("performedBy", string.IsNullOrWhiteSpace(actorName) ? "system" : actorName.Trim());
                await auditCmd.ExecuteNonQueryAsync(ct);
            }

            // 2. Update container_placements (active and historical)
            await using (var placementsCmd = conn.CreateCommand())
            {
                placementsCmd.Transaction = txYardOps;
                placementsCmd.CommandText = @"
                    UPDATE public.container_placements
                    SET container_number = @newNo
                    WHERE (client_id = @clientId OR @clientId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND (site_id = @siteId OR @siteId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND UPPER(TRIM(container_number)) = @oldNo;";
                placementsCmd.Parameters.AddWithValue("clientId", clientId);
                placementsCmd.Parameters.AddWithValue("siteId", siteId);
                placementsCmd.Parameters.AddWithValue("oldNo", oldNorm);
                placementsCmd.Parameters.AddWithValue("newNo", newNorm);
                await placementsCmd.ExecuteNonQueryAsync(ct);
            }

            // 3. Update yard_events
            await using (var eventsCmd = conn.CreateCommand())
            {
                eventsCmd.Transaction = txYardOps;
                eventsCmd.CommandText = @"
                    UPDATE public.yard_events
                    SET container_number = @newNo
                    WHERE (client_id = @clientId OR @clientId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND (site_id = @siteId OR @siteId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND UPPER(TRIM(container_number)) = @oldNo;";
                eventsCmd.Parameters.AddWithValue("clientId", clientId);
                eventsCmd.Parameters.AddWithValue("siteId", siteId);
                eventsCmd.Parameters.AddWithValue("oldNo", oldNorm);
                eventsCmd.Parameters.AddWithValue("newNo", newNorm);
                await eventsCmd.ExecuteNonQueryAsync(ct);
            }

            // 4. Update container_holds in YardOps (non-fatal if table does not exist)
            await using (var holdsCmd = conn.CreateCommand())
            {
                holdsCmd.Transaction = txYardOps;
                holdsCmd.CommandText = @"
                    UPDATE public.container_holds
                    SET container_no = @newNo
                    WHERE (client_id = @clientId OR @clientId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND (site_id = @siteId OR @siteId = '00000000-0000-0000-0000-000000000000'::uuid)
                      AND UPPER(TRIM(container_no)) = @oldNo;";
                holdsCmd.Parameters.AddWithValue("clientId", clientId);
                holdsCmd.Parameters.AddWithValue("siteId", siteId);
                holdsCmd.Parameters.AddWithValue("oldNo", oldNorm);
                holdsCmd.Parameters.AddWithValue("newNo", newNorm);
                await holdsCmd.ExecuteNonQueryAsync(ct);
            }

            await commitGateTransactionAsync();
            await txYardOps.CommitAsync(ct);
        }
        catch
        {
            try
            {
                await txYardOps.RollbackAsync(CancellationToken.None);
            }
            catch
            {
                // Ignore rollback cleanup failure so original exception surfaces.
            }
            throw;
        }
    }

    public async Task<Dictionary<string, string>> GetBlockZonesAsync(Guid siteId, CancellationToken ct)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            return map;
        }

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 3;
            cmd.CommandText = @"
                SELECT zone_name, blocks
                FROM public.zones
                WHERE status = 'Active'
                  AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR site_id = @siteId);";
            cmd.Parameters.AddWithValue("siteId", siteId);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var zoneName = reader.IsDBNull(0) ? null : reader.GetString(0)?.Trim();
                if (string.IsNullOrWhiteSpace(zoneName) || reader.IsDBNull(1)) continue;
                var blocks = reader.GetFieldValue<string[]>(1);
                foreach (var block in blocks)
                {
                    if (!string.IsNullOrWhiteSpace(block) && !map.ContainsKey(block.Trim()))
                    {
                        map[block.Trim().ToUpperInvariant()] = zoneName;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to read block zones from YardOps database.");
        }

        return map;
    }

    public async Task<Dictionary<string, ContainerTaskLocationInfo>> GetUpdatedTaskLocationsAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset updatedSinceUtc,
        CancellationToken ct)
    {
        var result = new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            return result;
        }

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 3;
            cmd.CommandText = @"
                SELECT DISTINCT ON (UPPER(container_no))
                    id AS task_id,
                    UPPER(container_no) AS container_no,
                    destination,
                    source,
                    status,
                    type,
                    created_at
                FROM public.yard_tasks
                WHERE is_deleted = false
                  AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR client_id = @clientId)
                  AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR site_id = @siteId)
                  AND updated_at >= @sinceUtc
                ORDER BY UPPER(container_no), (CASE WHEN status = 'CANCELLED' THEN 1 ELSE 0 END), created_at DESC;";
            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);
            cmd.Parameters.AddWithValue("sinceUtc", updatedSinceUtc);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var taskId = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
                var contNo = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                var dest = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
                var src = reader.IsDBNull(3) ? null : reader.GetString(3);
                var status = reader.IsDBNull(4) ? string.Empty : reader.GetString(4);
                var type = reader.IsDBNull(5) ? null : reader.GetString(5);
                var createdAt = reader.IsDBNull(6) ? DateTimeOffset.UtcNow : reader.GetFieldValue<DateTimeOffset>(6);

                if (!string.IsNullOrWhiteSpace(contNo))
                {
                    result[contNo] = new ContainerTaskLocationInfo(taskId, contNo, dest, src, status, type, createdAt);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query updated YardOps task locations.");
        }

        return result;
    }

    public async Task<IReadOnlyList<YardDropEventHistoryInfo>> GetYardDropEventsHistoryAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string>? containerNumbers,
        CancellationToken ct)
    {
        var result = new List<YardDropEventHistoryInfo>();
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            return result;
        }

        var normalizedList = containerNumbers?
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim().ToUpperInvariant())
            .Distinct()
            .ToArray();

        var hasContainers = normalizedList is { Length: > 0 };

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            var where = new List<string>
            {
                "e.event_status = 2",
                "UPPER(COALESCE(e.event_type, '')) <> 'GATE_OUT'",
                "e.container_number IS NOT NULL",
                "BTRIM(e.container_number) <> ''"
            };
            if (clientId != Guid.Empty) where.Add("e.client_id = @clientId");
            if (siteId != Guid.Empty) where.Add("e.site_id = @siteId");
            if (hasContainers) where.Add("UPPER(BTRIM(e.container_number)) = ANY(@containerNos)");

            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 5;
            cmd.CommandText = $@"
                SELECT
                    UPPER(BTRIM(e.container_number)) AS container_no,
                    e.event_timestamp,
                    t.source,
                    COALESCE(NULLIF(BTRIM(e.parking_spot_name), ''), NULLIF(BTRIM(t.destination), ''), 'UNKNOWN') AS to_slot,
                    COALESCE(NULLIF(BTRIM(t.operator_name), ''), NULLIF(BTRIM(e.completed_by), ''), NULLIF(BTRIM(e.created_by), ''), NULLIF(BTRIM(e.device_id), ''), 'Stacker Operator') AS actor,
                    e.task_id
                FROM public.yard_events e
                LEFT JOIN public.yard_tasks t ON t.id = e.task_id AND t.is_deleted = FALSE
                WHERE {string.Join(" AND ", where)}
                ORDER BY e.event_timestamp DESC
                LIMIT 10000;";

            if (clientId != Guid.Empty) cmd.Parameters.AddWithValue("clientId", clientId);
            if (siteId != Guid.Empty) cmd.Parameters.AddWithValue("siteId", siteId);
            if (hasContainers) cmd.Parameters.AddWithValue("containerNos", normalizedList!);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var containerNo = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
                if (string.IsNullOrWhiteSpace(containerNo)) continue;

                var at = reader.GetFieldValue<DateTimeOffset>(1);
                var fromSlot = reader.IsDBNull(2) ? null : reader.GetString(2);
                var toSlot = reader.IsDBNull(3) ? "UNKNOWN" : reader.GetString(3);
                var by = reader.IsDBNull(4) ? "Stacker Operator" : reader.GetString(4);
                var taskId = reader.IsDBNull(5) ? null : reader.GetString(5);

                result.Add(new YardDropEventHistoryInfo(containerNo, at, fromSlot, toSlot, by, taskId));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query YardOps drop event history.");
        }

        return result;
    }
}
