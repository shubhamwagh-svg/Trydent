using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Reports;
using CFS.Alerts.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Alerts.Infrastructure.Reports;

/// <summary>
/// Executes scheduled, manual, and retried report dispatches and updates immutable delivery logs.
/// </summary>
public sealed class ReportDispatchProcessor(
    IAlertsDbContext db,
    IReportQueryExecutor queryExecutor,
    IReportFileGenerator fileGenerator,
    IReportEmailSender emailSender,
    IOptions<ReportsWorkerOptions> workerOptions,
    ILogger<ReportDispatchProcessor> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task ExecuteDeliveryLogAsync(string logId, CancellationToken ct = default)
    {
        var log = await db.ReportDeliveryLogs
            .Include(x => x.Recipients)
            .FirstOrDefaultAsync(x => x.Id == logId, ct);

        if (log is null)
        {
            return;
        }

        if (log.Status != "PENDING")
        {
            return;
        }

        var sw = Stopwatch.StartNew();
        var schedule = await db.ReportSchedules
            .FirstOrDefaultAsync(x => x.Id == log.ScheduleId, ct);

        if (schedule is null || schedule.IsDeleted || (log.Trigger == "SCHEDULED" && !schedule.Active))
        {
            CompleteSkipped(log, schedule, sw.ElapsedMilliseconds, "Schedule is paused or deleted.");
            await db.SaveChangesAsync(ct);
            return;
        }

        var targetRecipients = log.Recipients.Where(r => r.Status == "PENDING").ToList();
        if (targetRecipients.Count == 0)
        {
            CompleteSkipped(log, schedule, sw.ElapsedMilliseconds, "No recipients configured for dispatch.");
            await db.SaveChangesAsync(ct);
            return;
        }

        try
        {
            var opts = workerOptions.Value;
            var maxRows = Math.Clamp(opts.MaxExportRows, 1000, 500_000);
            var maxAttachmentBytes = Math.Max(1024 * 1024, opts.MaxAttachmentBytes);

            var (sourceDef, spec) = await ResolveReportSpecAsync(schedule, ct);
            var cols = ReportValidation.ValidateAndNormalizeColumns(sourceDef, spec.Cols, requireAtLeastOne: false);
            var colMetas = cols.Select(k =>
            {
                var c = sourceDef.ColumnMap[k];
                return new ReportColumnMetaDto(c.Key, c.Label, c.Kind);
            }).ToList();

            var groupSummaries = spec.GroupBys.Count > 0
                ? (await queryExecutor.QueryAsync(schedule.ClientId, schedule.SiteId, spec with { Page = 1, PageSize = 1 }, ct)).Groups
                : null;

            var rows = await queryExecutor.QueryAllForExportAsync(schedule.ClientId, schedule.SiteId, spec, maxRows, ct);
            var exportFormat = schedule.Format.Equals("Excel", StringComparison.OrdinalIgnoreCase) ? "xlsx" : "csv";
            var file = fileGenerator.Generate(schedule.Name, exportFormat, colMetas, rows, groupSummaries, schedule.Timezone);

            if (file.Content.LongLength > maxAttachmentBytes)
            {
                file = CompressToZip(file);
            }

            log.RowCount = rows.Count;
            log.FileName = file.FileName;
            log.FileSizeBytes = file.Content.LongLength;

            if (file.Content.LongLength > maxAttachmentBytes)
            {
                var sizeError = $"Report attachment '{file.FileName}' ({file.Content.LongLength} bytes) exceeds maximum allowed limit ({maxAttachmentBytes} bytes).";
                foreach (var rec in targetRecipients)
                {
                    rec.Status = "FAILED";
                    rec.ErrorMessage = sizeError;
                }
                FinalizeStatus(log, schedule, sw.ElapsedMilliseconds, sizeError);
                await db.SaveChangesAsync(ct);
                return;
            }

            var tz = ReportScheduleCalculator.ResolveTimeZone(schedule.Timezone);
            var dateLabel = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            foreach (var rec in targetRecipients)
            {
                rec.AttemptCount++;
                var sendResult = await emailSender.SendReportEmailAsync(
                    new ReportEmailMessage(
                        log.Id,
                        schedule.Name,
                        rec.Email,
                        schedule.Format,
                        rows.Count,
                        dateLabel,
                        file),
                    ct);

                if (sendResult.Succeeded)
                {
                    rec.Status = "SENT";
                    rec.SentAt = DateTimeOffset.UtcNow;
                    rec.ProviderMessageId = sendResult.ProviderMessageId;
                    rec.ErrorMessage = null;
                }
                else
                {
                    rec.Status = "FAILED";
                    rec.ErrorMessage = sendResult.ErrorMessage;
                }
            }

            FinalizeStatus(log, schedule, sw.ElapsedMilliseconds, errorOverride: null);
            await db.SaveChangesAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Report delivery execution failed for log {LogId} (schedule {ScheduleId}).", log.Id, log.ScheduleId);
            var msg = ex.Message.Length > 1900 ? ex.Message[..1900] : ex.Message;
            foreach (var rec in targetRecipients.Where(r => r.Status == "PENDING"))
            {
                rec.Status = "FAILED";
                rec.ErrorMessage = msg.Length > 950 ? msg[..950] : msg;
            }

            FinalizeStatus(log, schedule, sw.ElapsedMilliseconds, msg);
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<int> ClaimDueSchedulesAsync(DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        var dueSchedules = await db.ReportSchedules
            .Where(x => !x.IsDeleted && x.Active && x.NextRunAt != null && x.NextRunAt <= nowUtc)
            .OrderBy(x => x.NextRunAt)
            .Take(20)
            .ToListAsync(ct);

        var claimedCount = 0;
        var claimedLogIds = new List<string>();

        foreach (var schedule in dueSchedules)
        {
            var slotUtc = schedule.NextRunAt!.Value;
            var anchorUtc = slotUtc > nowUtc ? slotUtc : nowUtc;
            schedule.NextRunAt = ReportScheduleCalculator.ComputeNextRunUtc(
                schedule.Frequency, schedule.TimeHhMm, schedule.Day, schedule.Timezone, anchorUtc);
            schedule.UpdatedAt = DateTimeOffset.UtcNow;

            var recipients = DeserializeList(schedule.RecipientsJson);
            var logId = $"log_{Guid.NewGuid():N}";
            var log = new ReportDeliveryLogRecord
            {
                Id = logId,
                ScheduleId = schedule.Id,
                ScheduleName = schedule.Name,
                ClientId = schedule.ClientId,
                SiteId = schedule.SiteId,
                Kind = schedule.Kind,
                Report = schedule.Report,
                Trigger = "SCHEDULED",
                ScheduledSlotUtc = slotUtc,
                Format = schedule.Format,
                Status = "PENDING",
                StartedAt = DateTimeOffset.UtcNow,
                TriggeredBy = "system",
                Recipients = recipients.Select(email => new ReportDeliveryRecipientRecord
                {
                    Id = Guid.NewGuid(),
                    LogId = logId,
                    Email = email,
                    Status = "PENDING"
                }).ToList()
            };

            try
            {
                await db.ReportDeliveryLogs.AddAsync(log, ct);
                await db.SaveChangesAsync(ct);
                claimedLogIds.Add(logId);
                claimedCount++;
            }
            catch (DbUpdateException ex)
            {
                logger.LogInformation(ex, "Scheduled slot {SlotUtc} for schedule {ScheduleId} was already claimed.", slotUtc, schedule.Id);
                (db as DbContext)?.ChangeTracker.Clear();
            }
        }

        foreach (var logId in claimedLogIds)
        {
            await ExecuteDeliveryLogAsync(logId, ct);
        }

        return claimedCount;
    }

    public async Task<int> PurgeExpiredLogsAsync(DateTimeOffset nowUtc, CancellationToken ct = default)
    {
        var retentionDays = Math.Max(7, workerOptions.Value.RetentionDays);
        var cutoff = nowUtc.AddDays(-retentionDays);

        var expired = await db.ReportDeliveryLogs
            .Where(x => x.StartedAt < cutoff)
            .OrderBy(x => x.StartedAt)
            .Take(500)
            .ToListAsync(ct);

        if (expired.Count == 0)
        {
            return 0;
        }

        db.ReportDeliveryLogs.RemoveRange(expired);
        await db.SaveChangesAsync(ct);
        return expired.Count;
    }

    private async Task<(ReportSourceDefinition SourceDef, ReportQuerySpec Spec)> ResolveReportSpecAsync(
        ReportScheduleRecord schedule,
        CancellationToken ct)
    {
        if (schedule.Kind.Equals("Inbuilt", StringComparison.OrdinalIgnoreCase))
        {
            var inbuilt = ReportCatalog.TryGetInbuilt(schedule.Report)
                ?? throw new InvalidOperationException($"Inbuilt report '{schedule.Report}' is not recognized.");
            var sourceDef = ReportValidation.RequireAnyQueryableSource(inbuilt.SourceId);
            var defaultCols = sourceDef.Columns.Select(c => c.Key).ToArray();
            return (sourceDef, new ReportQuerySpec(
                sourceDef.SourceId,
                defaultCols,
                "all",
                null,
                null,
                [],
                [],
                sourceDef.DefaultSortKey,
                sourceDef.DefaultAsc,
                1,
                500,
                schedule.Timezone));
        }

        var custom = await db.CustomReports
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == schedule.Report && !x.IsDeleted && x.ClientId == schedule.ClientId && x.SiteId == schedule.SiteId, ct)
            ?? throw new InvalidOperationException($"Custom report '{schedule.Report}' was deleted or not found.");

        var customSource = ReportValidation.RequireCustomBuilderSource(custom.Source);
        var cols = DeserializeList(custom.ColsJson);
        var rules = DeserializeRules(custom.RulesJson);
        var groupBys = DeserializeList(custom.GroupBysJson);

        return (customSource, new ReportQuerySpec(
            customSource.SourceId,
            cols,
            custom.Period,
            custom.DateFrom,
            custom.DateTo,
            rules,
            groupBys,
            custom.SortBy,
            custom.AscOrder,
            1,
            500,
            schedule.Timezone));
    }

    private static GeneratedReportFile CompressToZip(GeneratedReportFile file)
    {
        using var zipStream = new MemoryStream();
        using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry(file.FileName, CompressionLevel.Optimal);
            using var entryStream = entry.Open();
            entryStream.Write(file.Content, 0, file.Content.Length);
        }

        return new GeneratedReportFile(
            $"{file.FileName}.zip",
            "application/zip",
            zipStream.ToArray(),
            file.EffectiveFormat,
            WasCompressed: true);
    }

    private static void CompleteSkipped(ReportDeliveryLogRecord log, ReportScheduleRecord? schedule, long elapsedMs, string reason)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var rec in log.Recipients.Where(r => r.Status == "PENDING"))
        {
            rec.Status = "SKIPPED";
        }
        log.Status = "SKIPPED";
        log.MailSent = false;
        log.SentCount = 0;
        log.FailedCount = 0;
        log.CompletedAt = now;
        log.DurationMs = elapsedMs;
        log.ErrorMessage = reason;

        if (schedule is not null)
        {
            schedule.LastRunAt = now;
            schedule.LastRunStatus = "SKIPPED";
        }
    }

    private static void FinalizeStatus(ReportDeliveryLogRecord log, ReportScheduleRecord schedule, long elapsedMs, string? errorOverride)
    {
        var now = DateTimeOffset.UtcNow;
        var total = log.Recipients.Count;
        var sentCount = log.Recipients.Count(r => r.Status == "SENT");
        var failedCount = log.Recipients.Count(r => r.Status == "FAILED");

        string status;
        string? errMsg;
        if (!string.IsNullOrWhiteSpace(errorOverride) && sentCount == 0)
        {
            status = "FAILED";
            errMsg = errorOverride;
        }
        else if (sentCount == total && total > 0)
        {
            status = "SENT";
            errMsg = null;
        }
        else if (sentCount > 0)
        {
            status = "PARTIAL";
            errMsg = $"{failedCount} of {total} recipient emails failed";
        }
        else
        {
            status = "FAILED";
            errMsg = log.Recipients.Select(r => r.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m))
                ?? "All recipient emails failed";
        }

        log.Status = status;
        log.MailSent = sentCount > 0;
        log.SentCount = sentCount;
        log.FailedCount = failedCount;
        log.CompletedAt = now;
        log.DurationMs = elapsedMs;
        log.ErrorMessage = errMsg;

        schedule.LastRunAt = now;
        schedule.LastRunStatus = status;
        schedule.UpdatedAt = now;
    }

    private static IReadOnlyList<string> DeserializeList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static IReadOnlyList<ReportRuleDto> DeserializeRules(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<ReportRuleDto>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }
}
