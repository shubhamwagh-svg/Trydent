using System.Text.Json;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.Alerts.Application.Reports;

public sealed record UpsertCustomReportRequest(
    string Name,
    string? Description,
    string Source,
    IReadOnlyList<string> Cols,
    string? Period,
    DateTimeOffset? DateFrom,
    DateTimeOffset? DateTo,
    IReadOnlyList<ReportRuleDto>? Rules,
    IReadOnlyList<string>? GroupBys,
    string? Chart,
    string? SortBy,
    bool Asc,
    string? Format,
    string? Schedule,
    IReadOnlyList<string>? Recipients);

public sealed record UpsertScheduleRequest(
    string Name,
    string Kind,
    string Report,
    string Frequency,
    string Time,
    int Day,
    string? Timezone,
    string Format,
    IReadOnlyList<string> Recipients);

public interface IReportManagementService
{
    Task<PagedResult<CustomReportDto>> ListCustomReportsAsync(RequestContext ctx, string? q, string? source, int page, int pageSize, CancellationToken ct);
    Task<CustomReportDto> GetCustomReportAsync(RequestContext ctx, string id, CancellationToken ct);
    Task<CustomReportDto> CreateCustomReportAsync(RequestContext ctx, UpsertCustomReportRequest req, CancellationToken ct);
    Task<CustomReportDto> UpdateCustomReportAsync(RequestContext ctx, string id, UpsertCustomReportRequest req, CancellationToken ct);
    Task DeleteCustomReportAsync(RequestContext ctx, string id, CancellationToken ct);

    Task<PagedResult<ReportScheduleDto>> ListSchedulesAsync(RequestContext ctx, string? q, string? status, string? kind, int page, int pageSize, CancellationToken ct);
    Task<ReportScheduleDto> GetScheduleAsync(RequestContext ctx, string id, CancellationToken ct);
    Task<ReportScheduleDto> CreateScheduleAsync(RequestContext ctx, UpsertScheduleRequest req, CancellationToken ct);
    Task<ReportScheduleDto> UpdateScheduleAsync(RequestContext ctx, string id, UpsertScheduleRequest req, CancellationToken ct);
    Task<ReportScheduleDto> SetScheduleStatusAsync(RequestContext ctx, string id, bool active, CancellationToken ct);
    Task DeleteScheduleAsync(RequestContext ctx, string id, CancellationToken ct);

    Task<RunNowAcceptedDto> TriggerRunNowAsync(RequestContext ctx, string scheduleId, CancellationToken ct);
    Task<PagedResult<ReportDeliveryLogDto>> ListDeliveryLogsAsync(
        RequestContext ctx, string? scheduleId, string? status, string? trigger, string? recipient,
        DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize, CancellationToken ct);
    Task<RetryAcceptedDto> RetryDeliveryLogAsync(RequestContext ctx, string logId, CancellationToken ct);
}

public sealed class ReportManagementService(
    IAlertsDbContext db,
    IReportDispatchQueue? dispatchQueue = null) : IReportManagementService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<PagedResult<CustomReportDto>> ListCustomReportsAsync(
        RequestContext ctx, string? q, string? source, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.CustomReports
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && x.OwnerUserId == ctx.UserId);

        if (!string.IsNullOrWhiteSpace(source))
        {
            var srcNorm = source.Trim().ToLowerInvariant();
            query = query.Where(x => x.Source.ToLower() == srcNorm);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.Name.ToLower().Contains(term) ||
                (x.Description != null && x.Description.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.UpdatedAt)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<CustomReportDto>(items.Select(MapCustomReport).ToList(), page, pageSize, totalCount);
    }

    public async Task<CustomReportDto> GetCustomReportAsync(RequestContext ctx, string id, CancellationToken ct)
    {
        var entity = await db.CustomReports
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && x.OwnerUserId == ctx.UserId, ct)
            ?? throw new NotFoundException($"Custom report '{id}' was not found.");

        return MapCustomReport(entity);
    }

    public async Task<CustomReportDto> CreateCustomReportAsync(RequestContext ctx, UpsertCustomReportRequest req, CancellationToken ct)
    {
        var name = ReportValidation.ValidateCustomReportName(req.Name);
        var sourceDef = ReportValidation.RequireCustomBuilderSource(req.Source);
        var cols = ReportValidation.ValidateAndNormalizeColumns(sourceDef, req.Cols, requireAtLeastOne: true);
        var period = ReportValidation.NormalizePeriod(req.Period);
        var rules = ReportValidation.ValidateRules(sourceDef, req.Rules);
        var groupBys = ReportValidation.ValidateGroupBys(sourceDef, req.GroupBys);
        var chart = ReportValidation.NormalizeChart(req.Chart);
        var format = ReportValidation.NormalizeCustomFormat(req.Format);
        var recipients = ReportValidation.ValidateAndDeduplicateEmails(req.Recipients, requireAtLeastOne: false);
        var sortBy = ResolveSortBy(sourceDef, req.SortBy);

        var nameNorm = name.ToLowerInvariant();
        var duplicateExists = await db.CustomReports
            .AsNoTracking()
            .AnyAsync(x => !x.IsDeleted
                && x.ClientId == ctx.ClientId
                && x.SiteId == ctx.SiteId
                && x.OwnerUserId == ctx.UserId
                && x.Name.ToLower() == nameNorm, ct);
        if (duplicateExists)
        {
            throw new ConflictException($"A custom report named '{name}' already exists for this site and user.");
        }

        var now = DateTimeOffset.UtcNow;
        var entity = new CustomReportRecord
        {
            Id = $"rep_{Guid.NewGuid():N}",
            ClientId = ctx.ClientId,
            SiteId = ctx.SiteId,
            OwnerUserId = ctx.UserId,
            Name = name,
            Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim(),
            Source = sourceDef.SourceId,
            ColsJson = JsonSerializer.Serialize(cols, JsonOptions),
            Period = period,
            DateFrom = req.DateFrom?.ToUniversalTime(),
            DateTo = req.DateTo?.ToUniversalTime(),
            RulesJson = JsonSerializer.Serialize(rules, JsonOptions),
            GroupBysJson = JsonSerializer.Serialize(groupBys, JsonOptions),
            Chart = chart,
            SortBy = sortBy,
            AscOrder = req.Asc,
            Format = format,
            Schedule = string.IsNullOrWhiteSpace(req.Schedule) ? null : req.Schedule.Trim(),
            RecipientsJson = JsonSerializer.Serialize(recipients, JsonOptions),
            CreatedBy = ctx.UserId.ToString("D"),
            CreatedByName = string.IsNullOrWhiteSpace(ctx.UserName) ? ctx.UserId.ToString("D") : ctx.UserName,
            CreatedAt = now,
            UpdatedAt = now,
            IsDeleted = false
        };

        await db.CustomReports.AddAsync(entity, ct);
        await db.SaveChangesAsync(ct);

        return MapCustomReport(entity);
    }

    public async Task<CustomReportDto> UpdateCustomReportAsync(RequestContext ctx, string id, UpsertCustomReportRequest req, CancellationToken ct)
    {
        var entity = await db.CustomReports
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && x.OwnerUserId == ctx.UserId, ct)
            ?? throw new NotFoundException($"Custom report '{id}' was not found.");

        var name = ReportValidation.ValidateCustomReportName(req.Name);
        var sourceDef = ReportValidation.RequireCustomBuilderSource(req.Source);
        var cols = ReportValidation.ValidateAndNormalizeColumns(sourceDef, req.Cols, requireAtLeastOne: true);
        var period = ReportValidation.NormalizePeriod(req.Period);
        var rules = ReportValidation.ValidateRules(sourceDef, req.Rules);
        var groupBys = ReportValidation.ValidateGroupBys(sourceDef, req.GroupBys);
        var chart = ReportValidation.NormalizeChart(req.Chart);
        var format = ReportValidation.NormalizeCustomFormat(req.Format);
        var recipients = ReportValidation.ValidateAndDeduplicateEmails(req.Recipients, requireAtLeastOne: false);
        var sortBy = ResolveSortBy(sourceDef, req.SortBy);

        var nameNorm = name.ToLowerInvariant();
        var duplicateExists = await db.CustomReports
            .AsNoTracking()
            .AnyAsync(x => !x.IsDeleted
                && x.Id != id
                && x.ClientId == ctx.ClientId
                && x.SiteId == ctx.SiteId
                && x.OwnerUserId == ctx.UserId
                && x.Name.ToLower() == nameNorm, ct);
        if (duplicateExists)
        {
            throw new ConflictException($"A custom report named '{name}' already exists for this site and user.");
        }

        entity.Name = name;
        entity.Description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
        entity.Source = sourceDef.SourceId;
        entity.ColsJson = JsonSerializer.Serialize(cols, JsonOptions);
        entity.Period = period;
        entity.DateFrom = req.DateFrom?.ToUniversalTime();
        entity.DateTo = req.DateTo?.ToUniversalTime();
        entity.RulesJson = JsonSerializer.Serialize(rules, JsonOptions);
        entity.GroupBysJson = JsonSerializer.Serialize(groupBys, JsonOptions);
        entity.Chart = chart;
        entity.SortBy = sortBy;
        entity.AscOrder = req.Asc;
        entity.Format = format;
        entity.Schedule = string.IsNullOrWhiteSpace(req.Schedule) ? null : req.Schedule.Trim();
        entity.RecipientsJson = JsonSerializer.Serialize(recipients, JsonOptions);
        entity.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return MapCustomReport(entity);
    }

    public async Task DeleteCustomReportAsync(RequestContext ctx, string id, CancellationToken ct)
    {
        var entity = await db.CustomReports
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && x.OwnerUserId == ctx.UserId, ct)
            ?? throw new NotFoundException($"Custom report '{id}' was not found.");

        entity.IsDeleted = true;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<ReportScheduleDto>> ListSchedulesAsync(
        RequestContext ctx, string? q, string? status, string? kind, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.ReportSchedules
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId);

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (status.Equals("active", StringComparison.OrdinalIgnoreCase)) query = query.Where(x => x.Active);
            else if (status.Equals("paused", StringComparison.OrdinalIgnoreCase)) query = query.Where(x => !x.Active);
            else throw new BadRequestException($"Unsupported status filter '{status}'. Valid values: all, active, paused.");
        }

        if (!string.IsNullOrWhiteSpace(kind) && !kind.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (kind.Equals("Inbuilt", StringComparison.OrdinalIgnoreCase)) query = query.Where(x => x.Kind == "Inbuilt");
            else if (kind.Equals("Custom", StringComparison.OrdinalIgnoreCase)) query = query.Where(x => x.Kind == "Custom");
            else throw new BadRequestException($"Unsupported kind filter '{kind}'. Valid values: all, Inbuilt, Custom.");
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.Name.ToLower().Contains(term) ||
                x.RecipientsJson.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.UpdatedAt)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<ReportScheduleDto>(items.Select(MapSchedule).ToList(), page, pageSize, totalCount);
    }

    public async Task<ReportScheduleDto> GetScheduleAsync(RequestContext ctx, string id, CancellationToken ct)
    {
        var entity = await db.ReportSchedules
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct)
            ?? throw new NotFoundException($"Schedule '{id}' was not found.");

        return MapSchedule(entity);
    }

    public async Task<ReportScheduleDto> CreateScheduleAsync(RequestContext ctx, UpsertScheduleRequest req, CancellationToken ct)
    {
        var name = ReportValidation.ValidateScheduleName(req.Name);
        var (kind, reportKey, reportTitle) = await ResolveScheduleTargetAsync(ctx, req.Kind, req.Report, ct);
        var frequency = ReportValidation.NormalizeFrequency(req.Frequency);
        var (hour, minute) = ReportScheduleCalculator.ParseTimeHhMm(req.Time);
        var timeHhMm = $"{hour:D2}:{minute:D2}";
        var day = ReportValidation.ValidateScheduleDay(frequency, req.Day);
        var timezone = string.IsNullOrWhiteSpace(req.Timezone) ? ReportScheduleCalculator.DefaultTimezone : req.Timezone.Trim();
        ReportScheduleCalculator.ResolveTimeZone(timezone);
        var format = ReportValidation.NormalizeScheduleFormat(req.Format);
        var recipients = ReportValidation.ValidateAndDeduplicateEmails(req.Recipients, requireAtLeastOne: true);

        var now = DateTimeOffset.UtcNow;
        var nextRunAt = ReportScheduleCalculator.ComputeNextRunUtc(frequency, timeHhMm, day, timezone, now);

        var entity = new ReportScheduleRecord
        {
            Id = $"sch_{Guid.NewGuid():N}",
            ClientId = ctx.ClientId,
            SiteId = ctx.SiteId,
            Name = name,
            Kind = kind,
            Report = reportKey,
            ReportName = reportTitle,
            Frequency = frequency,
            TimeHhMm = timeHhMm,
            Day = day,
            Timezone = timezone,
            Format = format,
            RecipientsJson = JsonSerializer.Serialize(recipients, JsonOptions),
            Active = true,
            NextRunAt = nextRunAt,
            CreatedBy = string.IsNullOrWhiteSpace(ctx.UserName) ? ctx.UserId.ToString("D") : ctx.UserName,
            CreatedByUserId = ctx.UserId,
            CreatedAt = now,
            UpdatedAt = now,
            IsDeleted = false
        };

        await db.ReportSchedules.AddAsync(entity, ct);
        await db.SaveChangesAsync(ct);

        return MapSchedule(entity);
    }

    public async Task<ReportScheduleDto> UpdateScheduleAsync(RequestContext ctx, string id, UpsertScheduleRequest req, CancellationToken ct)
    {
        var entity = await db.ReportSchedules
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct)
            ?? throw new NotFoundException($"Schedule '{id}' was not found.");

        var name = ReportValidation.ValidateScheduleName(req.Name);
        var (kind, reportKey, reportTitle) = await ResolveScheduleTargetAsync(ctx, req.Kind, req.Report, ct);
        var frequency = ReportValidation.NormalizeFrequency(req.Frequency);
        var (hour, minute) = ReportScheduleCalculator.ParseTimeHhMm(req.Time);
        var timeHhMm = $"{hour:D2}:{minute:D2}";
        var day = ReportValidation.ValidateScheduleDay(frequency, req.Day);
        var timezone = string.IsNullOrWhiteSpace(req.Timezone) ? ReportScheduleCalculator.DefaultTimezone : req.Timezone.Trim();
        ReportScheduleCalculator.ResolveTimeZone(timezone);
        var format = ReportValidation.NormalizeScheduleFormat(req.Format);
        var recipients = ReportValidation.ValidateAndDeduplicateEmails(req.Recipients, requireAtLeastOne: true);

        var now = DateTimeOffset.UtcNow;
        entity.Name = name;
        entity.Kind = kind;
        entity.Report = reportKey;
        entity.ReportName = reportTitle;
        entity.Frequency = frequency;
        entity.TimeHhMm = timeHhMm;
        entity.Day = day;
        entity.Timezone = timezone;
        entity.Format = format;
        entity.RecipientsJson = JsonSerializer.Serialize(recipients, JsonOptions);
        entity.NextRunAt = entity.Active
            ? ReportScheduleCalculator.ComputeNextRunUtc(frequency, timeHhMm, day, timezone, now)
            : null;
        entity.UpdatedAt = now;

        await db.SaveChangesAsync(ct);
        return MapSchedule(entity);
    }

    public async Task<ReportScheduleDto> SetScheduleStatusAsync(RequestContext ctx, string id, bool active, CancellationToken ct)
    {
        var entity = await db.ReportSchedules
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct)
            ?? throw new NotFoundException($"Schedule '{id}' was not found.");

        var now = DateTimeOffset.UtcNow;
        entity.Active = active;
        entity.NextRunAt = active
            ? ReportScheduleCalculator.ComputeNextRunUtc(entity.Frequency, entity.TimeHhMm, entity.Day, entity.Timezone, now)
            : null;
        entity.UpdatedAt = now;

        await db.SaveChangesAsync(ct);
        return MapSchedule(entity);
    }

    public async Task DeleteScheduleAsync(RequestContext ctx, string id, CancellationToken ct)
    {
        var entity = await db.ReportSchedules
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct)
            ?? throw new NotFoundException($"Schedule '{id}' was not found.");

        entity.IsDeleted = true;
        entity.Active = false;
        entity.NextRunAt = null;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<RunNowAcceptedDto> TriggerRunNowAsync(RequestContext ctx, string scheduleId, CancellationToken ct)
    {
        var schedule = await db.ReportSchedules
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == scheduleId && !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct)
            ?? throw new NotFoundException($"Schedule '{scheduleId}' was not found.");

        var recipients = DeserializeList(schedule.RecipientsJson);
        var now = DateTimeOffset.UtcNow;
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
            Trigger = "MANUAL",
            Format = schedule.Format,
            Status = "PENDING",
            StartedAt = now,
            TriggeredBy = string.IsNullOrWhiteSpace(ctx.UserName) ? ctx.UserId.ToString("D") : ctx.UserName,
            Recipients = recipients.Select(email => new ReportDeliveryRecipientRecord
            {
                Id = Guid.NewGuid(),
                LogId = logId,
                Email = email,
                Status = "PENDING"
            }).ToList()
        };

        await db.ReportDeliveryLogs.AddAsync(log, ct);
        await db.SaveChangesAsync(ct);

        if (dispatchQueue is not null)
        {
            await dispatchQueue.EnqueueAsync(new ReportDispatchJob(logId, schedule.Id), ct);
        }

        return new RunNowAcceptedDto(logId, schedule.Id, "PENDING", now);
    }

    public async Task<PagedResult<ReportDeliveryLogDto>> ListDeliveryLogsAsync(
        RequestContext ctx,
        string? scheduleId,
        string? status,
        string? trigger,
        string? recipient,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.ReportDeliveryLogs
            .AsNoTracking()
            .Include(x => x.Recipients)
            .Where(x => x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId);

        if (!string.IsNullOrWhiteSpace(scheduleId))
        {
            var sid = scheduleId.Trim();
            query = query.Where(x => x.ScheduleId == sid);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToUpperInvariant();
            query = query.Where(x => x.Status == st);
        }

        if (!string.IsNullOrWhiteSpace(trigger))
        {
            var tr = trigger.Trim().ToUpperInvariant();
            query = query.Where(x => x.Trigger == tr);
        }

        if (!string.IsNullOrWhiteSpace(recipient))
        {
            var rec = recipient.Trim().ToLowerInvariant();
            query = query.Where(x => x.Recipients.Any(r => r.Email.ToLower().Contains(rec)));
        }

        if (from.HasValue)
        {
            query = query.Where(x => x.StartedAt >= from.Value.ToUniversalTime());
        }

        if (to.HasValue)
        {
            query = query.Where(x => x.StartedAt <= to.Value.ToUniversalTime());
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.StartedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<ReportDeliveryLogDto>(items.Select(MapDeliveryLog).ToList(), page, pageSize, totalCount);
    }

    public async Task<RetryAcceptedDto> RetryDeliveryLogAsync(RequestContext ctx, string logId, CancellationToken ct)
    {
        var original = await db.ReportDeliveryLogs
            .AsNoTracking()
            .Include(x => x.Recipients)
            .FirstOrDefaultAsync(x => x.Id == logId && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct)
            ?? throw new NotFoundException($"Delivery log '{logId}' was not found.");

        if (original.Status is not ("FAILED" or "PARTIAL"))
        {
            throw new ConflictException($"Only FAILED or PARTIAL delivery logs can be retried (current status: {original.Status}).");
        }

        var schedule = await db.ReportSchedules
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == original.ScheduleId && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct)
            ?? throw new NotFoundException($"Schedule '{original.ScheduleId}' was not found.");

        if (schedule.IsDeleted)
        {
            throw new ConflictException("Cannot retry delivery because the parent schedule has been deleted.");
        }

        var failedEmails = original.Recipients
            .Where(r => r.Status != "SENT")
            .Select(r => r.Email)
            .ToList();

        if (failedEmails.Count == 0)
        {
            failedEmails = DeserializeList(schedule.RecipientsJson).ToList();
        }

        if (failedEmails.Count == 0)
        {
            throw new BadRequestException("No failed recipients are available to retry.");
        }

        var now = DateTimeOffset.UtcNow;
        var retryLogId = $"log_{Guid.NewGuid():N}";
        var retryLog = new ReportDeliveryLogRecord
        {
            Id = retryLogId,
            ScheduleId = original.ScheduleId,
            ScheduleName = original.ScheduleName,
            ClientId = original.ClientId,
            SiteId = original.SiteId,
            Kind = original.Kind,
            Report = original.Report,
            Trigger = "RETRY",
            Format = original.Format,
            Status = "PENDING",
            StartedAt = now,
            RetryCount = original.RetryCount + 1,
            ParentLogId = original.Id,
            TriggeredBy = string.IsNullOrWhiteSpace(ctx.UserName) ? ctx.UserId.ToString("D") : ctx.UserName,
            Recipients = failedEmails.Select(email => new ReportDeliveryRecipientRecord
            {
                Id = Guid.NewGuid(),
                LogId = retryLogId,
                Email = email,
                Status = "PENDING"
            }).ToList()
        };

        await db.ReportDeliveryLogs.AddAsync(retryLog, ct);
        await db.SaveChangesAsync(ct);

        if (dispatchQueue is not null)
        {
            await dispatchQueue.EnqueueAsync(new ReportDispatchJob(retryLogId, schedule.Id, failedEmails), ct);
        }

        return new RetryAcceptedDto(retryLogId, "PENDING");
    }

    private async Task<(string Kind, string ReportKey, string ReportTitle)> ResolveScheduleTargetAsync(
        RequestContext ctx,
        string? rawKind,
        string? rawReport,
        CancellationToken ct)
    {
        var kind = (rawKind ?? string.Empty).Trim();
        var report = (rawReport ?? string.Empty).Trim();

        if (kind.Equals("Inbuilt", StringComparison.OrdinalIgnoreCase))
        {
            var inbuilt = ReportCatalog.TryGetInbuilt(report)
                ?? throw new BadRequestException($"Unsupported inbuilt report '{rawReport}'.");
            return ("Inbuilt", inbuilt.CatalogKey, inbuilt.Title);
        }

        if (kind.Equals("Custom", StringComparison.OrdinalIgnoreCase))
        {
            var custom = await db.CustomReports
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == report && !x.IsDeleted && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct)
                ?? throw new BadRequestException($"Custom report '{rawReport}' was not found for this site.");
            return ("Custom", custom.Id, custom.Name);
        }

        throw new BadRequestException($"Unsupported schedule kind '{rawKind}'. Valid values: Inbuilt, Custom.");
    }

    private static string ResolveSortBy(ReportSourceDefinition source, string? sortBy)
    {
        if (string.IsNullOrWhiteSpace(sortBy))
        {
            return source.DefaultSortKey;
        }

        return source.ColumnMap.TryGetValue(sortBy.Trim(), out var col)
            ? col.Key
            : throw new BadRequestException($"SortBy field '{sortBy}' is not valid for source '{source.SourceId}'.");
    }

    private static CustomReportDto MapCustomReport(CustomReportRecord e) =>
        new(
            e.Id,
            e.Name,
            e.Description,
            e.Source,
            DeserializeList(e.ColsJson),
            e.Period,
            e.DateFrom,
            e.DateTo,
            DeserializeRules(e.RulesJson),
            DeserializeList(e.GroupBysJson),
            e.Chart,
            e.SortBy,
            e.AscOrder,
            e.Format,
            e.Schedule,
            DeserializeList(e.RecipientsJson),
            e.CreatedBy,
            e.CreatedByName,
            e.CreatedAt,
            e.UpdatedAt);

    private static ReportScheduleDto MapSchedule(ReportScheduleRecord e) =>
        new(
            e.Id,
            e.Name,
            e.Kind,
            e.Report,
            e.ReportName,
            e.Frequency,
            e.TimeHhMm,
            e.Day,
            e.Timezone,
            e.Format,
            DeserializeList(e.RecipientsJson),
            e.Active,
            e.LastRunAt,
            e.LastRunStatus,
            e.NextRunAt,
            e.CreatedBy,
            e.CreatedAt,
            e.UpdatedAt);

    internal static ReportDeliveryLogDto MapDeliveryLog(ReportDeliveryLogRecord e) =>
        new(
            e.Id,
            e.ScheduleId,
            e.ScheduleName,
            e.Kind,
            e.Report,
            e.Trigger,
            e.Format,
            e.RowCount,
            e.FileName,
            e.FileSizeBytes,
            e.Status,
            e.MailSent,
            e.SentCount,
            e.FailedCount,
            e.Recipients.OrderBy(r => r.Email).Select(r => new DeliveryRecipientLogDto(
                r.Email, r.Status, r.SentAt, r.ProviderMessageId, r.ErrorMessage)).ToList(),
            e.StartedAt,
            e.CompletedAt,
            e.DurationMs,
            e.ErrorMessage,
            e.RetryCount,
            e.TriggeredBy);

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
