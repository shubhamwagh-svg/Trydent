using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.YardOps.Infrastructure.Persistence;

public sealed class GateArrivalReader : IGateArrivalReader, IAsyncDisposable, IDisposable
{
    private readonly NpgsqlDataSource? _dataSource;
    private readonly ILogger<GateArrivalReader> _logger;

    public GateArrivalReader(IConfiguration configuration, ILogger<GateArrivalReader> logger)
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

    public async Task<DateTimeOffset?> GetLatestArrivalAsync(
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
        if (normContainer.StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            await using var conn = await _dataSource.OpenConnectionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 3;
            cmd.CommandText = @"
                SELECT MAX(arrived_at)
                FROM (
                    SELECT ge.captured_at AS arrived_at
                    FROM public.gate_events ge
                    WHERE ge.event_type = 'GATE_IN'
                      AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR ge.client_id = @clientId)
                      AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR ge.site_id = @siteId)
                      AND ge.detected_container_number IS NOT NULL
                      AND UPPER(TRIM(ge.detected_container_number)) = @containerNo
                    UNION ALL
                    SELECT ge.captured_at AS arrived_at
                    FROM public.gate_event_containers gec
                    INNER JOIN public.gate_events ge ON ge.id = gec.gate_event_id
                    WHERE ge.event_type = 'GATE_IN'
                      AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR ge.client_id = @clientId)
                      AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR ge.site_id = @siteId)
                      AND gec.detected_container_number IS NOT NULL
                      AND UPPER(TRIM(gec.detected_container_number)) = @containerNo
                    UNION ALL
                    SELECT v.arrived_at AS arrived_at
                    FROM public.visits v
                    WHERE v.arrived_at IS NOT NULL
                      AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR v.client_id = @clientId)
                      AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR v.site_id = @siteId)
                      AND UPPER(COALESCE(v.review_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
                      AND UPPER(COALESCE(v.docs_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
                      AND v.container_number IS NOT NULL
                      AND UPPER(TRIM(v.container_number)) = @containerNo
                    UNION ALL
                    SELECT v.arrived_at AS arrived_at
                    FROM public.visit_containers vc
                    INNER JOIN public.visits v ON v.id = vc.visit_id
                    WHERE v.arrived_at IS NOT NULL
                      AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR v.client_id = @clientId)
                      AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR v.site_id = @siteId)
                      AND UPPER(COALESCE(v.review_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
                      AND UPPER(COALESCE(v.docs_status, '')) NOT IN ('CANCELLED', 'CANCELED', 'REJECTED')
                      AND vc.container_number IS NOT NULL
                      AND UPPER(TRIM(vc.container_number)) = @containerNo
                    UNION ALL
                    SELECT ic.gate_in_at AS arrived_at
                    FROM public.inventory_containers ic
                    WHERE ic.gate_in_at IS NOT NULL
                      AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR ic.client_id = @clientId)
                      AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR ic.site_id = @siteId)
                      AND ic.container_no IS NOT NULL
                      AND UPPER(TRIM(ic.container_no)) = @containerNo
                ) arrivals;";

            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);
            cmd.Parameters.AddWithValue("containerNo", normContainer);

            var result = await cmd.ExecuteScalarAsync(ct);
            if (result is null || result is DBNull)
            {
                return null;
            }

            return result switch
            {
                DateTimeOffset dto => dto,
                DateTime dt => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)),
                _ => null
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to read latest Gate-In arrival from CFS.Gate for client {ClientId}, site {SiteId}, container {ContainerNo}; falling back to last 5 drop events.",
                clientId, siteId, normContainer);
            return null;
        }
    }

    public void Dispose() => _dataSource?.Dispose();

    public ValueTask DisposeAsync() => _dataSource?.DisposeAsync() ?? ValueTask.CompletedTask;
}
