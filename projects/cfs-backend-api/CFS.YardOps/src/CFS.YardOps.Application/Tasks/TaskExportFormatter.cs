using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using CFS.YardOps.Application.Tasks.DTOs;

namespace CFS.YardOps.Application.Tasks;

internal sealed record TaskExportRow(
    string TaskId,
    string Status,
    string Cascading,
    string ContainerNo,
    string Type,
    string Priority,
    string Source,
    string Destination,
    string Equipment,
    string Operator,
    string Due,
    string Sla,
    string CreatedAt,
    string CompletedAt);

public static class TaskExportFormatter
{
    public const string CsvContentType = "text/csv";
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly string[] Headers =
    [
        "Task ID",
        "Status",
        "Cascading",
        "Container No",
        "Type",
        "Priority",
        "Source",
        "Destination",
        "Equipment",
        "Operator",
        "Due",
        "SLA",
        "Created At",
        "Completed At"
    ];

    internal static IReadOnlyList<TaskExportRow> FlattenForExport(
        IReadOnlyList<TaskDto> tasks,
        IReadOnlySet<string> groupedNonMainIds)
    {
        var childIdsRenderedUnderMain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tasks)
        {
            if (t.SubTasks is { Count: > 0 })
            {
                foreach (var sub in t.SubTasks)
                {
                    childIdsRenderedUnderMain.Add(sub.Id);
                }
            }
        }

        var rows = new List<TaskExportRow>(tasks.Count);
        foreach (var item in tasks)
        {
            if (childIdsRenderedUnderMain.Contains(item.Id))
            {
                continue;
            }

            if (item.SubTasks is { Count: > 0 })
            {
                rows.Add(ToExportRow(item, "Main"));
                foreach (var sub in item.SubTasks)
                {
                    rows.Add(ToExportRow(sub, "Sub"));
                }
            }
            else
            {
                var cascadingLabel = groupedNonMainIds.Contains(item.Id) ? "Sub" : string.Empty;
                rows.Add(ToExportRow(item, cascadingLabel));
            }
        }

        return rows;
    }

    internal static byte[] BuildCsv(IReadOnlyList<TaskExportRow> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", Headers.Select(CsvEscape)));

        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(",",
                CsvEscape(r.TaskId),
                CsvEscape(r.Status),
                CsvEscape(r.Cascading),
                CsvEscape(r.ContainerNo),
                CsvEscape(r.Type),
                CsvEscape(r.Priority),
                CsvEscape(r.Source),
                CsvEscape(r.Destination),
                CsvEscape(r.Equipment),
                CsvEscape(r.Operator),
                CsvEscape(r.Due),
                CsvEscape(r.Sla),
                CsvEscape(r.CreatedAt),
                CsvEscape(r.CompletedAt)));
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    internal static byte[] BuildXlsx(IReadOnlyList<TaskExportRow> rows)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteXmlEntry(archive, "[Content_Types].xml",
                """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                  <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
                </Types>
                """);

            WriteXmlEntry(archive, "_rels/.rels",
                """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);

            WriteXmlEntry(archive, "xl/workbook.xml",
                """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                          xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets>
                    <sheet name="Tasks" sheetId="1" r:id="rId1"/>
                  </sheets>
                </workbook>
                """);

            WriteXmlEntry(archive, "xl/_rels/workbook.xml.rels",
                """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                  <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
                </Relationships>
                """);

            WriteXmlEntry(archive, "xl/styles.xml",
                """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <fonts count="2">
                    <font><sz val="11"/><name val="Calibri"/></font>
                    <font><b/><sz val="11"/><name val="Calibri"/></font>
                  </fonts>
                  <fills count="2">
                    <fill><patternFill patternType="none"/></fill>
                    <fill><patternFill patternType="gray125"/></fill>
                  </fills>
                  <borders count="1">
                    <border><left/><right/><top/><bottom/><diagonal/></border>
                  </borders>
                  <cellStyleXfs count="1">
                    <xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>
                  </cellStyleXfs>
                  <cellXfs count="2">
                    <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
                    <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
                  </cellXfs>
                </styleSheet>
                """);

            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var sheetData = new XElement(ns + "sheetData");

            sheetData.Add(BuildXmlRow(ns, 1, Headers, styleIndex: 1));

            for (var i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                sheetData.Add(BuildXmlRow(ns, i + 2,
                [
                    r.TaskId,
                    r.Status,
                    r.Cascading,
                    r.ContainerNo,
                    r.Type,
                    r.Priority,
                    r.Source,
                    r.Destination,
                    r.Equipment,
                    r.Operator,
                    r.Due,
                    r.Sla,
                    r.CreatedAt,
                    r.CompletedAt
                ], styleIndex: 0));
            }

            var worksheet = new XDocument(
                new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(ns + "worksheet", sheetData));

            var entry = archive.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Fastest);
            using var entryStream = entry.Open();
            worksheet.Save(entryStream);
        }

        return ms.ToArray();
    }

    private static TaskExportRow ToExportRow(TaskDto item, string cascading) => new(
        TaskId: item.Id,
        Status: item.Status,
        Cascading: cascading,
        ContainerNo: item.ContainerNo,
        Type: item.Type,
        Priority: item.Priority,
        Source: item.Source,
        Destination: item.Destination,
        Equipment: item.EquipmentId ?? string.Empty,
        Operator: item.OperatorName ?? item.OperatorId ?? string.Empty,
        Due: item.Due.HasValue ? item.Due.Value.ToString("O") : string.Empty,
        Sla: item.Sla,
        CreatedAt: item.CreatedAt.ToString("O"),
        CompletedAt: item.CompletedAt.HasValue ? item.CompletedAt.Value.ToString("O") : string.Empty);

    private static string CsvEscape(string? value)
    {
        var v = value ?? string.Empty;
        return $"\"{v.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static XElement BuildXmlRow(XNamespace ns, int rowIndex, IReadOnlyList<string> values, int styleIndex)
    {
        var row = new XElement(ns + "row", new XAttribute("r", rowIndex));
        for (var col = 0; col < values.Count; col++)
        {
            var cellRef = $"{ColumnLetter(col)}{rowIndex}";
            var sanitized = SanitizeXmlText(values[col]);
            var cell = new XElement(
                ns + "c",
                new XAttribute("r", cellRef),
                new XAttribute("t", "inlineStr"),
                styleIndex > 0 ? new XAttribute("s", styleIndex) : null,
                new XElement(ns + "is",
                    new XElement(ns + "t",
                        new XAttribute(XNamespace.Xml + "space", "preserve"),
                        sanitized)));
            row.Add(cell);
        }
        return row;
    }

    private static string ColumnLetter(int zeroBasedIndex)
    {
        var sb = new StringBuilder();
        var n = zeroBasedIndex + 1;
        while (n > 0)
        {
            n--;
            sb.Insert(0, (char)('A' + (n % 26)));
            n /= 26;
        }
        return sb.ToString();
    }

    private static string SanitizeXmlText(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch == '\t' || ch == '\n' || ch == '\r' || ch >= 0x20)
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    private static void WriteXmlEntry(ZipArchive archive, string path, string xml)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Fastest);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(xml.TrimStart());
    }
}
