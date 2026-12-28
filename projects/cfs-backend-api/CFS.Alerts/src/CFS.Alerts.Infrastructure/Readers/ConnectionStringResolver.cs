using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Alerts.Infrastructure.Readers;

internal static class ConnectionStringResolver
{
    public static NpgsqlDataSource? CreateOptionalDataSource(
        IConfiguration configuration,
        string connectionName,
        string fallbackDatabaseName,
        ILogger logger)
    {
        var cs = configuration.GetConnectionString(connectionName)
            ?? configuration[$"ConnectionStrings:{connectionName}"]
            ?? configuration[$"ConnectionStrings__{connectionName}"];

        if (string.IsNullOrWhiteSpace(cs))
        {
            var alertsCs = configuration.GetConnectionString("Alerts")
                ?? configuration["ConnectionStrings:Alerts"]
                ?? configuration["ConnectionStrings__Alerts"];

            if (!string.IsNullOrWhiteSpace(alertsCs))
            {
                try
                {
                    var derived = new NpgsqlConnectionStringBuilder(alertsCs)
                    {
                        Database = fallbackDatabaseName
                    };
                    cs = derived.ConnectionString;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Could not derive {ConnectionName} connection string from ConnectionStrings:Alerts.", connectionName);
                }
            }
        }

        if (string.IsNullOrWhiteSpace(cs))
        {
            return null;
        }

        try
        {
            var csb = new NpgsqlConnectionStringBuilder(cs)
            {
                Timeout = 4,
                CommandTimeout = 8
            };
            return NpgsqlDataSource.Create(csb.ConnectionString);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Invalid PostgreSQL connection string for {ConnectionName}.", connectionName);
            return null;
        }
    }
}
