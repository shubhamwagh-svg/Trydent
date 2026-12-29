using System.Collections.Concurrent;
using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.YardOps.Infrastructure.Tasks;

public sealed class AdminDbUserAliasReader(
    IConfiguration configuration,
    ILogger<AdminDbUserAliasReader> logger) : IAdminUserAliasReader
{
    private readonly string? _connectionString = ResolveConnectionString(configuration, logger);
    private readonly ConcurrentDictionary<string, (DateTimeOffset ExpiresAt, IReadOnlyList<string> Aliases)> _cache =
        new(StringComparer.OrdinalIgnoreCase);

    public async Task<IReadOnlyList<string>> GetUserAliasesAsync(
        Guid userId,
        IReadOnlyCollection<string> knownAliases,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            return [];
        }

        var normAliases = knownAliases
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .Distinct()
            .ToArray();

        if (userId == Guid.Empty && normAliases.Length == 0)
        {
            return [];
        }

        var cacheKey = $"{userId:D}|{string.Join(',', normAliases.OrderBy(x => x, StringComparer.Ordinal))}";
        var now = DateTimeOffset.UtcNow;
        if (_cache.TryGetValue(cacheKey, out var cached) && cached.ExpiresAt > now)
        {
            return cached.Aliases;
        }

        var results = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);

            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = 2;
            cmd.CommandText = @"
                SELECT ""Id""::text, ""UserName"", ""FirstName"", ""LastName"", ""Email""
                FROM public.""Users""
                WHERE ""IsActive"" = true
                  AND (
                      (@userId <> '00000000-0000-0000-0000-000000000000'::uuid AND ""Id"" = @userId)
                      OR (""Email"" IS NOT NULL AND UPPER(BTRIM(""Email"")) = ANY(@aliases))
                      OR (""UserName"" IS NOT NULL AND UPPER(BTRIM(""UserName"")) = ANY(@aliases))
                  )
                LIMIT 5;";
            cmd.Parameters.AddWithValue("userId", userId);
            cmd.Parameters.AddWithValue("aliases", normAliases);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                if (!r.IsDBNull(0)) results.Add(r.GetString(0).Trim());
                if (!r.IsDBNull(1)) results.Add(r.GetString(1).Trim());
                var first = r.IsDBNull(2) ? null : r.GetString(2).Trim();
                var last = r.IsDBNull(3) ? null : r.GetString(3).Trim();
                var full = string.Join(" ", new[] { first, last }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim();
                if (!string.IsNullOrWhiteSpace(full))
                {
                    results.Add(full);
                }
                if (!r.IsDBNull(4)) results.Add(r.GetString(4).Trim());
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not query CFS.Admin user aliases.");
            return [];
        }

        var list = results.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        _cache[cacheKey] = (now.AddSeconds(30), list);
        return list;
    }

    private static string? ResolveConnectionString(IConfiguration configuration, ILogger logger)
    {
        var explicitAdmin = configuration.GetConnectionString("Admin")
            ?? configuration["ConnectionStrings:Admin"]
            ?? configuration["ConnectionStrings__Admin"];

        if (!string.IsNullOrWhiteSpace(explicitAdmin))
        {
            return explicitAdmin;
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
                Database = "cfs_admin"
            };
            return builder.ConnectionString;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to derive Admin connection string from YardOps connection string.");
            return null;
        }
    }
}
