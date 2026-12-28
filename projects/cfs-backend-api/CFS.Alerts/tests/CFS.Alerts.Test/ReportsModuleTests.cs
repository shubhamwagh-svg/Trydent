using System.Text;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.Reports;
using CFS.Alerts.Infrastructure.Notifications;
using CFS.Alerts.Infrastructure.Reports;
using CFS.Alerts.Test.TestHelpers;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace CFS.Alerts.Test;

public sealed class ReportsModuleTests
{
    [Fact]
    public void Catalog_ContainsAll17CustomSources_25InbuiltRoutes_AndExactGate10Columns()
    {
        Assert.Equal(17, ReportCatalog.CustomBuilderSourceIds.Count);
        foreach (var srcId in ReportCatalog.CustomBuilderSourceIds)
        {
            Assert.NotNull(ReportCatalog.TryGetSource(srcId));
        }

        var gate = ReportCatalog.TryGetSource("gate")!;
        var expectedGateKeys = new[]
        {
            "at", "cycle", "direction", "truck", "container", "size", "ocrResult", "ocr", "status", "damage"
        };
        foreach (var key in expectedGateKeys)
        {
            Assert.True(gate.ColumnMap.ContainsKey(key), $"Missing gate column '{key}'");
        }

        var inbuiltKeys = new[]
        {
            "yard/executive", "yard/gate-operations",
            "yardmap/yard-utilization", "yardmap/location-list", "yardmap/movement-trend",
            "tasks/task-list",
            "equipment/equipment-register", "equipment/gate-master", "equipment/sensor-master",
            "gate/gate-passes", "gate/gate-pass-list",
            "containers/dwell-aging", "customs/customs-cha",
            "exceptions/alerts", "exceptions/gate-exceptions", "exceptions/task-exceptions",
            "exceptions/yard-exceptions", "exceptions/operator-exceptions", "exceptions/hold-exceptions",
            "exceptions/inventory-exceptions", "exceptions/device-exceptions", "exceptions/security-exceptions",
            "audit/container-history", "audit/task-audit", "audit/alert-settings-changes"
        };

        foreach (var key in inbuiltKeys)
        {
            var def = ReportCatalog.TryGetInbuilt(key);
            Assert.NotNull(def);
            Assert.NotNull(ReportCatalog.TryGetSource(def.SourceId));
        }
    }

    [Fact]
    public async Task CustomReportsCrud_EnforcesUniquenessValidationFormatAndOwnerIsolation()
    {
        using var h = new AlertTestHarness();
        var service = new ReportManagementService(h.Db);
        var ctx = new RequestContext(h.UserId, "Prajwal Khavatkopp", h.ClientId, h.SiteId, ["SiteAdmin"], ["site-reports.manage"]);
        var otherUserCtx = new RequestContext(Guid.NewGuid(), "Other User", h.ClientId, h.SiteId, ["SiteAdmin"], ["site-reports.manage"]);

        // Rejects PDF
        await Assert.ThrowsAsync<BadRequestException>(() => service.CreateCustomReportAsync(
            ctx,
            new UpsertCustomReportRequest(
                "Invalid PDF", null, "gate", ["at", "container"], "today", null, null,
                null, null, "none", "at", false, "pdf", null, null),
            CancellationToken.None));

        var created = await service.CreateCustomReportAsync(
            ctx,
            new UpsertCustomReportRequest(
                "Daily Gate-Out Summary",
                "All gate-out events",
                "gate",
                ["at", "cycle", "direction", "container"],
                "7d",
                null,
                null,
                [new ReportRuleDto("direction", "is", "OUT")],
                ["size"],
                "bar",
                "at",
                false,
                "xlsx",
                null,
                ["ops@company.com", "OPS@company.com"]),
            CancellationToken.None);

        Assert.StartsWith("rep_", created.Id);
        Assert.Equal("xlsx", created.Format);
        Assert.Single(created.Recipients);

        // Duplicate name for same user+site -> 409 Conflict
        await Assert.ThrowsAsync<ConflictException>(() => service.CreateCustomReportAsync(
            ctx,
            new UpsertCustomReportRequest(
                "daily gate-out summary", null, "gate", ["at"], "all", null, null,
                null, null, "none", "at", false, "csv", null, null),
            CancellationToken.None));

        // Different user can create same name
        var otherUserCreated = await service.CreateCustomReportAsync(
            otherUserCtx,
            new UpsertCustomReportRequest(
                "Daily Gate-Out Summary", null, "gate", ["at"], "all", null, null,
                null, null, "none", "at", false, "csv", null, null),
            CancellationToken.None);
        Assert.NotEqual(created.Id, otherUserCreated.Id);

        // Isolation on Get
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetCustomReportAsync(otherUserCtx, created.Id, CancellationToken.None));

        // Update + Delete
        var updated = await service.UpdateCustomReportAsync(
            ctx,
            created.Id,
            new UpsertCustomReportRequest(
                "Daily Gate-Out Summary v2", null, "gate", ["at", "container"], "today", null, null,
                null, null, "donut", "at", true, "csv", "Daily", ["mgr@company.com"]),
            CancellationToken.None);
        Assert.Equal("Daily Gate-Out Summary v2", updated.Name);
        Assert.Equal("csv", updated.Format);

        var listed = await service.ListCustomReportsAsync(ctx, "Summary v2", "gate", 1, 20, CancellationToken.None);
        Assert.Single(listed.Items);

        await service.DeleteCustomReportAsync(ctx, created.Id, CancellationToken.None);
        var listedAfterDelete = await service.ListCustomReportsAsync(ctx, null, null, 1, 20, CancellationToken.None);
        Assert.Empty(listedAfterDelete.Items);
    }

    [Fact]
    public void ScheduleCalculator_ComputesNextRunAccuratelyInAsiaKolkata()
    {
        // 2026-12-23 03:00 UTC = 2026-12-23 08:30 IST
        var nowUtc = new DateTimeOffset(2026, 12, 23, 3, 0, 0, TimeSpan.Zero);

        // Daily 09:17 IST -> same day 09:17 IST = 03:47 UTC
        var nextDaily = ReportScheduleCalculator.ComputeNextRunUtc("Daily", "09:17", 1, "Asia/Kolkata", nowUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 3, 47, 0, TimeSpan.Zero), nextDaily);

        // Daily 08:00 IST (already passed) -> next day 08:00 IST = 2026-12-24 02:30 UTC
        var nextDailyPassed = ReportScheduleCalculator.ComputeNextRunUtc("Daily", "08:00", 1, "Asia/Kolkata", nowUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 24, 2, 30, 0, TimeSpan.Zero), nextDailyPassed);

        // Hourly :22 -> 08:30 IST -> 09:22 IST = 03:52 UTC
        var nextHourly = ReportScheduleCalculator.ComputeNextRunUtc("Hourly", "00:22", 1, "Asia/Kolkata", nowUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 3, 52, 0, TimeSpan.Zero), nextHourly);

        // Monthly day 25 at 08:00 IST -> 2026-12-25 02:30 UTC
        var nextMonthly = ReportScheduleCalculator.ComputeNextRunUtc("Monthly", "08:00", 25, "Asia/Kolkata", nowUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 25, 2, 30, 0, TimeSpan.Zero), nextMonthly);
    }

    [Fact]
    public async Task Schedules_PauseResume_RunNow_PartialFailure_AndRetryOnlyFailedRecipients()
    {
        using var h = new AlertTestHarness();
        var queue = new CapturingDispatchQueue();
        var service = new ReportManagementService(h.Db, queue);
        var ctx = new RequestContext(h.UserId, "Prajwal Khavatkopp", h.ClientId, h.SiteId, ["SiteAdmin"], ["site-reports.manage"]);

        // Rejects PDF
        await Assert.ThrowsAsync<BadRequestException>(() => service.CreateScheduleAsync(
            ctx,
            new UpsertScheduleRequest("Bad PDF Schedule", "Inbuilt", "containers/dwell-aging", "Daily", "08:00", 1, "Asia/Kolkata", "PDF", ["ops@company.com"]),
            CancellationToken.None));

        var schedule = await service.CreateScheduleAsync(
            ctx,
            new UpsertScheduleRequest("Daily Dwell Report", "Inbuilt", "containers/dwell-aging", "Daily", "08:00", 1, "Asia/Kolkata", "Excel", ["ops@company.com", "bad@invalid.local"]),
            CancellationToken.None);

        Assert.True(schedule.Active);
        Assert.NotNull(schedule.NextRunAt);
        Assert.Equal("Dwell Time & Aging", schedule.ReportName);

        var paused = await service.SetScheduleStatusAsync(ctx, schedule.Id, false, CancellationToken.None);
        Assert.False(paused.Active);
        Assert.Null(paused.NextRunAt);

        var resumed = await service.SetScheduleStatusAsync(ctx, schedule.Id, true, CancellationToken.None);
        Assert.True(resumed.Active);
        Assert.NotNull(resumed.NextRunAt);

        // Run Now creates PENDING log and enqueues job
        var accepted = await service.TriggerRunNowAsync(ctx, schedule.Id, CancellationToken.None);
        Assert.Equal("PENDING", accepted.Status);
        var job = Assert.Single(queue.Jobs);
        Assert.Equal(accepted.LogId, job.LogId);

        // Execute dispatch with partial SMTP failure
        var fakeQuery = new FakeReportQueryExecutor();
        var fileGen = new ReportFileGenerator();
        var fakeEmail = new FakeReportEmailSender(email =>
            email.Contains("bad@", StringComparison.OrdinalIgnoreCase)
                ? new EmailSendAttemptResult(false, null, "SMTP 550: Mailbox unavailable")
                : new EmailSendAttemptResult(true, "<msg-001@smartyard.prosperinfotech.com>", null));

        var processor = new ReportDispatchProcessor(
            h.Db, fakeQuery, fileGen, fakeEmail, Options.Create(new ReportsWorkerOptions()), NullLogger<ReportDispatchProcessor>.Instance);

        await processor.ExecuteDeliveryLogAsync(accepted.LogId, CancellationToken.None);

        var logs = await service.ListDeliveryLogsAsync(ctx, schedule.Id, null, null, null, null, null, 1, 25, CancellationToken.None);
        var logDto = Assert.Single(logs.Items);
        Assert.Equal("PARTIAL", logDto.Status);
        Assert.True(logDto.MailSent);
        Assert.Equal(1, logDto.SentCount);
        Assert.Equal(1, logDto.FailedCount);
        Assert.Equal(2, logDto.RowCount);
        Assert.EndsWith(".xlsx", logDto.FileName);

        // Retry targets ONLY failed recipient (bad@invalid.local), does NOT resend ops@company.com
        fakeEmail.SentMessages.Clear();
        fakeEmail.OverrideResult = _ => new EmailSendAttemptResult(true, "<msg-002@smartyard.prosperinfotech.com>", null);

        var retryAccepted = await service.RetryDeliveryLogAsync(ctx, logDto.LogId, CancellationToken.None);
        await processor.ExecuteDeliveryLogAsync(retryAccepted.LogId, CancellationToken.None);

        var retriedRecipient = Assert.Single(fakeEmail.SentMessages);
        Assert.Equal("bad@invalid.local", retriedRecipient.RecipientEmail);

        var allLogs = await service.ListDeliveryLogsAsync(ctx, schedule.Id, null, "RETRY", null, null, null, 1, 25, CancellationToken.None);
        var retryDto = Assert.Single(allLogs.Items);
        Assert.Equal("SENT", retryDto.Status);
        Assert.Equal(1, retryDto.RetryCount);
        Assert.Equal(1, retryDto.SentCount);
        Assert.Equal(0, retryDto.FailedCount);
    }

    [Fact]
    public async Task SchedulerProcessor_ClaimsDueSlotIdempotently_AndPurgesExpiredLogs()
    {
        using var h = new AlertTestHarness();
        var service = new ReportManagementService(h.Db);
        var ctx = new RequestContext(h.UserId, "Ops", h.ClientId, h.SiteId, ["SiteAdmin"], ["site-reports.manage"]);

        var schedule = await service.CreateScheduleAsync(
            ctx,
            new UpsertScheduleRequest("Hourly Gate Ops", "Inbuilt", "yard/gate-operations", "Hourly", "00:15", 1, "Asia/Kolkata", "CSV", ["ops@company.com"]),
            CancellationToken.None);

        // Force schedule due 3 days in the past (verifies stale slots advance strictly past nowUtc without repeat bursts)
        var now = DateTimeOffset.UtcNow;
        var entity = await h.Db.ReportSchedules.FirstAsync(x => x.Id == schedule.Id);
        var dueSlot = now.AddDays(-3);
        entity.NextRunAt = dueSlot;
        await h.Db.SaveChangesAsync();

        var fakeQuery = new FakeReportQueryExecutor();
        var fileGen = new ReportFileGenerator();
        var fakeEmail = new FakeReportEmailSender(_ => new EmailSendAttemptResult(true, "<msg-ok>", null));
        var processor = new ReportDispatchProcessor(
            h.Db, fakeQuery, fileGen, fakeEmail, Options.Create(new ReportsWorkerOptions { RetentionDays = 90 }), NullLogger<ReportDispatchProcessor>.Instance);

        var claimed = await processor.ClaimDueSchedulesAsync(now, CancellationToken.None);
        Assert.Equal(1, claimed);
        Assert.Single(fakeEmail.SentMessages);
        Assert.Equal(h.ClientId, fakeQuery.LastClientId);
        Assert.Equal(h.SiteId, fakeQuery.LastSiteId);

        var updatedSchedule = await h.Db.ReportSchedules.AsNoTracking().FirstAsync(x => x.Id == schedule.Id);
        Assert.Equal("SENT", updatedSchedule.LastRunStatus);
        Assert.NotNull(updatedSchedule.LastRunAt);
        Assert.True(updatedSchedule.NextRunAt > now);

        var scheduledLog = await h.Db.ReportDeliveryLogs.AsNoTracking().FirstAsync(x => x.ScheduleId == schedule.Id && x.Trigger == "SCHEDULED");
        Assert.Equal("SENT", scheduledLog.Status);
        Assert.Equal(dueSlot, scheduledLog.ScheduledSlotUtc);

        // Calling again immediately claims 0 because NextRunAt moved strictly past now
        var claimedSecond = await processor.ClaimDueSchedulesAsync(now, CancellationToken.None);
        Assert.Equal(0, claimedSecond);

        // Retention purge removes > 90 day logs but preserves recent logs
        var oldLog = new Domain.Entities.ReportDeliveryLogRecord
        {
            Id = "log_old_95d",
            ScheduleId = schedule.Id,
            ScheduleName = schedule.Name,
            ClientId = h.ClientId,
            SiteId = h.SiteId,
            Kind = "Inbuilt",
            Report = "yard/gate-operations",
            Trigger = "SCHEDULED",
            Format = "CSV",
            Status = "SENT",
            StartedAt = DateTimeOffset.UtcNow.AddDays(-95),
            TriggeredBy = "system"
        };
        await h.Db.ReportDeliveryLogs.AddAsync(oldLog);
        await h.Db.SaveChangesAsync();

        var purged = await processor.PurgeExpiredLogsAsync(DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Equal(1, purged);
        Assert.False(await h.Db.ReportDeliveryLogs.AnyAsync(x => x.Id == "log_old_95d"));
        Assert.True(await h.Db.ReportDeliveryLogs.AnyAsync(x => x.ScheduleId == schedule.Id));
    }

    [Fact]
    public void QuerySqlBuilder_BuildsParameterizedRulesAndIgnoresBlankUnfinishedRules()
    {
        var gate = ReportCatalog.TryGetSource("gate")!;
        var parameters = new List<NpgsqlParameter>();
        var rules = new List<ReportRuleDto>
        {
            new("direction", "is", "OUT"),
            new("ocr", "lt", "90"),
            new("container", "contains", ""), // unfinished rule must be ignored
            new("truck", "empty", null),
            new("at", "after", "2026-12-20")
        };

        var sql = NpgsqlReportQueryExecutor.BuildWhereSql(
            gate, Guid.NewGuid(), Guid.NewGuid(), "all", null, null, rules, "Asia/Kolkata", parameters);

        Assert.Contains("LOWER(BTRIM(COALESCE(CAST(", sql);
        Assert.Contains("::numeric < @", sql);
        Assert.Contains("IS NULL OR BTRIM", sql);
        Assert.Contains("COALESCE(e.captured_at, e.received_at) >=", sql);
        // Blank contains rule was ignored -> no ILIKE added
        Assert.DoesNotContain("ILIKE", sql);
    }

    [Fact]
    public void FileGenerator_GeneratesBomSafeCsv_AndValidClosedXmlWorkbook()
    {
        var generator = new ReportFileGenerator();
        var cols = new List<ReportColumnMetaDto>
        {
            new("at", "Created Date / Time", "date"),
            new("container", "Container No", "text"),
            new("ocr", "OCR Confidence", "number")
        };
        var rows = new List<Dictionary<string, object?>>
        {
            new()
            {
                ["at"] = new DateTimeOffset(2026, 12, 23, 4, 0, 0, TimeSpan.Zero), // 09:30 IST
                ["container"] = "=CMD|'/C calc'!A0",
                ["ocr"] = 98.5m
            },
            new()
            {
                ["at"] = new DateTimeOffset(2026, 12, 23, 5, 0, 0, TimeSpan.Zero),
                ["container"] = "MSCU1234567",
                ["ocr"] = -12.5m
            }
        };
        var groups = new List<ReportGroupSummaryDto> { new("IN · 40", 2) };

        var csvFile = generator.Generate("Daily Gate Summary", "csv", cols, rows, groups, "Asia/Kolkata");
        Assert.EndsWith(".csv", csvFile.FileName);
        Assert.Equal("text/csv; charset=utf-8", csvFile.ContentType);
        // Starts with UTF-8 BOM
        Assert.Equal(0xEF, csvFile.Content[0]);
        Assert.Equal(0xBB, csvFile.Content[1]);
        Assert.Equal(0xBF, csvFile.Content[2]);
        var csvText = Encoding.UTF8.GetString(csvFile.Content, 3, csvFile.Content.Length - 3);
        Assert.Contains("'=CMD|", csvText);
        Assert.Contains("2026-12-23 09:30:00", csvText);
        Assert.Contains("-12.5", csvText);

        var xlsxFile = generator.Generate("Daily Gate Summary", "xlsx", cols, rows, groups, "Asia/Kolkata");
        Assert.EndsWith(".xlsx", xlsxFile.FileName);
        using var ms = new MemoryStream(xlsxFile.Content);
        using var wb = new XLWorkbook(ms);
        Assert.True(wb.TryGetWorksheet("Report", out var ws));
        Assert.True(wb.TryGetWorksheet("Summary", out var summaryWs));
        Assert.Equal("Created Date / Time", ws.Cell(1, 1).GetString());
        Assert.False(ws.Cell(2, 2).HasFormula);
        Assert.Equal(XLDataType.Text, ws.Cell(2, 2).DataType);
        Assert.Contains("CMD|'/C calc'!A0", ws.Cell(2, 2).GetString());
        Assert.Equal(98.5, ws.Cell(2, 3).GetDouble(), 2);
        Assert.Equal("IN · 40", summaryWs.Cell(2, 1).GetString());
        Assert.Equal(2, summaryWs.Cell(2, 2).GetValue<int>());
    }

    [Fact]
    public async Task SmtpReportEmailSender_WhenDisabledOrMissingHost_ReturnsFailedResultGracefully()
    {
        var sender = new SmtpReportEmailSender(
            Options.Create(new NotificationOptions { Email = new SmtpNotificationOptions { Enabled = false, Host = "" } }),
            Options.Create(new ReportsWorkerOptions()),
            NullLogger<SmtpReportEmailSender>.Instance);

        var res = await sender.SendReportEmailAsync(
            new ReportEmailMessage(
                "log_1",
                "Test Report",
                "ops@company.com",
                "CSV",
                10,
                "2026-12-23",
                new GeneratedReportFile("test.csv", "text/csv", [1, 2, 3], "csv")),
            CancellationToken.None);

        Assert.False(res.Succeeded);
        Assert.Contains("disabled", res.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class CapturingDispatchQueue : IReportDispatchQueue
    {
        public List<ReportDispatchJob> Jobs { get; } = [];
        public ValueTask EnqueueAsync(ReportDispatchJob job, CancellationToken ct = default)
        {
            Jobs.Add(job);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeReportQueryExecutor : IReportQueryExecutor
    {
        public Guid LastClientId { get; private set; }
        public Guid LastSiteId { get; private set; }

        private static readonly IReadOnlyList<Dictionary<string, object?>> SampleRows =
        [
            new() { ["containerNo"] = "MSCU1234567", ["dwellDays"] = 4.5m },
            new() { ["containerNo"] = "TRLU7654321", ["dwellDays"] = 9.2m }
        ];

        public Task<ReportQueryResultDto> QueryAsync(Guid clientId, Guid siteId, ReportQuerySpec spec, CancellationToken ct = default)
        {
            LastClientId = clientId;
            LastSiteId = siteId;
            return Task.FromResult(new ReportQueryResultDto([], SampleRows, [], 1, 200, SampleRows.Count));
        }

        public Task<IReadOnlyList<Dictionary<string, object?>>> QueryAllForExportAsync(Guid clientId, Guid siteId, ReportQuerySpec spec, int maxRows, CancellationToken ct = default)
        {
            LastClientId = clientId;
            LastSiteId = siteId;
            return Task.FromResult(SampleRows);
        }
    }

    private sealed class FakeReportEmailSender(Func<string, EmailSendAttemptResult> behavior) : IReportEmailSender
    {
        public List<ReportEmailMessage> SentMessages { get; } = [];
        public Func<string, EmailSendAttemptResult> OverrideResult { get; set; } = behavior;

        public Task<EmailSendAttemptResult> SendReportEmailAsync(ReportEmailMessage message, CancellationToken ct = default)
        {
            SentMessages.Add(message);
            return Task.FromResult(OverrideResult(message.RecipientEmail));
        }
    }
}
