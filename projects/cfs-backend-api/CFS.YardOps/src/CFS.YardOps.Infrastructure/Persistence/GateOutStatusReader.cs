using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.YardOps.Infrastructure.Persistence;

public sealed class GateOutStatusReader : IGateOutStatusReader, IAsyncDisposable, IDisposable
{
    private readonly NpgsqlDataSource? _dataSource;
    private readonly ILogger<GateOutStatusReader> _logger;

    public GateOutStatusReader(IConfiguration configuration, ILogger<GateOutStatusReader> logger)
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

    public async Task<GateOutStatusResult> GetGateOutStatusAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> containerNumbers,
        IReadOnlyCollection<string> visitIds,
        CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            return GateOutStatusResult.Empty;
        }

        var normContainers = containerNumbers
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(NormalizeContainerNo)
            .Where(x => x.Length > 0 && !x.StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var normVisits = visitIds
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .Where(x => !x.StartsWith("UNKNOWN", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (normContainers.Length == 0 && normVisits.Length == 0)
        {
            return GateOutStatusResult.Empty;
        }

        var departedVisits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var latestGateOutByContainer = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

        try
        {
            await using var conn = await _dataSource.OpenConnectionAsync(ct);

            if (normVisits.Length > 0)
            {
                await using var visitCmd = conn.CreateCommand();
                visitCmd.CommandTimeout = 3;
                visitCmd.CommandText = @"
                    SELECT DISTINCT UPPER(TRIM(v.visit_number))
                    FROM public.visits v
                    WHERE (v.departed_at IS NOT NULL
                           OR EXISTS (
                               SELECT 1
                               FROM public.gate_events ge
                               WHERE ge.visit_id = v.id
                                 AND ge.event_type = 'GATE_OUT'))
                      AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR v.client_id = @clientId)
                      AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR v.site_id = @siteId)
                      AND v.visit_number IS NOT NULL
                      AND UPPER(TRIM(v.visit_number)) = ANY(@visitIds);";

                visitCmd.Parameters.AddWithValue("clientId", clientId);
                visitCmd.Parameters.AddWithValue("siteId", siteId);
                visitCmd.Parameters.AddWithValue("visitIds", normVisits);

                await using var reader = await visitCmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    if (!reader.IsDBNull(0))
                    {
                        var visitNo = reader.GetString(0).Trim();
                        if (!string.IsNullOrWhiteSpace(visitNo))
                        {
                            departedVisits.Add(visitNo);
                        }
                    }
                }
            }

            if (normContainers.Length > 0)
            {
                await using var containerCmd = conn.CreateCommand();
                containerCmd.CommandTimeout = 3;
                containerCmd.CommandText = @"
                    SELECT container_number, MAX(gate_out_at) AS latest_gate_out_at
                    FROM (
                        SELECT REGEXP_REPLACE(UPPER(TRIM(v.container_number)), '\s+', '', 'g') AS container_number, v.departed_at AS gate_out_at
                        FROM public.visits v
                        WHERE v.departed_at IS NOT NULL
                          AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR v.client_id = @clientId)
                          AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR v.site_id = @siteId)
                          AND v.container_number IS NOT NULL
                          AND REGEXP_REPLACE(UPPER(TRIM(v.container_number)), '\s+', '', 'g') = ANY(@containerNos)
                        UNION ALL
                        SELECT REGEXP_REPLACE(UPPER(TRIM(vc.container_number)), '\s+', '', 'g') AS container_number, v.departed_at AS gate_out_at
                        FROM public.visit_containers vc
                        INNER JOIN public.visits v ON v.id = vc.visit_id
                        WHERE v.departed_at IS NOT NULL
                          AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR v.client_id = @clientId)
                          AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR v.site_id = @siteId)
                          AND vc.container_number IS NOT NULL
                          AND REGEXP_REPLACE(UPPER(TRIM(vc.container_number)), '\s+', '', 'g') = ANY(@containerNos)
                        UNION ALL
                        SELECT REGEXP_REPLACE(UPPER(TRIM(ge.detected_container_number)), '\s+', '', 'g') AS container_number, ge.captured_at AS gate_out_at
                        FROM public.gate_events ge
                        WHERE ge.event_type = 'GATE_OUT'
                          AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR ge.client_id = @clientId)
                          AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR ge.site_id = @siteId)
                          AND ge.detected_container_number IS NOT NULL
                          AND REGEXP_REPLACE(UPPER(TRIM(ge.detected_container_number)), '\s+', '', 'g') = ANY(@containerNos)
                        UNION ALL
                        SELECT REGEXP_REPLACE(UPPER(TRIM(gec.detected_container_number)), '\s+', '', 'g') AS container_number, ge.captured_at AS gate_out_at
                        FROM public.gate_event_containers gec
                        INNER JOIN public.gate_events ge ON ge.id = gec.gate_event_id
                        WHERE ge.event_type = 'GATE_OUT'
                          AND (@clientId = '00000000-0000-0000-0000-000000000000'::uuid OR ge.client_id = @clientId)
                          AND (@siteId = '00000000-0000-0000-0000-000000000000'::uuid OR ge.site_id = @siteId)
                          AND gec.detected_container_number IS NOT NULL
                          AND REGEXP_REPLACE(UPPER(TRIM(gec.detected_container_number)), '\s+', '', 'g') = ANY(@containerNos)
                    ) gate_outs
                    GROUP BY container_number;";

                containerCmd.Parameters.AddWithValue("clientId", clientId);
                containerCmd.Parameters.AddWithValue("siteId", siteId);
                containerCmd.Parameters.AddWithValue("containerNos", normContainers);

                await using var reader = await containerCmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    if (!reader.IsDBNull(0) && !reader.IsDBNull(1))
                    {
                        var containerNo = reader.GetString(0).Trim();
                        var gateOutAt = reader.GetFieldValue<DateTimeOffset>(1);
                        if (!string.IsNullOrWhiteSpace(containerNo))
                        {
                            latestGateOutByContainer[containerNo] = gateOutAt;
                        }
                    }
                }
            }

            return new GateOutStatusResult(departedVisits, latestGateOutByContainer);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to read Gate-Out status from CFS.Gate for client {ClientId}, site {SiteId}; treating remaining candidates as not gated out.",
                clientId, siteId);
            return GateOutStatusResult.Empty;
        }
    }

    private static string NormalizeContainerNo(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : string.Concat(value.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

    public void Dispose() => _dataSource?.Dispose();

    public ValueTask DisposeAsync() => _dataSource?.DisposeAsync() ?? ValueTask.CompletedTask;
}
