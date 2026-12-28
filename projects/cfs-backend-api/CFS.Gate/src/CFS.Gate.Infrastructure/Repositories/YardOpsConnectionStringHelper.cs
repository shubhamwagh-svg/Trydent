using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Gate.Infrastructure.Repositories;

internal static class YardOpsConnectionStringHelper
{
    public static string? Resolve(IConfiguration configuration, ILogger logger)
    {
        var explicitYardOps = configuration.GetConnectionString("YardOps")
            ?? configuration["ConnectionStrings:YardOps"]
            ?? configuration["ConnectionStrings__YardOps"];

        if (!string.IsNullOrWhiteSpace(explicitYardOps))
        {
            return explicitYardOps;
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
                Database = "cfs_yardops"
            };
            return builder.ConnectionString;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to derive YardOps connection string from Postgres connection string.");
            return null;
        }
    }
}
