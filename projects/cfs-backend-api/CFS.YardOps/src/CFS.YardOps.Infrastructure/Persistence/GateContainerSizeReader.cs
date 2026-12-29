using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.YardOps.Infrastructure.Persistence;

public sealed class GateContainerSizeReader : IGateContainerSizeReader, IAsyncDisposable, IDisposable
{
    private readonly NpgsqlDataSource? _dataSource;
    private readonly ILogger<GateContainerSizeReader> _logger;

    public GateContainerSizeReader(IConfiguration configuration, ILogger<GateContainerSizeReader> logger)
    {
        _logger = logger;

        var gateConnectionString = configuration.GetConnectionString("Gate")
            ?? configuration["ConnectionStrings:Gate"]
            ?? configuration["ConnectionStrings__Gate"];

        if (string.IsNullOrWhiteSpace(gateConnectionString))
        {
            var yardOpsConnectionString = configuration.GetConnectionString("YardOps")
                ?? configuration["ConnectionStrings:YardOps"]
                ?? configuration["ConnectionStrings__YardOps"];

            if (!string.IsNullOrWhiteSpace(yardOpsConnectionString))
            {
                try
                {
                    var derived = new NpgsqlConnectionStringBuilder(yardOpsConnectionString)
                    {
                        Database = "cfs_gate"
                    };
                    gateConnectionString = derived.ConnectionString;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to derive Gate connection string from ConnectionStrings:YardOps.");
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(gateConnectionString))
        {
            var csb = new NpgsqlConnectionStringBuilder(gateConnectionString)
            {
                Timeout = 3,
                CommandTimeout = 3
            };
            _dataSource = NpgsqlDataSource.Create(csb.ConnectionString);
        }
    }

    public async Task<GateContainerSizeResult?> GetAuthoritativeSizeAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        CancellationToken ct = default)
    {
        if (_dataSource is null || string.IsNullOrWhiteSpace(containerNumber))
        {
            return null;
        }

        var normContainer = containerNumber.Trim().ToUpperInvariant();

        try
        {
            await using var conn = await _dataSource.OpenConnectionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 3;
            cmd.CommandText = @"
                SELECT raw_size, source
                FROM (
                    (SELECT container_size AS raw_size, 'GATE_PASS' AS source, 1 AS priority, COALESCE(updated_at, created_at) AS ts
                     FROM public.gate_passes
                     WHERE UPPER(TRIM(container_number)) = @containerNo
                       AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR client_id = @clientId)
                       AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR site_id = @siteId)
                       AND COALESCE(is_deleted, false) = false
                       AND UPPER(COALESCE(status, '')) <> 'GATEPASS_CANCELLED'
                       AND container_size IS NOT NULL
                       AND TRIM(container_size) <> ''
                     ORDER BY updated_at DESC, created_at DESC
                     LIMIT 1)
                    UNION ALL
                    (SELECT container_size AS raw_size, 'VISIT_CONTAINER' AS source, 2 AS priority, created_at AS ts
                     FROM public.visit_containers
                     WHERE UPPER(TRIM(container_number)) = @containerNo
                       AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR client_id = @clientId)
                       AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR site_id = @siteId)
                       AND container_size IS NOT NULL
                       AND TRIM(container_size) <> ''
                     ORDER BY created_at DESC
                     LIMIT 1)
                    UNION ALL
                    (SELECT container_size AS raw_size, 'VISIT' AS source, 3 AS priority, COALESCE(updated_at, created_at) AS ts
                     FROM public.visits
                     WHERE UPPER(TRIM(container_number)) = @containerNo
                       AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR client_id = @clientId)
                       AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR site_id = @siteId)
                       AND container_size IS NOT NULL
                       AND TRIM(container_size) <> ''
                     ORDER BY updated_at DESC, created_at DESC
                     LIMIT 1)
                ) src
                ORDER BY priority ASC, ts DESC
                LIMIT 1;";

            cmd.Parameters.AddWithValue("containerNo", normContainer);
            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                return null;
            }

            var rawSize = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
            var source = reader.IsDBNull(1) ? "GATE" : reader.GetString(1);
            return string.IsNullOrWhiteSpace(rawSize)
                ? null
                : new GateContainerSizeResult(rawSize.Trim(), source);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Gate container size lookup failed for container {Container}; continuing with YardOps fallback.",
                normContainer);
            return null;
        }
    }

    public ValueTask DisposeAsync()
        => _dataSource is not null ? _dataSource.DisposeAsync() : ValueTask.CompletedTask;

    public void Dispose()
        => _dataSource?.Dispose();
}
