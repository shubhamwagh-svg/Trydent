using System.Globalization;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Inventory.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Gate.Infrastructure.Repositories;

public sealed class AlertsServiceAlertReader : ICrossServiceAlertReader
{
    private readonly string? _connectionString;
    private readonly ILogger<AlertsServiceAlertReader> _logger;

    public AlertsServiceAlertReader(IConfiguration configuration, ILogger<AlertsServiceAlertReader> logger)
    {
        _logger = logger;
        _connectionString = ResolveConnectionString(configuration, logger);
    }

    public async Task<IReadOnlyList<ContainerAlertDto>> GetContainerAlertsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_connectionString) || string.IsNullOrWhiteSpace(containerNo))
        {
            return Array.Empty<ContainerAlertDto>();
        }

        var cleanNo = new string(containerNo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        if (string.IsNullOrEmpty(cleanNo))
        {
            return Array.Empty<ContainerAlertDto>();
        }

        var results = new List<ContainerAlertDto>();
        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 3;
            cmd.CommandText = @"
                SELECT
                    COALESCE(NULLIF(BTRIM(alert_number), ''), id::text) AS alert_id,
                    COALESCE(occurred_at, raised_at) AS at_ts,
                    level,
                    code,
                    COALESCE(NULLIF(BTRIM(title), ''), NULLIF(BTRIM(description), ''), code) AS alert_text,
                    status
                FROM public.alerts
                WHERE client_id = @clientId
                  AND site_id = @siteId
                  AND container_no IS NOT NULL
                  AND UPPER(REGEXP_REPLACE(container_no, '[^A-Za-z0-9]', '', 'g')) = @cleanNo
                ORDER BY COALESCE(occurred_at, raised_at) DESC
                LIMIT 100;";

            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);
            cmd.Parameters.AddWithValue("cleanNo", cleanNo);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var alertId = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
                var at = reader.IsDBNull(1) ? DateTimeOffset.UtcNow : reader.GetFieldValue<DateTimeOffset>(1);
                var level = reader.IsDBNull(2) ? "Medium" : FormatLabel(reader.GetString(2));
                var type = reader.IsDBNull(3) ? "ALERT" : reader.GetString(3);
                var text = reader.IsDBNull(4) ? type : reader.GetString(4);
                var status = reader.IsDBNull(5) ? "Open" : FormatLabel(reader.GetString(5));

                results.Add(new ContainerAlertDto(alertId, at, level, type, text, status));
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query Alerts service database for container {ContainerNo}.", cleanNo);
        }

        return results;
    }

    public async Task<int> GetActiveAlertCountAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? windowStart,
        DateTimeOffset? windowEnd,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            return 0;
        }

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            var hasStart = windowStart.HasValue;
            var startVal = (windowStart ?? DateTimeOffset.UtcNow).ToUniversalTime();
            var hasEnd = windowEnd.HasValue;
            var endVal = (windowEnd ?? DateTimeOffset.UtcNow).ToUniversalTime();

            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 3;
            cmd.CommandText = @"
                SELECT COUNT(*)::int
                FROM public.alerts
                WHERE client_id = @clientId
                  AND site_id = @siteId
                  AND UPPER(COALESCE(status, 'OPEN')) <> 'RESOLVED'
                  AND (@hasStart = FALSE OR raised_at >= @startVal)
                  AND (@hasEnd = FALSE OR raised_at <= @endVal);";

            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);
            cmd.Parameters.AddWithValue("hasStart", hasStart);
            cmd.Parameters.AddWithValue("startVal", startVal);
            cmd.Parameters.AddWithValue("hasEnd", hasEnd);
            cmd.Parameters.AddWithValue("endVal", endVal);

            var scalar = await cmd.ExecuteScalarAsync(ct);
            return scalar is int count ? count : Convert.ToInt32(scalar ?? 0, CultureInfo.InvariantCulture);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query active alert count from Alerts service database for site {SiteId}.", siteId);
            return 0;
        }
    }

    private static string FormatLabel(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var clean = raw.Trim().Replace('_', ' ').ToLowerInvariant();
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(clean);
    }

    private static string? ResolveConnectionString(IConfiguration configuration, ILogger logger)
    {
        var explicitAlerts = configuration.GetConnectionString("Alerts")
            ?? configuration["ConnectionStrings:Alerts"]
            ?? configuration["ConnectionStrings__Alerts"];

        if (!string.IsNullOrWhiteSpace(explicitAlerts))
        {
            return explicitAlerts;
        }

        var basePostgres = configuration.GetConnectionString("Postgres")
            ?? configuration["ConnectionStrings:Postgres"]
            ?? configuration["ConnectionStrings__Postgres"];

        if (string.IsNullOrWhiteSpace(basePostgres))
        {
            return null;
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(basePostgres)
            {
                Database = "cfs_alerts"
            };
            return builder.ConnectionString;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to derive Alerts connection string from Postgres connection string.");
            return null;
        }
    }
}
