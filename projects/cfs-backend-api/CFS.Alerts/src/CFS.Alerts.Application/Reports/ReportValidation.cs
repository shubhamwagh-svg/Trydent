using System.Net.Mail;
using CFS.Alerts.Application.Common;

namespace CFS.Alerts.Application.Reports;

public static class ReportValidation
{
    public static readonly HashSet<string> ValidCustomFormats = new(StringComparer.OrdinalIgnoreCase) { "csv", "xlsx" };
    public static readonly HashSet<string> ValidScheduleFormats = new(StringComparer.OrdinalIgnoreCase) { "CSV", "Excel" };
    public static readonly HashSet<string> ValidPeriods = new(StringComparer.OrdinalIgnoreCase) { "all", "today", "7d", "30d" };
    public static readonly HashSet<string> ValidCharts = new(StringComparer.OrdinalIgnoreCase) { "none", "bar", "donut" };
    public static readonly HashSet<string> ValidOps = new(StringComparer.OrdinalIgnoreCase)
    {
        "contains", "is", "not", "empty", "gt", "lt", "after", "before"
    };
    public static readonly HashSet<string> ValidFrequencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "Hourly", "Daily", "Weekly", "Monthly"
    };

    public static ReportSourceDefinition RequireCustomBuilderSource(string? source)
    {
        if (string.IsNullOrWhiteSpace(source) ||
            !ReportCatalog.CustomBuilderSourceIds.Contains(source.Trim()))
        {
            throw new BadRequestException($"Unsupported report source '{source}'.");
        }

        return ReportCatalog.TryGetSource(source)
            ?? throw new BadRequestException($"Unsupported report source '{source}'.");
    }

    public static ReportSourceDefinition RequireAnyQueryableSource(string? source)
    {
        var def = ReportCatalog.TryGetSource(source);
        if (def is not null)
        {
            return def;
        }

        var inbuilt = ReportCatalog.TryGetInbuilt(source);
        if (inbuilt is not null)
        {
            return ReportCatalog.TryGetSource(inbuilt.SourceId)
                ?? throw new BadRequestException($"Unsupported report source '{source}'.");
        }

        throw new BadRequestException($"Unsupported report source '{source}'.");
    }

    public static IReadOnlyList<string> ValidateAndNormalizeColumns(
        ReportSourceDefinition source,
        IReadOnlyList<string>? cols,
        bool requireAtLeastOne)
    {
        if (cols is null || cols.Count == 0)
        {
            if (requireAtLeastOne)
            {
                throw new BadRequestException("At least one valid column key is required in cols.");
            }

            return source.Columns.Select(c => c.Key).ToArray();
        }

        var normalized = new List<string>(cols.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawCol in cols)
        {
            var key = rawCol?.Trim();
            if (string.IsNullOrWhiteSpace(key) || !source.ColumnMap.TryGetValue(key, out var colDef))
            {
                throw new BadRequestException($"Column '{rawCol}' is not valid for source '{source.SourceId}'.");
            }

            if (seen.Add(colDef.Key))
            {
                normalized.Add(colDef.Key);
            }
        }

        if (requireAtLeastOne && normalized.Count == 0)
        {
            throw new BadRequestException("At least one valid column key is required in cols.");
        }

        return normalized;
    }

    public static string NormalizeCustomFormat(string? format)
    {
        var trimmed = (format ?? "csv").Trim().ToLowerInvariant();
        if (!ValidCustomFormats.Contains(trimmed))
        {
            throw new BadRequestException($"Unsupported export format '{format}'. Only 'csv' and 'xlsx' are allowed.");
        }

        return trimmed;
    }

    public static string NormalizeScheduleFormat(string? format)
    {
        var trimmed = (format ?? string.Empty).Trim();
        if (trimmed.Equals("csv", StringComparison.OrdinalIgnoreCase)) return "CSV";
        if (trimmed.Equals("excel", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return "Excel";
        }

        throw new BadRequestException($"Unsupported schedule format '{format}'. Only 'CSV' and 'Excel' are allowed.");
    }

    public static string NormalizePeriod(string? period)
    {
        var trimmed = string.IsNullOrWhiteSpace(period) ? "all" : period.Trim().ToLowerInvariant();
        if (!ValidPeriods.Contains(trimmed))
        {
            throw new BadRequestException($"Unsupported period '{period}'. Valid values: all, today, 7d, 30d.");
        }

        return trimmed;
    }

    public static string NormalizeChart(string? chart)
    {
        var trimmed = string.IsNullOrWhiteSpace(chart) ? "none" : chart.Trim().ToLowerInvariant();
        if (!ValidCharts.Contains(trimmed))
        {
            throw new BadRequestException($"Unsupported chart '{chart}'. Valid values: none, bar, donut.");
        }

        return trimmed;
    }

    public static IReadOnlyList<ReportRuleDto> ValidateRules(ReportSourceDefinition source, IReadOnlyList<ReportRuleDto>? rules)
    {
        if (rules is null || rules.Count == 0)
        {
            return [];
        }

        var validated = new List<ReportRuleDto>(rules.Count);
        foreach (var rule in rules)
        {
            if (rule is null) continue;
            var fieldKey = rule.Field?.Trim();
            if (string.IsNullOrWhiteSpace(fieldKey) || !source.ColumnMap.TryGetValue(fieldKey, out var colDef))
            {
                throw new BadRequestException($"Rule field '{rule.Field}' is not valid for source '{source.SourceId}'.");
            }

            var op = rule.Op?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(op) || !ValidOps.Contains(op))
            {
                throw new BadRequestException($"Unsupported rule operator '{rule.Op}'.");
            }

            validated.Add(new ReportRuleDto(colDef.Key, op, rule.Value));
        }

        return validated;
    }

    public static IReadOnlyList<string> ValidateGroupBys(ReportSourceDefinition source, IReadOnlyList<string>? groupBys)
    {
        if (groupBys is null || groupBys.Count == 0)
        {
            return [];
        }

        var normalized = new List<string>(groupBys.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in groupBys)
        {
            var key = raw?.Trim();
            if (string.IsNullOrWhiteSpace(key) || !source.ColumnMap.TryGetValue(key, out var colDef))
            {
                throw new BadRequestException($"GroupBy field '{raw}' is not valid for source '{source.SourceId}'.");
            }

            if (seen.Add(colDef.Key))
            {
                normalized.Add(colDef.Key);
            }
        }

        return normalized;
    }

    public static IReadOnlyList<string> ValidateAndDeduplicateEmails(IReadOnlyList<string>? emails, bool requireAtLeastOne)
    {
        if (emails is null || emails.Count == 0)
        {
            if (requireAtLeastOne)
            {
                throw new BadRequestException("At least one valid recipient email is required.");
            }

            return [];
        }

        var list = new List<string>(emails.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in emails)
        {
            var trimmed = raw?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            if (!MailAddress.TryCreate(trimmed, out var parsed) || !string.Equals(parsed.Address, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                throw new BadRequestException($"Invalid recipient email '{raw}'.");
            }

            if (seen.Add(trimmed))
            {
                list.Add(trimmed);
            }
        }

        if (requireAtLeastOne && list.Count == 0)
        {
            throw new BadRequestException("At least one valid recipient email is required.");
        }

        return list;
    }

    public static string NormalizeFrequency(string? frequency)
    {
        var match = ValidFrequencies.FirstOrDefault(f => f.Equals(frequency?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            throw new BadRequestException($"Unsupported frequency '{frequency}'. Valid values: Hourly, Daily, Weekly, Monthly.");
        }

        return match;
    }

    public static int ValidateScheduleDay(string frequency, int day)
    {
        if (frequency.Equals("Weekly", StringComparison.OrdinalIgnoreCase))
        {
            if (day < 0 || day > 6)
            {
                throw new BadRequestException("Weekly schedule day must be between 0 (Sunday) and 6 (Saturday).");
            }
            return day;
        }

        if (frequency.Equals("Monthly", StringComparison.OrdinalIgnoreCase))
        {
            if (day < 1 || day > 28)
            {
                throw new BadRequestException("Monthly schedule day must be between 1 and 28.");
            }
            return day;
        }

        return Math.Clamp(day, 0, 28);
    }

    public static string ValidateCustomReportName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new BadRequestException("Report name is required.");
        }

        if (trimmed.Length > 80)
        {
            throw new BadRequestException("Report name must not exceed 80 characters.");
        }

        return trimmed;
    }

    public static string ValidateScheduleName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw new BadRequestException("Schedule name is required.");
        }

        if (trimmed.Length > 120)
        {
            throw new BadRequestException("Schedule name must not exceed 120 characters.");
        }

        return trimmed;
    }
}
