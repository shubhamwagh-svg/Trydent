using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.YardOps.Infrastructure.Tasks;

public sealed class AlertsDbOperatorAlertCountReader(
    IConfiguration configuration,
    ILogger<AlertsDbOperatorAlertCountReader> logger) : IOperatorAlertCountReader
{
    private readonly string? _connectionString = ResolveConnectionString(configuration, logger);

    public async Task<int> GetOpenOperatorAlertCountAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> operatorAliases,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_connectionString) || operatorAliases.Count == 0)
        {
            return 0;
        }

        var normAliases = operatorAliases
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .Distinct()
            .ToArray();

        if (normAliases.Length == 0)
        {
            return 0;
        }

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 2;
            cmd.CommandText = @"
                SELECT COUNT(*)::int
                FROM public.alerts
                WHERE client_id = @clientId
                  AND site_id = @siteId
                  AND UPPER(module) = 'OPERATOR'
                  AND UPPER(status) = 'OPEN'
                  AND (
                      (operator_id IS NOT NULL AND UPPER(operator_id) = ANY(@aliases))
                      OR (assigned_to IS NOT NULL AND UPPER(assigned_to) = ANY(@aliases))
                  );";
            cmd.Parameters.AddWithValue("clientId", clientId);
            cmd.Parameters.AddWithValue("siteId", siteId);
            cmd.Parameters.AddWithValue("aliases", normAliases);

            return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not query CFS.Alerts open operator alert count.");
            return 0;
        }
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

        var yardOpsCs = configuration.GetConnectionString("YardOps")
            ?? configuration["ConnectionStrings:YardOps"]
            ?? configuration["ConnectionStrings__YardOps"];

        if (string.IsNullOrWhiteSpace(yardOpsCs))
        {
            return null;
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(yardOpsCs)
            {
                Database = "cfs_alerts"
            };
            return builder.ConnectionString;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to derive Alerts connection string from YardOps connection string.");
            return null;
        }
    }
}
