using System.Text;
using System.Text.Json;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Application.Evaluation;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Entities;
using CFS.Alerts.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.Alerts.Application.Alerts.Queries;

// ---------------- List Alerts ----------------
public sealed record ListAlertsQuery(
    Guid ClientId,
    Guid SiteId,
    int Page = 1,
    int PageSize = 25,
    string? Module = null,
    string? Code = null,
    string? Level = null,
    string? Status = null,
    string? ContainerNo = null,
    string? TaskId = null,
    string? Assignee = null,
    string? DeviceId = null,
    string? EquipmentId = null,
    string? OperatorId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Q = null,
    string? Sort = null,
    IReadOnlyList<string>? OperatorAliases = null) : IRequest<PagedResult<AlertDto>>;

public sealed class ListAlertsQueryHandler(IAlertsDbContext db)
    : IRequestHandler<ListAlertsQuery, PagedResult<AlertDto>>
{
    public async Task<PagedResult<AlertDto>> Handle(ListAlertsQuery r, CancellationToken ct)
    {
        var page = Math.Max(1, r.Page);
        var pageSize = Math.Clamp(r.PageSize, 1, 200);

        var query = ApplyFilters(db.Alerts.AsNoTracking(), r);
        var total = await query.CountAsync(ct);

        query = (r.Sort ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "raised_asc" => query.OrderBy(x => x.RaisedAt),
            "due_asc" => query.OrderBy(x => x.DueAt),
            "level_desc" => query.OrderByDescending(x => x.Level).ThenByDescending(x => x.RaisedAt),
            _ => query.OrderByDescending(x => x.RaisedAt)
        };

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<AlertDto>(items.Select(AlertMapper.ToDto).ToList(), page, pageSize, total);
    }

    internal static IQueryable<AlertRecord> ApplyFilters(IQueryable<AlertRecord> query, ListAlertsQuery r)
    {
        query = query.Where(x => x.ClientId == r.ClientId && x.SiteId == r.SiteId);

        if (!string.IsNullOrWhiteSpace(r.Module) && Enum.TryParse<AlertModule>(r.Module.Trim(), true, out var mod))
        {
            query = query.Where(x => x.Module == mod);
        }

        if (!string.IsNullOrWhiteSpace(r.Code))
        {
            var code = r.Code.Trim().ToUpperInvariant();
            query = query.Where(x => x.Code.ToUpper() == code);
        }

        if (!string.IsNullOrWhiteSpace(r.Level) && Enum.TryParse<AlertLevel>(r.Level.Trim(), true, out var lvl))
        {
            query = query.Where(x => x.Level == lvl);
        }

        if (!string.IsNullOrWhiteSpace(r.Status) && Enum.TryParse<AlertStatus>(r.Status.Trim(), true, out var st))
        {
            query = query.Where(x => x.Status == st);
        }

        if (!string.IsNullOrWhiteSpace(r.ContainerNo))
        {
            var cno = r.ContainerNo.Trim().ToUpperInvariant();
            query = query.Where(x => x.ContainerNo != null && x.ContainerNo.ToUpper().Contains(cno));
        }

        if (!string.IsNullOrWhiteSpace(r.TaskId))
        {
            var tid = r.TaskId.Trim().ToUpperInvariant();
            query = query.Where(x => x.TaskId != null && x.TaskId.ToUpper() == tid);
        }

        if (!string.IsNullOrWhiteSpace(r.Assignee))
        {
            var assignee = r.Assignee.Trim().ToLowerInvariant();
            query = query.Where(x => x.AssignedTo != null && x.AssignedTo.ToLower().Contains(assignee));
        }

        if (!string.IsNullOrWhiteSpace(r.DeviceId))
        {
            var dev = r.DeviceId.Trim().ToUpperInvariant();
            query = query.Where(x => x.DeviceId != null && x.DeviceId.ToUpper() == dev);
        }

        if (!string.IsNullOrWhiteSpace(r.EquipmentId))
        {
            var eq = r.EquipmentId.Trim().ToUpperInvariant();
            query = query.Where(x => x.EquipmentId != null && x.EquipmentId.ToUpper() == eq);
        }

        if (r.OperatorAliases is { Count: > 0 })
        {
            var aliases = r.OperatorAliases
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim().ToUpperInvariant())
                .Distinct()
                .ToList();

            if (aliases.Count == 0)
            {
                query = query.Where(_ => false);
            }
            else
            {
                query = query.Where(x =>
                    (x.OperatorId != null && aliases.Contains(x.OperatorId.ToUpper())) ||
                    (x.AssignedTo != null && aliases.Contains(x.AssignedTo.ToUpper())));
            }
        }
        else if (!string.IsNullOrWhiteSpace(r.OperatorId))
        {
            var op = r.OperatorId.Trim().ToUpperInvariant();
            query = query.Where(x => x.OperatorId != null && x.OperatorId.ToUpper() == op);
        }

        if (r.From.HasValue)
        {
            query = query.Where(x => x.RaisedAt >= r.From.Value);
        }

        if (r.To.HasValue)
        {
            query = query.Where(x => x.RaisedAt <= r.To.Value);
        }

        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var q = r.Q.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.AlertNumber.ToLower().Contains(q) ||
                x.Code.ToLower().Contains(q) ||
                x.Title.ToLower().Contains(q) ||
                x.Description.ToLower().Contains(q) ||
                (x.ContainerNo != null && x.ContainerNo.ToLower().Contains(q)) ||
                (x.DeviceId != null && x.DeviceId.ToLower().Contains(q)) ||
                (x.TaskId != null && x.TaskId.ToLower().Contains(q)));
        }

        return query;
    }
}

// ---------------- Alert Summary ----------------
public sealed record AlertCodeCountDto(string Code, int Total, int Open, int Acknowledged, int InProgress, int Resolved);

public sealed record GetAlertCodeCountsQuery(
    Guid ClientId,
    Guid SiteId,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null) : IRequest<IReadOnlyList<AlertCodeCountDto>>;

public sealed class GetAlertCodeCountsQueryHandler(IAlertsDbContext db)
    : IRequestHandler<GetAlertCodeCountsQuery, IReadOnlyList<AlertCodeCountDto>>
{
    public async Task<IReadOnlyList<AlertCodeCountDto>> Handle(GetAlertCodeCountsQuery r, CancellationToken ct)
    {
        var query = db.Alerts.AsNoTracking().Where(x => x.ClientId == r.ClientId && x.SiteId == r.SiteId);
        if (r.From.HasValue) query = query.Where(x => x.RaisedAt >= r.From.Value);
        if (r.To.HasValue) query = query.Where(x => x.RaisedAt <= r.To.Value);

        var grouped = await query
            .GroupBy(x => new { x.Code, x.Status })
            .Select(g => new { g.Key.Code, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct);

        var byCode = new Dictionary<string, (int Total, int Open, int Ack, int InProg, int Resolved)>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in grouped)
        {
            var cur = byCode.GetValueOrDefault(g.Code);
            cur.Total += g.Count;
            switch (g.Status)
            {
                case AlertStatus.OPEN: cur.Open += g.Count; break;
                case AlertStatus.ACKNOWLEDGED: cur.Ack += g.Count; break;
                case AlertStatus.IN_PROGRESS: cur.InProg += g.Count; break;
                case AlertStatus.RESOLVED: cur.Resolved += g.Count; break;
            }
            byCode[g.Code] = cur;
        }

        return byCode
            .Select(kvp => new AlertCodeCountDto(kvp.Key, kvp.Value.Total, kvp.Value.Open, kvp.Value.Ack, kvp.Value.InProg, kvp.Value.Resolved))
            .ToList();
    }
}

public sealed record GetAlertSummaryQuery(
    Guid ClientId,
    Guid SiteId,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Module = null) : IRequest<AlertSummaryDto>;

public sealed class GetAlertSummaryQueryHandler(IAlertsDbContext db)
    : IRequestHandler<GetAlertSummaryQuery, AlertSummaryDto>
{
    public async Task<AlertSummaryDto> Handle(GetAlertSummaryQuery r, CancellationToken ct)
    {
        var query = db.Alerts.AsNoTracking().Where(x => x.ClientId == r.ClientId && x.SiteId == r.SiteId);
        if (r.From.HasValue) query = query.Where(x => x.RaisedAt >= r.From.Value);
        if (r.To.HasValue) query = query.Where(x => x.RaisedAt <= r.To.Value);
        if (!string.IsNullOrWhiteSpace(r.Module) && Enum.TryParse<AlertModule>(r.Module.Trim(), true, out var mod))
            query = query.Where(x => x.Module == mod);

        var now = DateTimeOffset.UtcNow;

        var grouped = await query
            .GroupBy(x => new
            {
                x.Level,
                x.Status,
                x.Module,
                IsEscalated = x.EscalationLevel > 0,
                IsOverdue = x.DueAt < now
            })
            .Select(g => new
            {
                g.Key.Level,
                g.Key.Status,
                g.Key.Module,
                g.Key.IsEscalated,
                g.Key.IsOverdue,
                Count = g.Count()
            })
            .ToListAsync(ct);

        var byLevel = Enum.GetNames<AlertLevel>().ToDictionary(k => k, _ => 0, StringComparer.OrdinalIgnoreCase);
        var byStatus = Enum.GetNames<AlertStatus>().ToDictionary(k => k, _ => 0, StringComparer.OrdinalIgnoreCase);
        var byModule = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        var open = 0;
        var ack = 0;
        var inProg = 0;
        var resolved = 0;
        var escalated = 0;
        var overdueSla = 0;
        var criticalOpen = 0;

        foreach (var row in grouped)
        {
            var levelKey = row.Level.ToString();
            var statusKey = row.Status.ToString();
            var moduleKey = row.Module.ToString();

            byLevel[levelKey] = byLevel.GetValueOrDefault(levelKey) + row.Count;
            byStatus[statusKey] = byStatus.GetValueOrDefault(statusKey) + row.Count;
            byModule[moduleKey] = byModule.GetValueOrDefault(moduleKey) + row.Count;

            switch (row.Status)
            {
                case AlertStatus.OPEN: open += row.Count; break;
                case AlertStatus.ACKNOWLEDGED: ack += row.Count; break;
                case AlertStatus.IN_PROGRESS: inProg += row.Count; break;
                case AlertStatus.RESOLVED: resolved += row.Count; break;
            }

            if (row.Status != AlertStatus.RESOLVED)
            {
                if (row.IsEscalated) escalated += row.Count;
                if (row.IsOverdue) overdueSla += row.Count;
                if (row.Level == AlertLevel.CRITICAL) criticalOpen += row.Count;
            }
        }

        return new AlertSummaryDto(open, ack, inProg, resolved, escalated, overdueSla, criticalOpen, byLevel, byStatus, byModule);
    }
}

// ---------------- Alert Detail ----------------
public sealed record GetAlertDetailQuery(Guid ClientId, Guid SiteId, string AlertIdOrNumber) : IRequest<AlertDetailDto>;

public sealed class GetAlertDetailQueryHandler(IAlertsDbContext db)
    : IRequestHandler<GetAlertDetailQuery, AlertDetailDto>
{
    public async Task<AlertDetailDto> Handle(GetAlertDetailQuery request, CancellationToken ct)
    {
        var alert = await AlertLookupHelper.FindRequiredAsync(db, request.ClientId, request.SiteId, request.AlertIdOrNumber, ct);

        var notes = await db.AlertNotes.AsNoTracking()
            .Where(x => x.AlertId == alert.Id)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(ct);

        var history = await db.AlertHistory.AsNoTracking()
            .Where(x => x.AlertId == alert.Id)
            .OrderByDescending(x => x.PerformedAt)
            .ToListAsync(ct);

        return new AlertDetailDto(
            AlertMapper.ToDto(alert),
            notes.Select(AlertMapper.ToNoteDto).ToList(),
            history.Select(AlertMapper.ToHistoryDto).ToList());
    }
}

// ---------------- Alert History ----------------
public sealed record GetAlertHistoryQuery(Guid ClientId, Guid SiteId, string AlertIdOrNumber) : IRequest<IReadOnlyList<AlertHistoryDto>>;

public sealed class GetAlertHistoryQueryHandler(IAlertsDbContext db)
    : IRequestHandler<GetAlertHistoryQuery, IReadOnlyList<AlertHistoryDto>>
{
    public async Task<IReadOnlyList<AlertHistoryDto>> Handle(GetAlertHistoryQuery request, CancellationToken ct)
    {
        var alert = await AlertLookupHelper.FindRequiredAsync(db, request.ClientId, request.SiteId, request.AlertIdOrNumber, ct);

        var history = await db.AlertHistory.AsNoTracking()
            .Where(x => x.AlertId == alert.Id)
            .OrderByDescending(x => x.PerformedAt)
            .ToListAsync(ct);

        return history.Select(AlertMapper.ToHistoryDto).ToList();
    }
}

// ---------------- Alert Rules ----------------
public sealed record GetAlertRulesQuery(
    Guid ClientId,
    Guid SiteId,
    string? Module = null,
    bool IncludeFutureModules = true) : IRequest<IReadOnlyList<AlertRuleDto>>;

public sealed class GetAlertRulesQueryHandler(IAlertsDbContext db)
    : IRequestHandler<GetAlertRulesQuery, IReadOnlyList<AlertRuleDto>>
{
    public async Task<IReadOnlyList<AlertRuleDto>> Handle(GetAlertRulesQuery request, CancellationToken ct)
    {
        var overrides = await db.AlertRules.AsNoTracking()
            .Where(x => x.ClientId == request.ClientId && x.SiteId == request.SiteId)
            .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, ct);

        IEnumerable<AlertDefinition> defs = AlertCatalog.All;
        if (!request.IncludeFutureModules)
        {
            defs = defs.Where(d => !d.IsFutureModule);
        }

        if (!string.IsNullOrWhiteSpace(request.Module) && Enum.TryParse<AlertModule>(request.Module.Trim(), true, out var mod))
        {
            defs = defs.Where(d => d.Module == mod);
        }

        return defs.Select(def =>
        {
            overrides.TryGetValue(def.Code, out var cfg);
            return AlertMapper.ToRuleDto(def, cfg);
        }).ToList();
    }
}

// ---------------- Alert Rule History ----------------
public sealed record GetAlertRuleHistoryQuery(
    Guid ClientId,
    Guid SiteId,
    string? Module = null,
    int Page = 1,
    int PageSize = 50,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Q = null) : IRequest<PagedResult<AlertRuleHistoryDto>>;

public sealed class GetAlertRuleHistoryQueryHandler(IAlertsDbContext db)
    : IRequestHandler<GetAlertRuleHistoryQuery, PagedResult<AlertRuleHistoryDto>>
{
    public async Task<PagedResult<AlertRuleHistoryDto>> Handle(GetAlertRuleHistoryQuery request, CancellationToken ct)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 200);

        var query = db.AlertRuleHistory.AsNoTracking()
            .Where(x => x.ClientId == request.ClientId && x.SiteId == request.SiteId);

        if (!string.IsNullOrWhiteSpace(request.Module) && Enum.TryParse<AlertModule>(request.Module.Trim(), true, out var mod))
        {
            query = query.Where(x => x.Module == mod);
        }

        if (request.From.HasValue)
        {
            query = query.Where(x => x.ChangedAt >= request.From.Value);
        }

        if (request.To.HasValue)
        {
            query = query.Where(x => x.ChangedAt < request.To.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var term = request.Q.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.Code.ToLower().Contains(term) ||
                x.ChangedBy.ToLower().Contains(term) ||
                x.ChangesJson.ToLower().Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.ChangedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<AlertRuleHistoryDto>(
            items.Select(AlertMapper.ToRuleHistoryDto).ToList(),
            page,
            pageSize,
            total);
    }
}

// ---------------- Site Alert Action History (Report Tab 6) ----------------
public sealed record ListSiteAlertHistoryQuery(
    Guid ClientId,
    Guid SiteId,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Action = null,
    int Page = 1,
    int PageSize = 25,
    string? Q = null) : IRequest<PagedResult<AlertActionHistoryReportDto>>;

public sealed class ListSiteAlertHistoryQueryHandler(IAlertsDbContext db)
    : IRequestHandler<ListSiteAlertHistoryQuery, PagedResult<AlertActionHistoryReportDto>>
{
    public async Task<PagedResult<AlertActionHistoryReportDto>> Handle(ListSiteAlertHistoryQuery r, CancellationToken ct)
    {
        var page = Math.Max(1, r.Page);
        var pageSize = Math.Clamp(r.PageSize, 1, 100);

        var query = from h in db.AlertHistory.AsNoTracking()
                    join a in db.Alerts.AsNoTracking() on h.AlertId equals a.Id into aj
                    from a in aj.DefaultIfEmpty()
                    where h.ClientId == r.ClientId && h.SiteId == r.SiteId
                    select new
                    {
                        h.Id,
                        h.PerformedAt,
                        AlertNo = a != null ? a.AlertNumber : h.AlertId.ToString(),
                        AlertCode = a != null ? a.Code : null,
                        AlertTitle = a != null ? a.Title : null,
                        ContainerNo = a != null ? a.ContainerNo : null,
                        h.Action,
                        h.FromStatus,
                        h.ToStatus,
                        h.PerformedBy,
                        h.Details
                    };

        if (r.From.HasValue)
        {
            query = query.Where(x => x.PerformedAt >= r.From.Value);
        }

        if (r.To.HasValue)
        {
            query = query.Where(x => x.PerformedAt < r.To.Value);
        }

        if (!string.IsNullOrWhiteSpace(r.Action))
        {
            var actionUpper = r.Action.Trim().ToUpperInvariant();
            query = query.Where(x => x.Action.ToUpper() == actionUpper);
        }

        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var term = r.Q.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.AlertNo.ToLower().Contains(term) ||
                x.Action.ToLower().Contains(term) ||
                x.PerformedBy.ToLower().Contains(term) ||
                x.Details.ToLower().Contains(term) ||
                (x.FromStatus != null && x.FromStatus.ToLower().Contains(term)) ||
                (x.ToStatus != null && x.ToStatus.ToLower().Contains(term)) ||
                (x.AlertCode != null && x.AlertCode.ToLower().Contains(term)) ||
                (x.ContainerNo != null && x.ContainerNo.ToLower().Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(x => x.PerformedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(x => new AlertActionHistoryReportDto(
            x.Id,
            x.PerformedAt,
            x.AlertNo,
            x.Action,
            x.FromStatus,
            x.ToStatus,
            x.PerformedBy,
            x.Details)).ToList();

        return new PagedResult<AlertActionHistoryReportDto>(items, page, pageSize, total);
    }
}

// ---------------- Notification Dispatch Log (Report Tab 7) ----------------
public sealed record ListNotificationLogsQuery(
    Guid ClientId,
    Guid SiteId,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? Channel = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 25,
    string? Q = null) : IRequest<PagedResult<NotificationDispatchLogReportDto>>;

public sealed class ListNotificationLogsQueryHandler(IAlertsDbContext db)
    : IRequestHandler<ListNotificationLogsQuery, PagedResult<NotificationDispatchLogReportDto>>
{
    public async Task<PagedResult<NotificationDispatchLogReportDto>> Handle(ListNotificationLogsQuery r, CancellationToken ct)
    {
        var page = Math.Max(1, r.Page);
        var pageSize = Math.Clamp(r.PageSize, 1, 100);

        var query = from n in db.NotificationDispatchLogs.AsNoTracking()
                    join a in db.Alerts.AsNoTracking() on n.AlertId equals a.Id into aj
                    from a in aj.DefaultIfEmpty()
                    where n.ClientId == r.ClientId && n.SiteId == r.SiteId
                    select new
                    {
                        n.Id,
                        n.DispatchedAt,
                        AlertNo = a != null ? a.AlertNumber : n.AlertId.ToString(),
                        n.Channel,
                        n.Recipient,
                        n.Subject,
                        n.Status,
                        n.ErrorMessage
                    };

        if (r.From.HasValue)
        {
            query = query.Where(x => x.DispatchedAt >= r.From.Value);
        }

        if (r.To.HasValue)
        {
            query = query.Where(x => x.DispatchedAt < r.To.Value);
        }

        if (!string.IsNullOrWhiteSpace(r.Channel))
        {
            var ch = r.Channel.Trim().ToUpperInvariant();
            query = query.Where(x => x.Channel.ToUpper() == ch);
        }

        if (!string.IsNullOrWhiteSpace(r.Status))
        {
            var st = r.Status.Trim().ToUpperInvariant();
            query = query.Where(x => x.Status.ToUpper() == st);
        }

        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var term = r.Q.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.AlertNo.ToLower().Contains(term) ||
                x.Recipient.ToLower().Contains(term) ||
                x.Subject.ToLower().Contains(term) ||
                x.Channel.ToLower().Contains(term) ||
                x.Status.ToLower().Contains(term) ||
                (x.ErrorMessage != null && x.ErrorMessage.ToLower().Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(x => x.DispatchedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(x => new NotificationDispatchLogReportDto(
            x.Id,
            x.DispatchedAt,
            x.AlertNo,
            x.Channel.ToUpperInvariant(),
            x.Recipient,
            x.Subject,
            x.Status.ToUpperInvariant(),
            x.ErrorMessage)).ToList();

        return new PagedResult<NotificationDispatchLogReportDto>(items, page, pageSize, total);
    }
}

// ---------------- Export Alerts for Audit ----------------
public sealed record ExportAlertsQuery(
    Guid ClientId,
    Guid SiteId,
    string Format = "csv",
    string? Module = null,
    string? Code = null,
    string? Level = null,
    string? Status = null,
    string? ContainerNo = null,
    string? TaskId = null,
    string? Assignee = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null) : IRequest<ExportFileResult>;

public sealed record ExportFileResult(byte[] Content, string ContentType, string FileName);

public sealed class ExportAlertsQueryHandler(IAlertsDbContext db)
    : IRequestHandler<ExportAlertsQuery, ExportFileResult>
{
    public async Task<ExportFileResult> Handle(ExportAlertsQuery r, CancellationToken ct)
    {
        var filterQuery = new ListAlertsQuery(
            r.ClientId, r.SiteId, 1, 10000, r.Module, r.Code, r.Level, r.Status,
            r.ContainerNo, r.TaskId, r.Assignee, null, null, null, r.From, r.To, null, "raised_desc");

        var rows = await ListAlertsQueryHandler.ApplyFilters(db.Alerts.AsNoTracking(), filterQuery)
            .OrderByDescending(x => x.RaisedAt)
            .Take(10000)
            .ToListAsync(ct);

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");

        if (string.Equals(r.Format, "json", StringComparison.OrdinalIgnoreCase))
        {
            var dtos = rows.Select(AlertMapper.ToDto).ToList();
            var bytes = JsonSerializer.SerializeToUtf8Bytes(dtos, new JsonSerializerOptions { WriteIndented = true });
            return new ExportFileResult(bytes, "application/json", $"alerts-audit-{stamp}.json");
        }

        var sb = new StringBuilder();
        sb.AppendLine("AlertId,Code,Module,Level,Status,Title,ContainerNo,TaskId,YardEventId,VisitId,HoldId,DeviceId,EquipmentId,OperatorId,ExpectedValue,ActualValue,Location,SystemAction,OccurrenceCount,EscalationLevel,AssignedTo,AcknowledgedBy,AcknowledgedAt,ActionTaken,ClosureReason,ClosedBy,ClosedAt,OccurredAt,RaisedAt,DueAt,VerificationSummary");

        foreach (var a in rows)
        {
            sb.AppendLine(string.Join(",",
                Csv(a.AlertNumber),
                Csv(a.Code),
                Csv(a.Module.ToString()),
                Csv(a.Level.ToString()),
                Csv(a.Status.ToString()),
                Csv(a.Title),
                Csv(a.ContainerNo),
                Csv(a.TaskId),
                Csv(a.YardEventId),
                Csv(a.VisitId),
                Csv(a.HoldId),
                Csv(a.DeviceId),
                Csv(a.EquipmentId),
                Csv(a.OperatorId),
                Csv(a.ExpectedValue),
                Csv(a.ActualValue),
                Csv(a.Location),
                Csv(a.SystemAction),
                a.OccurrenceCount.ToString(),
                a.EscalationLevel.ToString(),
                Csv(a.AssignedTo),
                Csv(a.AcknowledgedBy),
                Csv(a.AcknowledgedAt?.ToString("O")),
                Csv(a.ActionTaken),
                Csv(a.ClosureReason),
                Csv(a.ClosedBy),
                Csv(a.ClosedAt?.ToString("O")),
                Csv(a.OccurredAt.ToString("O")),
                Csv(a.RaisedAt.ToString("O")),
                Csv(a.DueAt.ToString("O")),
                Csv(a.VerificationSummary)));
        }

        return new ExportFileResult(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"alerts-audit-{stamp}.csv");
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var escaped = value.Replace("\"", "\"\"");
        return escaped.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{escaped}\"" : escaped;
    }
}

// ---------------- Site Settings & Security Holds ----------------
public sealed record GetSiteAlertSettingsQuery(Guid ClientId, Guid SiteId) : IRequest<SiteAlertSettingsDto>;

public sealed class GetSiteAlertSettingsQueryHandler(IAlertRuleResolver resolver)
    : IRequestHandler<GetSiteAlertSettingsQuery, SiteAlertSettingsDto>
{
    public async Task<SiteAlertSettingsDto> Handle(GetSiteAlertSettingsQuery r, CancellationToken ct)
    {
        var settings = await resolver.GetOrDefaultSettingsAsync(r.ClientId, r.SiteId, ct);
        return AlertMapper.ToSettingsDto(settings);
    }
}

public sealed record ListSecurityHoldsQuery(
    Guid ClientId,
    Guid SiteId,
    string? ContainerNo = null,
    string? Status = null) : IRequest<IReadOnlyList<SystemSecurityHoldDto>>;

public sealed class ListSecurityHoldsQueryHandler(IAlertsDbContext db)
    : IRequestHandler<ListSecurityHoldsQuery, IReadOnlyList<SystemSecurityHoldDto>>
{
    public async Task<IReadOnlyList<SystemSecurityHoldDto>> Handle(ListSecurityHoldsQuery r, CancellationToken ct)
    {
        var query = db.SystemSecurityHolds.AsNoTracking()
            .Where(x => x.ClientId == r.ClientId && x.SiteId == r.SiteId);

        if (!string.IsNullOrWhiteSpace(r.ContainerNo))
        {
            var cno = r.ContainerNo.Trim().ToUpperInvariant();
            query = query.Where(x => x.ContainerNo.ToUpper().Contains(cno));
        }

        if (!string.IsNullOrWhiteSpace(r.Status) && Enum.TryParse<SecurityHoldStatus>(r.Status.Trim(), true, out var st))
        {
            query = query.Where(x => x.Status == st);
        }

        var holds = await query.OrderByDescending(x => x.PlacedAt).ToListAsync(ct);
        return holds.Select(AlertMapper.ToHoldDto).ToList();
    }
}
