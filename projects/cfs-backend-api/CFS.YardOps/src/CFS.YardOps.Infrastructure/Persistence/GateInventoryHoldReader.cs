using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.YardOps.Infrastructure.Persistence;

public sealed class GateInventoryHoldReader : IGateInventoryHoldReader, IAsyncDisposable, IDisposable
{
    private readonly NpgsqlDataSource? _dataSource;
    private readonly ILogger<GateInventoryHoldReader> _logger;

    public GateInventoryHoldReader(IConfiguration configuration, ILogger<GateInventoryHoldReader> logger)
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

    public async Task<GateActiveHoldInfo?> GetFirstActiveHoldAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct = default)
    {
        if (_dataSource is null || string.IsNullOrWhiteSpace(containerNo))
        {
            return null;
        }

        var normalized = new string(containerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        if (string.IsNullOrEmpty(normalized))
        {
            return null;
        }

        try
        {
            await using var cmd = _dataSource.CreateCommand(@"
                SELECT type, ref
                FROM public.inventory_holds
                WHERE client_id = @clientId
                  AND site_id = @siteId
                  AND UPPER(REGEXP_REPLACE(container_no, '[^A-Za-z0-9]', '', 'g')) = @containerNo
                  AND status = 'Active'
                ORDER BY created_at DESC
                LIMIT 1;");
            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);
            cmd.Parameters.AddWithValue("containerNo", normalized);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
            {
                var type = reader.IsDBNull(0) ? "Customs Hold" : reader.GetString(0);
                var holdRef = reader.IsDBNull(1) ? "-" : reader.GetString(1);
                return new GateActiveHoldInfo(type, holdRef);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query active Gate inventory hold for container {ContainerNo}.", normalized);
        }

        return null;
    }

    public ValueTask DisposeAsync() => _dataSource is not null ? _dataSource.DisposeAsync() : ValueTask.CompletedTask;
    public void Dispose() => _dataSource?.Dispose();
}
