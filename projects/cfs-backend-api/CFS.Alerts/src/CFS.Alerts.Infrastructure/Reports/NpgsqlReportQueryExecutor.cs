using System.Data;
using System.Globalization;
using System.Text;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.Reports;
using CFS.Alerts.Infrastructure.Readers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.Alerts.Infrastructure.Reports;

/// <summary>
/// Parameterized cross-database query executor backing Custom Report preview, grouping, and full export.
/// </summary>
public sealed class NpgsqlReportQueryExecutor : IReportQueryExecutor, IAsyncDisposable, IDisposable
{
    private readonly Dictionary<string, NpgsqlDataSource?> _sources;
    private readonly ILogger<NpgsqlReportQueryExecutor> _logger;

    public NpgsqlReportQueryExecutor(IConfiguration configuration, ILogger<NpgsqlReportQueryExecutor> logger)
    {
        _logger = logger;
        _sources = new Dictionary<string, NpgsqlDataSource?>(StringComparer.OrdinalIgnoreCase)
        {
            [ReportCatalog.DbGate] = CreateDataSource(configuration, ReportCatalog.DbGate, "cfs_gate", logger),
            [ReportCatalog.DbYardOps] = CreateDataSource(configuration, ReportCatalog.DbYardOps, "cfs_yardops", logger),
            [ReportCatalog.DbAlerts] = CreateDataSource(configuration, ReportCatalog.DbAlerts, "cfs_alerts", logger),
            [ReportCatalog.DbAdmin] = CreateDataSource(configuration, ReportCatalog.DbAdmin, "cfs_admin", logger)
        };
    }

    public async Task<ReportQueryResultDto> QueryAsync(
        Guid clientId,
        Guid siteId,
        ReportQuerySpec spec,
        CancellationToken ct = default)
    {
        var sourceDef = ReportValidation.RequireAnyQueryableSource(spec.Source);
        var cols = ReportValidation.ValidateAndNormalizeColumns(sourceDef, spec.Cols, requireAtLeastOne: false);
        var rules = ReportValidation.ValidateRules(sourceDef, spec.Rules);
        var groupBys = ReportValidation.ValidateGroupBys(sourceDef, spec.GroupBys);
        var sortCol = ResolveSortColumn(sourceDef, spec.SortBy);
        var sortAsc = string.IsNullOrWhiteSpace(spec.SortBy) ? sourceDef.DefaultAsc : spec.Asc;
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize <= 0 ? 200 : spec.PageSize, 1, 500);

        var ds = RequireDataSource(sourceDef.DatabaseKey);
        var colMetas = cols.Select(k =>
        {
            var c = sourceDef.ColumnMap[k];
            return new ReportColumnMetaDto(c.Key, c.Label, c.Kind);
        }).ToList();

        var whereParams = new List<NpgsqlParameter>();
        var whereSql = BuildWhereSql(sourceDef, clientId, siteId, spec.Period, spec.DateFrom, spec.DateTo, rules, spec.Timezone, whereParams);

        // 1. Total count across full filtered dataset
        int totalCount;
        await using (var countCmd = ds.CreateCommand($"SELECT COUNT(*) {sourceDef.BaseFromClause} WHERE {whereSql};"))
        {
            AddParameters(countCmd, whereParams);
            totalCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        }

        // 2. Group summary across full filtered dataset
        var groups = new List<ReportGroupSummaryDto>();
        if (groupBys.Count > 0)
        {
            var groupExprs = groupBys.Select(k => sourceDef.ColumnMap[k].SqlExpr).ToArray();
            var selectParts = groupExprs.Select((expr, idx) =>
                $"COALESCE(NULLIF(BTRIM(CAST({expr} AS text)), ''), '(Empty)') AS g_{idx}");
            var groupSql =
                $"SELECT {string.Join(", ", selectParts)}, COUNT(*) AS cnt {sourceDef.BaseFromClause} WHERE {whereSql} " +
                $"GROUP BY {string.Join(", ", groupExprs)} ORDER BY cnt DESC LIMIT 200;";

            await using var groupCmd = ds.CreateCommand(groupSql);
            AddParameters(groupCmd, whereParams);
            await using var gr = await groupCmd.ExecuteReaderAsync(ct);
            while (await gr.ReadAsync(ct))
            {
                var labelParts = new string[groupExprs.Length];
                for (var i = 0; i < groupExprs.Length; i++)
                {
                    labelParts[i] = gr.IsDBNull(i) ? "(Empty)" : gr.GetString(i);
                }

                var count = Convert.ToInt32(gr.GetValue(groupExprs.Length), CultureInfo.InvariantCulture);
                groups.Add(new ReportGroupSummaryDto(string.Join(" · ", labelParts), count));
            }
        }

        // 3. Paged rows
        var selectCols = string.Join(", ", cols.Select((k, idx) => $"{sourceDef.ColumnMap[k].SqlExpr} AS c_{idx}"));
        var orderDir = sortAsc ? "ASC" : "DESC";
        var rowsSql =
            $"SELECT {selectCols} {sourceDef.BaseFromClause} WHERE {whereSql} " +
            $"ORDER BY {sortCol.SqlExpr} {orderDir} NULLS LAST LIMIT @__limit OFFSET @__offset;";

        var items = new List<Dictionary<string, object?>>();
        await using (var rowsCmd = ds.CreateCommand(rowsSql))
        {
            AddParameters(rowsCmd, whereParams);
            rowsCmd.Parameters.AddWithValue("__limit", pageSize);
            rowsCmd.Parameters.AddWithValue("__offset", (page - 1) * pageSize);

            await using var r = await rowsCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                items.Add(ReadRowDictionary(r, cols));
            }
        }

        return new ReportQueryResultDto(colMetas, items, groups, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyList<Dictionary<string, object?>>> QueryAllForExportAsync(
        Guid clientId,
        Guid siteId,
        ReportQuerySpec spec,
        int maxRows,
        CancellationToken ct = default)
    {
        var sourceDef = ReportValidation.RequireAnyQueryableSource(spec.Source);
        var cols = ReportValidation.ValidateAndNormalizeColumns(sourceDef, spec.Cols, requireAtLeastOne: false);
        var rules = ReportValidation.ValidateRules(sourceDef, spec.Rules);
        var sortCol = ResolveSortColumn(sourceDef, spec.SortBy);
        var sortAsc = string.IsNullOrWhiteSpace(spec.SortBy) ? sourceDef.DefaultAsc : spec.Asc;
        var limit = Math.Clamp(maxRows, 1, 500_000);

        var ds = RequireDataSource(sourceDef.DatabaseKey);
        var whereParams = new List<NpgsqlParameter>();
        var whereSql = BuildWhereSql(sourceDef, clientId, siteId, spec.Period, spec.DateFrom, spec.DateTo, rules, spec.Timezone, whereParams);

        var selectCols = string.Join(", ", cols.Select((k, idx) => $"{sourceDef.ColumnMap[k].SqlExpr} AS c_{idx}"));
        var orderDir = sortAsc ? "ASC" : "DESC";
        var sql =
            $"SELECT {selectCols} {sourceDef.BaseFromClause} WHERE {whereSql} " +
            $"ORDER BY {sortCol.SqlExpr} {orderDir} NULLS LAST LIMIT @__limit;";

        var rows = new List<Dictionary<string, object?>>();
        await using var cmd = ds.CreateCommand(sql);
        AddParameters(cmd, whereParams);
        cmd.Parameters.AddWithValue("__limit", limit);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            rows.Add(ReadRowDictionary(r, cols));
        }

        return rows;
    }

    internal static string BuildWhereSql(
        ReportSourceDefinition sourceDef,
        Guid clientId,
        Guid siteId,
        string period,
        DateTimeOffset? dateFrom,
        DateTimeOffset? dateTo,
        IReadOnlyList<ReportRuleDto> rules,
        string? timezone,
        List<NpgsqlParameter> parameters)
    {
        var sb = new StringBuilder();
        sb.Append('(').Append(sourceDef.ScopeWhereSql).Append(')');
        parameters.Add(new NpgsqlParameter("clientId", clientId));
        parameters.Add(new NpgsqlParameter("siteId", siteId));

        var paramIndex = 0;

        if (!string.IsNullOrWhiteSpace(sourceDef.DefaultDateColumnSql))
        {
            var (fromUtc, toUtc) = ReportScheduleCalculator.ResolvePeriodBoundsUtc(
                period, dateFrom, dateTo, timezone, DateTimeOffset.UtcNow);
            if (fromUtc.HasValue)
            {
                var pName = $"p{paramIndex++}";
                sb.Append($" AND {sourceDef.DefaultDateColumnSql} >= @{pName}");
                parameters.Add(new NpgsqlParameter(pName, fromUtc.Value));
            }
            if (toUtc.HasValue)
            {
                var pName = $"p{paramIndex++}";
                sb.Append($" AND {sourceDef.DefaultDateColumnSql} <= @{pName}");
                parameters.Add(new NpgsqlParameter(pName, toUtc.Value));
            }
        }

        var tz = ReportScheduleCalculator.ResolveTimeZone(timezone);

        foreach (var rule in rules)
        {
            var op = rule.Op.Trim().ToLowerInvariant();
            if (op != "empty" && string.IsNullOrWhiteSpace(rule.Value))
            {
                continue; // Unfinished rule is ignored cleanly.
            }

            var col = sourceDef.ColumnMap[rule.Field];
            if (op == "empty")
            {
                if (col.Kind == "text")
                {
                    sb.Append($" AND ({col.SqlExpr} IS NULL OR BTRIM(CAST({col.SqlExpr} AS text)) = '')");
                }
                else
                {
                    sb.Append($" AND {col.SqlExpr} IS NULL");
                }
                continue;
            }

            var val = rule.Value!.Trim();

            if (col.Kind == "number")
            {
                if (!decimal.TryParse(val, NumberStyles.Number, CultureInfo.InvariantCulture, out var numericVal))
                {
                    continue;
                }

                var pName = $"p{paramIndex++}";
                parameters.Add(new NpgsqlParameter(pName, numericVal));
                sb.Append(op switch
                {
                    "is" => $" AND ({col.SqlExpr})::numeric = @{pName}",
                    "gt" => $" AND ({col.SqlExpr})::numeric > @{pName}",
                    "lt" => $" AND ({col.SqlExpr})::numeric < @{pName}",
                    _ => string.Empty
                });
                continue;
            }

            if (col.Kind == "date")
            {
                if (!TryParseDateFilter(val, op == "before", tz, out var utcBound))
                {
                    continue;
                }

                var pName = $"p{paramIndex++}";
                parameters.Add(new NpgsqlParameter(pName, utcBound));
                if (op is "after")
                {
                    sb.Append($" AND {col.SqlExpr} >= @{pName}");
                }
                else if (op is "before")
                {
                    sb.Append($" AND {col.SqlExpr} <= @{pName}");
                }
                else if (op is "is")
                {
                    if (!TryParseDateFilter(val, endOfDay: false, tz, out var dayStart) ||
                        !TryParseDateFilter(val, endOfDay: true, tz, out var dayEnd))
                    {
                        continue;
                    }
                    var pEnd = $"p{paramIndex++}";
                    parameters[^1] = new NpgsqlParameter(pName, dayStart);
                    parameters.Add(new NpgsqlParameter(pEnd, dayEnd));
                    sb.Append($" AND {col.SqlExpr} >= @{pName} AND {col.SqlExpr} <= @{pEnd}");
                }
                continue;
            }

            // Text operators
            if (op == "contains")
            {
                var pName = $"p{paramIndex++}";
                var escaped = val.Replace(@"\", @"\\", StringComparison.Ordinal)
                    .Replace("%", @"\%", StringComparison.Ordinal)
                    .Replace("_", @"\_", StringComparison.Ordinal);
                parameters.Add(new NpgsqlParameter(pName, $"%{escaped}%"));
                sb.Append($" AND COALESCE(CAST({col.SqlExpr} AS text), '') ILIKE @{pName} ESCAPE '\\'");
            }
            else if (op == "is")
            {
                var pName = $"p{paramIndex++}";
                parameters.Add(new NpgsqlParameter(pName, val));
                sb.Append($" AND LOWER(BTRIM(COALESCE(CAST({col.SqlExpr} AS text), ''))) = LOWER(BTRIM(@{pName}))");
            }
            else if (op == "not")
            {
                var pName = $"p{paramIndex++}";
                parameters.Add(new NpgsqlParameter(pName, val));
                sb.Append($" AND LOWER(BTRIM(COALESCE(CAST({col.SqlExpr} AS text), ''))) <> LOWER(BTRIM(@{pName}))");
            }
        }

        return sb.ToString();
    }

    private static bool TryParseDateFilter(string raw, bool endOfDay, TimeZoneInfo tz, out DateTimeOffset utcBound)
    {
        if (DateOnly.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateOnly))
        {
            var localDt = endOfDay
                ? dateOnly.ToDateTime(new TimeOnly(23, 59, 59, 999))
                : dateOnly.ToDateTime(TimeOnly.MinValue);
            utcBound = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localDt, tz), TimeSpan.Zero);
            return true;
        }

        if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
        {
            utcBound = dto.ToUniversalTime();
            return true;
        }

        utcBound = default;
        return false;
    }

    private static Dictionary<string, object?> ReadRowDictionary(NpgsqlDataReader reader, IReadOnlyList<string> cols)
    {
        var dict = new Dictionary<string, object?>(cols.Count, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < cols.Count; i++)
        {
            if (reader.IsDBNull(i))
            {
                dict[cols[i]] = null;
                continue;
            }

            var val = reader.GetValue(i);
            dict[cols[i]] = val switch
            {
                DateTime dt => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)),
                DateTimeOffset dto => dto.ToUniversalTime(),
                decimal dec => Math.Round(dec, 2),
                _ => val
            };
        }

        return dict;
    }

    private static ReportColumnDefinition ResolveSortColumn(ReportSourceDefinition sourceDef, string? sortBy)
    {
        if (string.IsNullOrWhiteSpace(sortBy))
        {
            return sourceDef.ColumnMap[sourceDef.DefaultSortKey];
        }

        return sourceDef.ColumnMap.TryGetValue(sortBy.Trim(), out var col)
            ? col
            : throw new BadRequestException($"SortBy field '{sortBy}' is not valid for source '{sourceDef.SourceId}'.");
    }

    private static void AddParameters(NpgsqlCommand cmd, List<NpgsqlParameter> parameters)
    {
        foreach (var p in parameters)
        {
            cmd.Parameters.Add(new NpgsqlParameter(p.ParameterName, p.Value ?? DBNull.Value));
        }
    }

    private NpgsqlDataSource RequireDataSource(string dbKey)
    {
        if (_sources.TryGetValue(dbKey, out var ds) && ds is not null)
        {
            return ds;
        }

        throw new InvalidOperationException($"Database connection for '{dbKey}' is not configured in CFS.Alerts.");
    }

    private static NpgsqlDataSource? CreateDataSource(
        IConfiguration configuration,
        string connectionName,
        string fallbackDbName,
        ILogger logger)
    {
        var ds = ConnectionStringResolver.CreateOptionalDataSource(configuration, connectionName, fallbackDbName, logger);
        return ds;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var ds in _sources.Values)
        {
            if (ds is not null) await ds.DisposeAsync();
        }
    }

    public void Dispose()
    {
        foreach (var ds in _sources.Values)
        {
            ds?.Dispose();
        }
    }
}
