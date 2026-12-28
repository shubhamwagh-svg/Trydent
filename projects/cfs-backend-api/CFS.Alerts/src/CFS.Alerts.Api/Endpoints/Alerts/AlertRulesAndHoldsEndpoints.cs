using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Alerts.Queries;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.DTOs;
using FastEndpoints;
using MediatR;

namespace CFS.Alerts.Api.Endpoints.Alerts;

// ---------------- GET /api/alerts/rules ----------------
public sealed class GetAlertRulesRequest
{
    public string? Module { get; set; }
    public bool IncludeFutureModules { get; set; } = true;
}

public sealed class GetAlertRulesEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<GetAlertRulesRequest, IReadOnlyList<AlertRuleDto>>
{
    public override void Configure()
    {
        Get("api/alerts/rules");
        Policies("alerts.view");
        Tags("Alert Rules");
        Summary(s =>
        {
            s.Summary = "Read alert rule configuration for current site";
            s.Description = "Returns all PN 120 and Proposed rules with site-specific level, threshold, response time, escalation, channels, and recipients.";
        });
    }

    public override async Task HandleAsync(GetAlertRulesRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new GetAlertRulesQuery(c.ClientId, c.SiteId, r.Module, r.IncludeFutureModules), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- PUT /api/alerts/rules ----------------
public sealed class UpdateAlertRulesRequest
{
    public IReadOnlyList<UpdateAlertRuleItem> Rules { get; set; } = [];
}

public sealed class UpdateAlertRulesEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<UpdateAlertRulesRequest, IReadOnlyList<AlertRuleDto>>
{
    public override void Configure()
    {
        Put("api/alerts/rules");
        Policies("alerts.rules.manage|alerts.manage");
        Tags("Alert Rules");
        Summary(s =>
        {
            s.Summary = "Update one or more alert rules for current site";
            s.Description = "Configures level, limit/threshold, response time, escalation target, channels, and recipients per site.";
        });
    }

    public override async Task HandleAsync(UpdateAlertRulesRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new UpdateAlertRulesCommand(c.ClientId, c.SiteId, r.Rules, c.UserName, c.UserId), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- GET /api/alerts/rules/history ----------------
public sealed class GetAlertRuleHistoryRequest
{
    public string? Module { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public string? Q { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

public sealed class GetAlertRuleHistoryEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<GetAlertRuleHistoryRequest, PagedResult<AlertRuleHistoryDto>>
{
    public override void Configure()
    {
        Get("api/alerts/rules/history");
        Policies("alerts.view");
        Tags("Alert Rules");
        Summary(s =>
        {
            s.Summary = "Get alert rule change history for current site";
            s.Description = "Returns saved rule changes (who, when, rule code, module, and what changed), newest first.";
        });
    }

    public override async Task HandleAsync(GetAlertRuleHistoryRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new GetAlertRuleHistoryQuery(c.ClientId, c.SiteId, r.Module, r.Page, r.PageSize, r.From, r.To, r.Q), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- PUT /api/alerts/rules/{code} ----------------
public sealed class UpdateSingleAlertRuleRequest
{
    public string Code { get; set; } = string.Empty;
    public string? Level { get; set; }
    public bool? Enabled { get; set; }
    public double? ThresholdValue { get; set; }
    public string? ThresholdUnit { get; set; }
    public int? ResponseTimeMinutes { get; set; }
    public string? EscalateTo { get; set; }
    public IReadOnlyList<string>? Channels { get; set; }
    public IReadOnlyList<string>? Recipients { get; set; }
    public bool? NotifyRoles { get; set; }
}

public sealed class UpdateSingleAlertRuleEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<UpdateSingleAlertRuleRequest, AlertRuleDto>
{
    public override void Configure()
    {
        Put("api/alerts/rules/{code}");
        Policies("alerts.rules.manage|alerts.manage");
        Tags("Alert Rules");
        Summary(s => s.Summary = "Update a single alert rule by code");
    }

    public override async Task HandleAsync(UpdateSingleAlertRuleRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var item = new UpdateAlertRuleItem(
            r.Code, r.Level, r.Enabled, r.ThresholdValue, r.ThresholdUnit,
            r.ResponseTimeMinutes, r.EscalateTo, r.Channels, r.Recipients, r.NotifyRoles);
        var result = await sender.Send(new UpdateAlertRulesCommand(c.ClientId, c.SiteId, [item], c.UserName, c.UserId), ct);
        await Send.OkAsync(result[0], ct);
    }
}

// ---------------- GET & PUT /api/alerts/settings ----------------
public sealed class GetSiteAlertSettingsEndpoint(ISender sender, IRequestContextAccessor ctx)
    : EndpointWithoutRequest<SiteAlertSettingsDto>
{
    public override void Configure()
    {
        Get("api/alerts/settings");
        Policies("alerts.view");
        Tags("Alert Rules");
        Summary(s => s.Summary = "Get per-site operational alert settings (working hours, holidays, restricted/hold zones, escalation contacts)");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new GetSiteAlertSettingsQuery(c.ClientId, c.SiteId), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class UpdateSiteAlertSettingsRequest
{
    public string? TimeZoneId { get; set; }
    public int? WorkingHoursStart { get; set; }
    public int? WorkingHoursEnd { get; set; }
    public IReadOnlyList<string>? Holidays { get; set; }
    public IReadOnlyList<string>? RestrictedZones { get; set; }
    public IReadOnlyList<string>? HoldZones { get; set; }
    public int? DeviceOfflineTimeoutSeconds { get; set; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? EscalationContacts { get; set; }
}

public sealed class UpdateSiteAlertSettingsEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<UpdateSiteAlertSettingsRequest, SiteAlertSettingsDto>
{
    public override void Configure()
    {
        Put("api/alerts/settings");
        Policies("alerts.rules.manage|alerts.manage");
        Tags("Alert Rules");
        Summary(s => s.Summary = "Update per-site operational alert settings");
    }

    public override async Task HandleAsync(UpdateSiteAlertSettingsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new UpdateSiteAlertSettingsCommand(
            c.ClientId, c.SiteId, r.TimeZoneId, r.WorkingHoursStart, r.WorkingHoursEnd,
            r.Holidays, r.RestrictedZones, r.HoldZones, r.DeviceOfflineTimeoutSeconds,
            r.EscalationContacts, c.UserName), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- System Security Holds ----------------
public sealed class ListSecurityHoldsRequest
{
    public string? ContainerNo { get; set; }
    public string? Status { get; set; }
}

public sealed class ListSecurityHoldsEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<ListSecurityHoldsRequest, IReadOnlyList<SystemSecurityHoldDto>>
{
    public override void Configure()
    {
        Get("api/alerts/holds/security");
        Policies("alerts.view");
        Tags("Security Holds");
        Summary(s => s.Summary = "List System Security Holds placed by alerts (separate from Customs Regulatory Holds)");
    }

    public override async Task HandleAsync(ListSecurityHoldsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new ListSecurityHoldsQuery(c.ClientId, c.SiteId, r.ContainerNo, r.Status), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class ReleaseSecurityHoldRequest
{
    public Guid Id { get; set; }
    public string ReleaseReference { get; set; } = string.Empty;
    public string ReleaseReason { get; set; } = string.Empty;
}

public sealed class ReleaseSecurityHoldEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<ReleaseSecurityHoldRequest, SystemSecurityHoldDto>
{
    public override void Configure()
    {
        Post("api/alerts/holds/security/{id}/release");
        Policies("alerts.security-hold.release|alerts.manage|alerts.view");
        Tags("Security Holds");
        Summary(s =>
        {
            s.Summary = "Release a System Security Hold (designated senior CFS staff only)";
            s.Description = "Enforces senior CFS role check; unauthorized attempts raise HOLD_RELEASE_DENIED (Critical).";
        });
    }

    public override async Task HandleAsync(ReleaseSecurityHoldRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new ReleaseSecurityHoldCommand(
            c.ClientId, c.SiteId, r.Id, r.ReleaseReference, r.ReleaseReason, c.UserId, c.UserName, c.IsSeniorCfsStaff), ct);
        await Send.OkAsync(result, ct);
    }
}
