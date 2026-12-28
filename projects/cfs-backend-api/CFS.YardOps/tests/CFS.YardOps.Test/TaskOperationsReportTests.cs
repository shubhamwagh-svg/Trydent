using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class TaskOperationsReportTests
{
    private const string ConnectionString =
        "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    [Fact]
    public void ParseStatuses_ParsesCommaSeparatedStatuses_AndThrowsBadRequestOnUnknown()
    {
        var parsed = TaskService.ParseStatuses(
            "ASSIGNED, IN_PROGRESS, ARRIVED_AT_PICKUP, PICKUP_DONE, WAITING, ON_HOLD, FAILED");

        Assert.NotNull(parsed);
        Assert.Equal(7, parsed.Count);
        Assert.Contains(YardTaskStatus.IN_PROGRESS, parsed);
        Assert.Contains(YardTaskStatus.FAILED, parsed);

        Assert.Null(TaskService.ParseStatuses(null));
        Assert.Null(TaskService.ParseStatuses("   "));

        Assert.Throws<BadRequestException>(() => TaskService.ParseStatuses("ASSIGNED,NOT_A_REAL_STATUS"));
        Assert.Throws<BadRequestException>(() => TaskService.ParseStatuses("999"));
    }

    [Fact]
    public void NormalizeExportFormat_AcceptsCsvAndXlsx_AndRejectsUnknown()
    {
        Assert.Equal("csv", TaskService.NormalizeExportFormat(null));
        Assert.Equal("csv", TaskService.NormalizeExportFormat("CSV"));
        Assert.Equal("xlsx", TaskService.NormalizeExportFormat("XLSX"));
        Assert.Throws<BadRequestException>(() => TaskService.NormalizeExportFormat("pdf"));
    }

    [Fact]
    public void ExportFormatter_FlattensMainAndSubTasks_WithRequired14Columns_CsvAndXlsx()
    {
        var clientId = Guid.NewGuid().ToString();
        var siteId = Guid.NewGuid().ToString();
        var created = DateTimeOffset.Parse("2026-12-10T08:15:00Z");
        var completed = DateTimeOffset.Parse("2026-12-10T09:00:00Z");

        var sub1 = new TaskDto(
            "TSK-1000-S1", "REHANDLE", "HIGH", "COMPLETED", "MSCU0000001", "A-1-1-1", "A-1-2-1",
            "RS-01", "OP-1", "Operator 1", created.AddHours(2), "ON_TRACK", created, "planner",
            completed, siteId, clientId, null, "GRP-1", [], null, null, completed);

        var main = new TaskDto(
            "TSK-1001", "DROP", "HIGH", "IN_PROGRESS", "MSCU1234567", "GATE IN", "A-1-A-G",
            "RS-01", "OP-1", "Operator 1", created.AddHours(4), "ON_TRACK", created.AddMinutes(5), "planner",
            created.AddMinutes(10), siteId, clientId, null, "GRP-1", ["TSK-1000-S1"], null, null, null,
            SubTasks: [sub1]);

        var standalone = new TaskDto(
            "TSK-1002", "DROP", "MEDIUM", "UNASSIGNED", "MSCU7654321", "GATE IN", "B-2-B-G",
            null, null, null, null, "ON_TRACK", created.AddMinutes(15), "system",
            created.AddMinutes(15), siteId, clientId, null, null, [], null, null, null);

        // Even if sub1 is present in input list, FlattenForExport puts it once directly under main
        var rows = TaskExportFormatter.FlattenForExport(
            [main, sub1, standalone],
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sub1.Id });

        Assert.Equal(3, rows.Count);
        Assert.Equal(("TSK-1001", "Main", ""), (rows[0].TaskId, rows[0].Cascading, rows[0].CompletedAt));
        Assert.Equal(("TSK-1000-S1", "Sub", completed.ToString("O")), (rows[1].TaskId, rows[1].Cascading, rows[1].CompletedAt));
        Assert.Equal(("TSK-1002", "", ""), (rows[2].TaskId, rows[2].Cascading, rows[2].CompletedAt));

        var csv = Encoding.UTF8.GetString(TaskExportFormatter.BuildCsv(rows));
        var lines = csv.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, lines.Length);
        Assert.Equal(
            "\"Task ID\",\"Status\",\"Cascading\",\"Container No\",\"Type\",\"Priority\",\"Source\",\"Destination\",\"Equipment\",\"Operator\",\"Due\",\"SLA\",\"Created At\",\"Completed At\"",
            lines[0]);

        var xlsxBytes = TaskExportFormatter.BuildXlsx(rows);
        using var ms = new MemoryStream(xlsxBytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
        Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
        var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheetEntry);

        using var sheetStream = sheetEntry!.Open();
        var doc = XDocument.Load(sheetStream);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var sheetRows = doc.Descendants(ns + "row").ToList();
        Assert.Equal(4, sheetRows.Count);
        var headerValues = sheetRows[0].Elements(ns + "c").Select(c => c.Value).ToList();
        Assert.Equal(
            ["Task ID", "Status", "Cascading", "Container No", "Type", "Priority", "Source", "Destination", "Equipment", "Operator", "Due", "SLA", "Created At", "Completed At"],
            headerValues);
    }

    [Fact]
    public void ExportFormatter_HandlesMoreThan100Rows_InBothCsvAndXlsx()
    {
        var now = DateTimeOffset.UtcNow;
        var list = Enumerable.Range(1, 150)
            .Select(i => new TaskDto(
                $"TSK-{i:D4}", "DROP", "MEDIUM", "UNASSIGNED", $"MSCU{i:D7}", "GATE IN", "B-1-A-G",
                null, null, null, null, "ON_TRACK", now.AddMinutes(-i), "system", now,
                Guid.Empty.ToString(), Guid.Empty.ToString(), null, null, [], null, null))
            .ToList();

        var rows = TaskExportFormatter.FlattenForExport(list, new HashSet<string>());
        Assert.Equal(150, rows.Count);

        var csvLines = Encoding.UTF8.GetString(TaskExportFormatter.BuildCsv(rows))
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(151, csvLines.Length);

        var xlsxBytes = TaskExportFormatter.BuildXlsx(rows);
        using var zip = new ZipArchive(new MemoryStream(xlsxBytes), ZipArchiveMode.Read);
        using var sheetStream = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var doc = XDocument.Load(sheetStream);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        Assert.Equal(151, doc.Descendants(ns + "row").Count());
    }

    [Fact]
    public async Task TaskOperationsReport_LiveReadOnlyChecks_ListSummaryAndExportMatch()
    {
        YardOpsDbContext db;
        try
        {
            var options = new DbContextOptionsBuilder<YardOpsDbContext>()
                .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
                .Options;
            db = new YardOpsDbContext(options);
            if (!await db.Database.CanConnectAsync())
            {
                await db.DisposeAsync();
                return;
            }
        }
        catch
        {
            return;
        }

        await using (db)
        {
            var spot = await db.ParkingSpots.AsNoTracking().FirstOrDefaultAsync();
            if (spot is null) return;

            var clientId = spot.ClientId;
            var siteId = spot.SiteId;
            var service = new TaskService(db);
            var ct = CancellationToken.None;

            var inProgressStatuses = TaskService.ParseStatuses(
                "ASSIGNED,IN_PROGRESS,ARRIVED_AT_PICKUP,PICKUP_DONE,WAITING,ON_HOLD,FAILED");

            var createdFrom = DateTimeOffset.UtcNow.AddDays(-30);
            var createdTo = DateTimeOffset.UtcNow;

            // 1. List with view=latest + statuses + createdFrom/createdTo
            var listInProgress = await service.GetTasksAsync(
                clientId, siteId, 1, 30,
                type: null, priority: null, status: null, statuses: inProgressStatuses,
                operatorId: null, unassigned: null, sourceBlock: null, locationBlock: null,
                equipmentId: null, containerNo: null, q: null,
                dueFrom: null, dueTo: null, createdFrom: createdFrom, createdTo: createdTo,
                sla: null, sort: "-createdAt", view: "latest", ct: ct);

            var listAll = await service.GetTasksAsync(
                clientId, siteId, 1, 30,
                type: null, priority: null, status: null, statuses: null,
                operatorId: null, unassigned: null, sourceBlock: null, locationBlock: null,
                equipmentId: null, containerNo: null, q: null,
                dueFrom: null, dueTo: null, createdFrom: createdFrom, createdTo: createdTo,
                sla: null, sort: "-createdAt", view: "latest", ct: ct);

            // 2. Summary with same view=latest + createdFrom/createdTo (and verify byStatus matches totalCount)
            var summary = await service.GetSummaryAsync(
                clientId, siteId,
                type: null, priority: null, status: null, statuses: null,
                operatorId: null, unassigned: null, sourceBlock: null, locationBlock: null,
                equipmentId: null, containerNo: null, q: null,
                dueFrom: null, dueTo: null, createdFrom: createdFrom, createdTo: createdTo,
                sla: null, compareTo: null, view: "latest", ct: ct);

            Assert.Equal(listAll.TotalCount, summary.Total);
            var inProgressSum = inProgressStatuses!.Sum(s => summary.ByStatus.GetValueOrDefault(s.ToString(), 0));
            Assert.Equal(listInProgress.TotalCount, inProgressSum);

            // 2b. Verify q search + date range keeps summary.Total == list.TotalCount
            var listSearch = await service.GetTasksAsync(
                clientId, siteId, 1, 30,
                type: null, priority: null, status: null, statuses: null,
                operatorId: null, unassigned: null, sourceBlock: null, locationBlock: null,
                equipmentId: null, containerNo: null, q: "MSCU",
                dueFrom: null, dueTo: null, createdFrom: createdFrom, createdTo: createdTo,
                sla: null, sort: "-createdAt", view: "latest", ct: ct);
            var summarySearch = await service.GetSummaryAsync(
                clientId, siteId,
                type: null, priority: null, status: null, statuses: null,
                operatorId: null, unassigned: null, sourceBlock: null, locationBlock: null,
                equipmentId: null, containerNo: null, q: "MSCU",
                dueFrom: null, dueTo: null, createdFrom: createdFrom, createdTo: createdTo,
                sla: null, compareTo: null, view: "latest", ct: ct);
            Assert.Equal(listSearch.TotalCount, summarySearch.Total);

            // 3. Export CSV & XLSX with no 100-row limit
            var csvBytes = await service.ExportTasksAsync(
                clientId, siteId, "csv",
                type: null, priority: null, status: null, statuses: null,
                operatorId: null, unassigned: null, sourceBlock: null, locationBlock: null,
                equipmentId: null, containerNo: null, q: null,
                dueFrom: null, dueTo: null, createdFrom: createdFrom, createdTo: createdTo,
                sla: null, sort: "-createdAt", view: "latest", ct: ct);
            var csvText = Encoding.UTF8.GetString(csvBytes);
            Assert.Contains("Completed At", csvText);
            if (listAll.TotalCount > 100)
            {
                var dataLineCount = csvText.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries).Length - 1;
                Assert.True(dataLineCount >= listAll.TotalCount);
            }

            var xlsxBytes = await service.ExportTasksAsync(
                clientId, siteId, "xlsx",
                type: null, priority: null, status: null, statuses: inProgressStatuses,
                operatorId: null, unassigned: null, sourceBlock: null, locationBlock: null,
                equipmentId: null, containerNo: null, q: null,
                dueFrom: null, dueTo: null, createdFrom: createdFrom, createdTo: createdTo,
                sla: null, sort: "-createdAt", view: "latest", ct: ct);
            using var zip = new ZipArchive(new MemoryStream(xlsxBytes), ZipArchiveMode.Read);
            Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
        }
    }
}
