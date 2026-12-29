using System.Globalization;
using System.Text;
using CFS.Alerts.Application.Reports;
using ClosedXML.Excel;

namespace CFS.Alerts.Infrastructure.Reports;

/// <summary>
/// Generates CSV and Excel (.xlsx) report exports entirely in memory (compatible with read-only root filesystems).
/// </summary>
public sealed class ReportFileGenerator : IReportFileGenerator
{
    private const string CsvContentType = "text/csv; charset=utf-8";
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public GeneratedReportFile Generate(
        string baseFileName,
        string format,
        IReadOnlyList<ReportColumnMetaDto> columns,
        IReadOnlyList<Dictionary<string, object?>> rows,
        IReadOnlyList<ReportGroupSummaryDto>? groups,
        string timezone)
    {
        var tz = ReportScheduleCalculator.ResolveTimeZone(timezone);
        var localDate = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var slug = SanitizeSlug(baseFileName);
        var isExcel = format.Equals("xlsx", StringComparison.OrdinalIgnoreCase) ||
                      format.Equals("excel", StringComparison.OrdinalIgnoreCase);

        if (!isExcel)
        {
            var csvBytes = BuildCsvBytes(columns, rows, tz);
            return new GeneratedReportFile($"{slug}-{localDate}.csv", CsvContentType, csvBytes, "csv");
        }

        var xlsxBytes = BuildXlsxBytes(columns, rows, groups, tz);
        return new GeneratedReportFile($"{slug}-{localDate}.xlsx", XlsxContentType, xlsxBytes, "xlsx");
    }

    internal static byte[] BuildCsvBytes(
        IReadOnlyList<ReportColumnMetaDto> columns,
        IReadOnlyList<Dictionary<string, object?>> rows,
        TimeZoneInfo tz)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", columns.Select(c => EscapeCsvCell(c.Label))));

        foreach (var row in rows)
        {
            var cells = columns.Select(c =>
            {
                row.TryGetValue(c.Key, out var raw);
                return EscapeCsvCell(FormatCellForDisplay(raw, c.Kind, tz));
            });
            sb.AppendLine(string.Join(",", cells));
        }

        var utf8Bom = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(sb.ToString());
        var result = new byte[utf8Bom.Length + body.Length];
        Buffer.BlockCopy(utf8Bom, 0, result, 0, utf8Bom.Length);
        Buffer.BlockCopy(body, 0, result, utf8Bom.Length, body.Length);
        return result;
    }

    internal static byte[] BuildXlsxBytes(
        IReadOnlyList<ReportColumnMetaDto> columns,
        IReadOnlyList<Dictionary<string, object?>> rows,
        IReadOnlyList<ReportGroupSummaryDto>? groups,
        TimeZoneInfo tz)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Report");
        var maxWidths = columns.Select(c => c.Label.Length).ToArray();

        for (var colIdx = 0; colIdx < columns.Count; colIdx++)
        {
            var cell = ws.Cell(1, colIdx + 1);
            cell.Value = columns[colIdx].Label;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2F7");
        }

        ws.SheetView.FreezeRows(1);

        for (var rowIdx = 0; rowIdx < rows.Count; rowIdx++)
        {
            var row = rows[rowIdx];
            var excelRow = rowIdx + 2;

            for (var colIdx = 0; colIdx < columns.Count; colIdx++)
            {
                var col = columns[colIdx];
                row.TryGetValue(col.Key, out var raw);
                var cell = ws.Cell(excelRow, colIdx + 1);
                var formatted = FormatCellForDisplay(raw, col.Kind, tz);

                if (col.Kind == "number" && raw is not null && double.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var num))
                {
                    cell.Value = num;
                }
                else
                {
                    cell.Value = NeutralizeFormula(formatted);
                }

                if (formatted.Length > maxWidths[colIdx])
                {
                    maxWidths[colIdx] = formatted.Length;
                }
            }
        }

        // Explicit column widths avoid system-font measurement on read-only Linux containers.
        for (var colIdx = 0; colIdx < columns.Count; colIdx++)
        {
            ws.Column(colIdx + 1).Width = Math.Clamp(maxWidths[colIdx] + 3, 12, 46);
        }

        if (groups is { Count: > 0 })
        {
            var summary = workbook.Worksheets.Add("Summary");
            summary.Cell(1, 1).Value = "Group";
            summary.Cell(1, 2).Value = "Count";
            summary.Range(1, 1, 1, 2).Style.Font.Bold = true;
            summary.Range(1, 1, 1, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2F7");

            var maxGroupLen = 10;
            for (var i = 0; i < groups.Count; i++)
            {
                summary.Cell(i + 2, 1).Value = NeutralizeFormula(groups[i].Label);
                summary.Cell(i + 2, 2).Value = groups[i].Count;
                if (groups[i].Label.Length > maxGroupLen) maxGroupLen = groups[i].Label.Length;
            }

            summary.Column(1).Width = Math.Clamp(maxGroupLen + 3, 14, 46);
            summary.Column(2).Width = 14;
        }

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    internal static string EscapeCsvCell(string? value)
    {
        var safe = NeutralizeFormula(value ?? string.Empty);
        if (safe.Contains(',') || safe.Contains('"') || safe.Contains('\n') || safe.Contains('\r'))
        {
            return $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        }

        return safe;
    }

    internal static string NeutralizeFormula(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value[0] == '-' && decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
        {
            return value;
        }

        return value[0] is '=' or '+' or '-' or '@' or '\t' or '\r'
            ? $"'{value}"
            : value;
    }

    private static string FormatCellForDisplay(object? raw, string kind, TimeZoneInfo tz)
    {
        if (raw is null) return string.Empty;

        if (kind == "date" && raw is DateTimeOffset dto)
        {
            return TimeZoneInfo.ConvertTime(dto, tz).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        if (kind == "date" && raw is DateTime dt)
        {
            var utc = new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc));
            return TimeZoneInfo.ConvertTime(utc, tz).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        return Convert.ToString(raw, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static string SanitizeSlug(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "report";
        var sb = new StringBuilder();
        var prevDash = false;
        foreach (var ch in raw.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
                prevDash = false;
            }
            else if (!prevDash && sb.Length > 0)
            {
                sb.Append('-');
                prevDash = true;
            }
        }

        var res = sb.ToString().Trim('-');
        return string.IsNullOrWhiteSpace(res) ? "report" : (res.Length > 80 ? res[..80] : res);
    }
}
