using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts.Queries;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.DTOs;
using FastEndpoints;
using MediatR;

namespace CFS.Alerts.Api.Endpoints.Alerts;

// ---------------- GET /api/alerts ----------------
public sealed class ListAlertsRequest
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Module { get; set; }
    public string? Code { get; set; }
    public string? Level { get; set; }
    public string? Status { get; set; }
    public string? ContainerNo { get; set; }
    public string? TaskId { get; set; }
    public string? Assignee { get; set; }
    public string? DeviceId { get; set; }
    public string? EquipmentId { get; set; }
    public string? OperatorId { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Q { get; set; }
    public string? Sort { get; set; }
}

public sealed class ListAlertsEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<ListAlertsRequest, PagedResult<AlertDto>>
{
    public override void Configure()
    {
        Get("api/alerts");
        Policies("alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "List alerts with paging and filters";
            s.Description = "Filter by module, code, level, status, container, task, assignee, device, equipment, operator, and date range.";
        });
    }

    public override async Task HandleAsync(ListAlertsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        IReadOnlyList<string>? operatorAliases = null;
        if (string.Equals(r.OperatorId?.Trim(), "me", StringComparison.OrdinalIgnoreCase))
        {
            var aliasSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (c.UserId != Guid.Empty) aliasSet.Add(c.UserId.ToString("D"));
            if (!string.IsNullOrWhiteSpace(c.UserName)) aliasSet.Add(c.UserName.Trim());
            if (!string.IsNullOrWhiteSpace(c.Email)) aliasSet.Add(c.Email.Trim());

            var firstName = HttpContext.User.FindFirst("first_name")?.Value
                ?? HttpContext.User.FindFirst(System.Security.Claims.ClaimTypes.GivenName)?.Value;
            var lastName = HttpContext.User.FindFirst("last_name")?.Value
                ?? HttpContext.User.FindFirst(System.Security.Claims.ClaimTypes.Surname)?.Value;
            var fullName = string.Join(" ", new[] { firstName, lastName }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim();
            if (!string.IsNullOrWhiteSpace(fullName)) aliasSet.Add(fullName);

            operatorAliases = aliasSet.ToList();
        }

        var result = await sender.Send(new ListAlertsQuery(
            c.ClientId, c.SiteId, r.Page, r.PageSize, r.Module, r.Code, r.Level, r.Status,
            r.ContainerNo, r.TaskId, r.Assignee, r.DeviceId, r.EquipmentId, r.OperatorId,
            r.From, r.To, r.Q, r.Sort, operatorAliases), ct);

        await Send.OkAsync(result, ct);
    }
}

// ---------------- GET /api/alerts/summary ----------------
public sealed class GetAlertSummaryRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Module { get; set; }
}

public sealed class GetAlertSummaryEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<GetAlertSummaryRequest, AlertSummaryDto>
{
    public override void Configure()
    {
        Get("api/alerts/summary");
        Policies("alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Get alert counts by level, status and module";
            s.Description = "Used by Portal Dashboard, Reports, and Alert overview KPI cards.";
        });
    }

    public override async Task HandleAsync(GetAlertSummaryRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new GetAlertSummaryQuery(c.ClientId, c.SiteId, r.From, r.To, r.Module), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- GET /api/alerts/counts/by-code ----------------
public sealed class GetAlertCodeCountsRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public sealed class GetAlertCodeCountsEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<GetAlertCodeCountsRequest, IReadOnlyList<AlertCodeCountDto>>
{
    public override void Configure()
    {
        Get("api/alerts/counts/by-code");
        Policies("alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Get alert counts grouped by rule code in one query";
            s.Description = "Used by Alert Types screen to avoid per-rule count fan-out.";
        });
    }

    public override async Task HandleAsync(GetAlertCodeCountsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new GetAlertCodeCountsQuery(c.ClientId, c.SiteId, r.From, r.To), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- GET /api/alerts/{id} ----------------
public sealed class GetAlertByIdRequest
{
    public string Id { get; set; } = string.Empty;
}

public sealed class GetAlertDetailEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<GetAlertByIdRequest, AlertDetailDto>
{
    public override void Configure()
    {
        Get("api/alerts/{id}");
        Policies("alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Get full alert record with evidence, notes, and history";
            s.Description = "Accepts either alert number (e.g. ALT-000123) or internal UUID.";
        });
    }

    public override async Task HandleAsync(GetAlertByIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new GetAlertDetailQuery(c.ClientId, c.SiteId, r.Id), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- GET /api/alerts/{id}/history ----------------
public sealed class GetAlertHistoryEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<GetAlertByIdRequest, IReadOnlyList<AlertHistoryDto>>
{
    public override void Configure()
    {
        Get("api/alerts/{id}/history");
        Policies("alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Get immutable alert change history";
            s.Description = "Returns every state change, escalation, note, and resolution entry with actor and timestamp.";
        });
    }

    public override async Task HandleAsync(GetAlertByIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new GetAlertHistoryQuery(c.ClientId, c.SiteId, r.Id), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- GET /api/alerts/export ----------------
public sealed class ExportAlertsRequest
{
    public string Format { get; set; } = "csv";
    public string? Module { get; set; }
    public string? Code { get; set; }
    public string? Level { get; set; }
    public string? Status { get; set; }
    public string? ContainerNo { get; set; }
    public string? TaskId { get; set; }
    public string? Assignee { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
}

public sealed class ExportAlertsEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<ExportAlertsRequest>
{
    public override void Configure()
    {
        Get("api/alerts/export");
        Policies("alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Export alerts for JNCH PN 120 audit";
            s.Description = "Downloads filtered alerts as CSV (default) or JSON.";
        });
    }

    public override async Task HandleAsync(ExportAlertsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var file = await sender.Send(new ExportAlertsQuery(
            c.ClientId, c.SiteId, r.Format, r.Module, r.Code, r.Level, r.Status,
            r.ContainerNo, r.TaskId, r.Assignee, r.From, r.To), ct);

        await Send.BytesAsync(file.Content, file.FileName, file.ContentType, cancellation: ct);
    }
}

// ---------------- GET /api/alerts/history ----------------
public sealed class ListSiteAlertHistoryRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Action { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Q { get; set; }
}

public sealed class ListSiteAlertHistoryEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<ListSiteAlertHistoryRequest, PagedResult<AlertActionHistoryReportDto>>
{
    public override void Configure()
    {
        Get("api/alerts/history");
        Policies("alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Get site-wide alert action history for System & Audit reports";
            s.Description = "Returns paged alert status/action audit entries for the active site, newest first.";
        });
    }

    public override async Task HandleAsync(ListSiteAlertHistoryRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(
            new ListSiteAlertHistoryQuery(c.ClientId, c.SiteId, r.From, r.To, r.Action, r.Page, r.PageSize, r.Q),
            ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- GET /api/alerts/notifications/log ----------------
public sealed class ListNotificationLogsRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Channel { get; set; }
    public string? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Q { get; set; }
}

public sealed class ListNotificationLogsEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<ListNotificationLogsRequest, PagedResult<NotificationDispatchLogReportDto>>
{
    public override void Configure()
    {
        Get("api/alerts/notifications/log");
        Policies("alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Get email and SMS notification dispatch logs for current site";
            s.Description = "Returns paged email/SMS/portal dispatch log entries with status, recipient, subject, and error reason, newest first.";
        });
    }

    public override async Task HandleAsync(ListNotificationLogsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(
            new ListNotificationLogsQuery(c.ClientId, c.SiteId, r.From, r.To, r.Channel, r.Status, r.Page, r.PageSize, r.Q),
            ct);
        await Send.OkAsync(result, ct);
    }
}
