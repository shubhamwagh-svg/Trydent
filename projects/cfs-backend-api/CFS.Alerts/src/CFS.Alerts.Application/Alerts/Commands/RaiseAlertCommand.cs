using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Application.Evaluation;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Entities;
using CFS.Alerts.Domain.Enums;
using CFS.Alerts.Domain.Validation;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CFS.Alerts.Application.Alerts.Commands;

public sealed record RaiseAlertCommand(
    Guid ClientId,
    Guid SiteId,
    string Code,
    string? Title = null,
    string? Description = null,
    AlertLevel? LevelOverride = null,
    string? ContainerNo = null,
    string? TaskId = null,
    string? YardEventId = null,
    string? VisitId = null,
    string? HoldId = null,
    string? ExpectedValue = null,
    string? ActualValue = null,
    string? Location = null,
    string? Gps = null,
    DateTimeOffset? OccurredAt = null,
    string? OperatorId = null,
    string? EquipmentId = null,
    string? DeviceId = null,
    string? UserId = null,
    string? CustomerName = null,
    IReadOnlyList<string>? Images = null,
    IReadOnlyList<string>? Documents = null,
    string? VerificationSummary = null,
    string? SourceService = null,
    string? DeduplicationEntityOverride = null,
    bool DeduplicateBySourceEvent = false,
    DateTimeOffset? EffectiveTriggerAt = null) : IRequest<RaiseAlertResult>;

public sealed record RaiseAlertResult(
    bool Raised,
    bool Deduplicated,
    bool SkippedDisabled,
    AlertDto? Alert);

public sealed class RaiseAlertCommandValidator : AbstractValidator<RaiseAlertCommand>
{
    public RaiseAlertCommandValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty();
        RuleFor(x => x.SiteId).NotEmpty();
        RuleFor(x => x.Code)
            .NotEmpty()
            .Must(code => AlertCatalog.TryGet(code, out _))
            .WithMessage(x => $"Unknown alert code '{x.Code}'.");
    }
}

public sealed class RaiseAlertCommandHandler(
    IAlertsDbContext db,
    IAlertRuleResolver ruleResolver,
    IAlertRealtimeDispatcher realtime,
    INotificationSender notificationSender,
    IAdminDataReader adminDataReader,
    IConfiguration? configuration = null)
    : IRequestHandler<RaiseAlertCommand, RaiseAlertResult>
{
    public async Task<RaiseAlertResult> Handle(RaiseAlertCommand request, CancellationToken ct)
    {
        if (!AlertGenerationToggle.IsEnabled(configuration))
        {
            return new RaiseAlertResult(false, false, true, null);
        }

        var rule = await ruleResolver.ResolveRuleAsync(request.ClientId, request.SiteId, request.Code, ct);
        if (!rule.Enabled)
        {
            return new RaiseAlertResult(false, false, true, null);
        }

        var now = DateTimeOffset.UtcNow;
        var occurredAt = request.OccurredAt ?? now;
        var normalizedContainer = string.IsNullOrWhiteSpace(request.ContainerNo)
            ? null
            : Iso6346CheckDigitValidator.Normalize(request.ContainerNo);

        var dedupKey = BuildDeduplicationKey(
            rule.Definition.Code,
            normalizedContainer,
            request.DeviceId,
            request.EquipmentId,
            request.TaskId,
            request.UserId,
            request.DeduplicationEntityOverride);

        if (request.DeduplicateBySourceEvent)
        {
            var existingForEvent = await db.Alerts
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.ClientId == request.ClientId &&
                    x.SiteId == request.SiteId &&
                    x.DeduplicationKey == dedupKey, ct);

            if (existingForEvent is not null)
            {
                return new RaiseAlertResult(false, true, false, AlertMapper.ToDto(existingForEvent));
            }
        }
        else
        {
            // Rule from PDF p.15:
            // "While the same problem is open for the same container or device, update that alert and its count. Do not create duplicates."
            var existing = await db.Alerts
                .FirstOrDefaultAsync(x =>
                    x.ClientId == request.ClientId &&
                    x.SiteId == request.SiteId &&
                    x.DeduplicationKey == dedupKey &&
                    x.Status != AlertStatus.RESOLVED, ct);

            if (existing is not null)
            {
                existing.OccurrenceCount++;
                existing.LastOccurredAt = occurredAt;
                existing.UpdatedAt = now;

                if (!string.IsNullOrWhiteSpace(request.ActualValue))
                {
                    existing.ActualValue = request.ActualValue.Trim();
                }

                if (!string.IsNullOrWhiteSpace(request.Location))
                {
                    existing.Location = request.Location.Trim();
                }

                if (!string.IsNullOrWhiteSpace(request.Gps))
                {
                    existing.Gps = request.Gps.Trim();
                }

                if (!string.IsNullOrWhiteSpace(request.VerificationSummary))
                {
                    existing.VerificationSummary = request.VerificationSummary.Trim();
                }

                if (request.Images is { Count: > 0 })
                {
                    var mergedImages = AlertMapper.DeserializeStringList(existing.ImagesJson)
                        .Concat(request.Images.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    existing.ImagesJson = AlertMapper.SerializeJson(mergedImages);
                }

                if (request.Documents is { Count: > 0 })
                {
                    var mergedDocs = AlertMapper.DeserializeStringList(existing.DocumentsJson)
                        .Concat(request.Documents.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    existing.DocumentsJson = AlertMapper.SerializeJson(mergedDocs);
                }

                await db.AlertHistory.AddAsync(new AlertHistoryEntry
                {
                    AlertId = existing.Id,
                    ClientId = existing.ClientId,
                    SiteId = existing.SiteId,
                    Action = "DEDUPLICATED",
                    FromStatus = existing.Status.ToString(),
                    ToStatus = existing.Status.ToString(),
                    OldValue = (existing.OccurrenceCount - 1).ToString(),
                    NewValue = existing.OccurrenceCount.ToString(),
                    Details = $"Recurring verified condition detected (occurrence #{existing.OccurrenceCount}). {request.VerificationSummary}".Trim(),
                    PerformedBy = request.SourceService ?? "SYSTEM",
                    PerformedAt = now
                }, ct);

                await db.SaveChangesAsync(ct);

                var updatedDto = AlertMapper.ToDto(existing);
                await realtime.DispatchAlertUpdatedAsync(
                    new AlertRealtimeEventDto("AlertUpdated", existing.ClientId, existing.SiteId, updatedDto),
                    ct);

                return new RaiseAlertResult(false, true, false, updatedDto);
            }
        }

        var seq = await db.NextAlertSequenceAsync(ct);
        var effectiveLevel = request.LevelOverride ?? rule.Level;
        var responseMinutes = request.LevelOverride.HasValue
            ? AlertCatalog.DefaultResponseMinutes(effectiveLevel)
            : rule.ResponseTimeMinutes;
        var dueAt = now.AddMinutes(responseMinutes);

        var alert = new AlertRecord
        {
            AlertNumber = $"ALT-{seq:D6}",
            Code = rule.Definition.Code,
            Module = rule.Definition.Module,
            Level = effectiveLevel,
            Status = AlertStatus.OPEN,
            Title = !string.IsNullOrWhiteSpace(request.Title) ? request.Title.Trim() : rule.Definition.DefaultTitle,
            Description = !string.IsNullOrWhiteSpace(request.Description) ? request.Description.Trim() : rule.Definition.RaiseWhen,
            SystemAction = rule.SystemAction,
            Basis = rule.Definition.Basis,
            ClientId = request.ClientId,
            SiteId = request.SiteId,
            ContainerNo = normalizedContainer,
            TaskId = TrimOrNull(request.TaskId),
            YardEventId = TrimOrNull(request.YardEventId),
            VisitId = TrimOrNull(request.VisitId),
            HoldId = TrimOrNull(request.HoldId),
            ExpectedValue = TrimOrNull(request.ExpectedValue),
            ActualValue = TrimOrNull(request.ActualValue),
            Location = TrimOrNull(request.Location),
            Gps = TrimOrNull(request.Gps),
            OccurredAt = occurredAt,
            RaisedAt = now,
            DueAt = dueAt,
            OperatorId = TrimOrNull(request.OperatorId),
            EquipmentId = TrimOrNull(request.EquipmentId),
            DeviceId = TrimOrNull(request.DeviceId),
            UserId = TrimOrNull(request.UserId),
            CustomerName = TrimOrNull(request.CustomerName),
            ImagesJson = AlertMapper.SerializeJson(request.Images?.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList() ?? []),
            DocumentsJson = AlertMapper.SerializeJson(request.Documents?.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList() ?? []),
            DeduplicationKey = dedupKey,
            OccurrenceCount = 1,
            LastOccurredAt = occurredAt,
            VerificationSummary = TrimOrNull(request.VerificationSummary),
            SourceService = TrimOrNull(request.SourceService) ?? "CFS.Alerts",
            UpdatedAt = now
        };

        // Place System Security Hold if required by PN 120 rule and a container is linked.
        if (rule.Definition.TriggersSystemSecurityHold && !string.IsNullOrWhiteSpace(normalizedContainer))
        {
            var existingHold = await db.SystemSecurityHolds
                .FirstOrDefaultAsync(h =>
                    h.ClientId == request.ClientId &&
                    h.SiteId == request.SiteId &&
                    h.ContainerNo == normalizedContainer &&
                    h.TriggerAlertCode == rule.Definition.Code &&
                    h.Status == SecurityHoldStatus.ACTIVE, ct);

            if (existingHold is not null)
            {
                alert.SecurityHoldId = existingHold.Id;
            }
            else
            {
                var securityHold = new SystemSecurityHold
                {
                    ClientId = request.ClientId,
                    SiteId = request.SiteId,
                    ContainerNo = normalizedContainer,
                    TriggeredByAlertId = alert.Id,
                    TriggeredByAlertNumber = alert.AlertNumber,
                    TriggerAlertCode = rule.Definition.Code,
                    HoldType = rule.SystemAction.Contains("SCAN", StringComparison.OrdinalIgnoreCase)
                        ? "SCAN_HOLD"
                        : "SYSTEM_SECURITY_HOLD",
                    Reason = $"{alert.Title} ({alert.AlertNumber})",
                    Status = SecurityHoldStatus.ACTIVE,
                    PlacedAt = now,
                    PlacedBy = alert.SourceService ?? "SYSTEM"
                };

                await db.SystemSecurityHolds.AddAsync(securityHold, ct);
                alert.SecurityHoldId = securityHold.Id;
            }
        }

        await db.Alerts.AddAsync(alert, ct);
        await db.AlertHistory.AddAsync(new AlertHistoryEntry
        {
            AlertId = alert.Id,
            ClientId = alert.ClientId,
            SiteId = alert.SiteId,
            Action = "RAISED",
            FromStatus = null,
            ToStatus = AlertStatus.OPEN.ToString(),
            OldValue = alert.ExpectedValue,
            NewValue = alert.ActualValue,
            Details = $"Alert {alert.AlertNumber} raised ({alert.Code}, {alert.Level}). System action: {alert.SystemAction}. {alert.VerificationSummary}".Trim(),
            PerformedBy = alert.SourceService ?? "SYSTEM",
            PerformedAt = now
        }, ct);

        await DispatchChannelNotificationsAsync(alert, rule, ct);
        await db.SaveChangesAsync(ct);

        var dto = AlertMapper.ToDto(alert);
        await realtime.DispatchAlertRaisedAsync(
            new AlertRealtimeEventDto("AlertRaised", alert.ClientId, alert.SiteId, dto),
            ct);

        return new RaiseAlertResult(true, false, false, dto);
    }

    private async Task DispatchChannelNotificationsAsync(
        AlertRecord alert,
        EffectiveAlertRule rule,
        CancellationToken ct)
    {
        var subject = $"[{alert.Level}] {alert.AlertNumber}: {alert.Title}";
        var htmlBody = BuildAlertEmailHtml(alert, configuration?["Notifications:PortalBaseUrl"]);
        var plainBody = $"{alert.Description} | Container: {alert.ContainerNo ?? "-"} | Device: {alert.DeviceId ?? "-"} | Action: {alert.SystemAction} | Due: {FormatIstTimestamp(alert.DueAt)}";

        // Always record portal SignalR dispatch
        await db.NotificationDispatchLogs.AddAsync(new NotificationDispatchLog
        {
            AlertId = alert.Id,
            ClientId = alert.ClientId,
            SiteId = alert.SiteId,
            Channel = "portal",
            Recipient = "signalr:site",
            Subject = subject,
            Status = "SENT",
            DispatchedAt = DateTimeOffset.UtcNow
        }, ct);

        var smsEnabled = rule.Channels.Any(c => string.Equals(c, "sms", StringComparison.OrdinalIgnoreCase));
        var roleContacts = rule.NotifyRoles
            ? await adminDataReader.GetRoleUserContactsAsync(alert.ClientId, alert.SiteId, alert.Module, ct)
            : RoleUserContacts.Empty;

        // Resolve email recipients: rule Recipients + (when NotifyRoles is on) module role users + DefaultRecipients, minus ExcludedRecipients.
        var emailRecipients = ResolveEmailRecipients(rule, roleContacts);

        foreach (var email in emailRecipients)
        {
            var result = await notificationSender.SendAsync(
                new NotificationRequest(
                    alert.Id,
                    alert.AlertNumber,
                    alert.ClientId,
                    alert.SiteId,
                    "email",
                    email,
                    subject,
                    htmlBody),
                ct);

            await db.NotificationDispatchLogs.AddAsync(new NotificationDispatchLog
            {
                AlertId = alert.Id,
                ClientId = alert.ClientId,
                SiteId = alert.SiteId,
                Channel = "email",
                Recipient = email,
                Subject = subject,
                Status = result.Status,
                ErrorMessage = result.ErrorMessage,
                DispatchedAt = DateTimeOffset.UtcNow
            }, ct);
        }

        // Dispatch SMS channel when configured on the alert rule: rule Recipients + (when NotifyRoles is on) role users' mobile numbers.
        if (smsEnabled)
        {
            var smsRecipients = ResolveSmsRecipients(rule, roleContacts);
            foreach (var recipient in smsRecipients)
            {
                var result = await notificationSender.SendAsync(
                    new NotificationRequest(
                        alert.Id,
                        alert.AlertNumber,
                        alert.ClientId,
                        alert.SiteId,
                        "sms",
                        recipient,
                        subject,
                        plainBody),
                    ct);

                await db.NotificationDispatchLogs.AddAsync(new NotificationDispatchLog
                {
                    AlertId = alert.Id,
                    ClientId = alert.ClientId,
                    SiteId = alert.SiteId,
                    Channel = "sms",
                    Recipient = recipient,
                    Subject = subject,
                    Status = result.Status,
                    ErrorMessage = result.ErrorMessage,
                    DispatchedAt = DateTimeOffset.UtcNow
                }, ct);
            }
        }
    }

    private IReadOnlyList<string> ResolveEmailRecipients(EffectiveAlertRule rule, RoleUserContacts roleContacts)
    {
        var emails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Explicit email recipients configured on the alert rule (always).
        foreach (var r in rule.Recipients)
        {
            if (!string.IsNullOrWhiteSpace(r) && r.Contains('@'))
            {
                emails.Add(r.Trim());
            }
        }

        // 2. Active site users whose role can open this alert's module (only when NotifyRoles is true).
        if (rule.NotifyRoles)
        {
            foreach (var e in roleContacts.Emails)
            {
                if (!string.IsNullOrWhiteSpace(e) && e.Contains('@'))
                {
                    emails.Add(e.Trim());
                }
            }
        }

        // 3. Configured default alert email recipients (kept as today until decided).
        var defaultRecipients = configuration?.GetSection("Notifications:Email:DefaultRecipients").Get<string[]>();
        if (defaultRecipients is not null)
        {
            foreach (var r in defaultRecipients)
            {
                if (!string.IsNullOrWhiteSpace(r) && r.Contains('@'))
                {
                    emails.Add(r.Trim());
                }
            }
        }

        // 4. Remove any explicitly excluded email recipients (as today).
        var excluded = configuration?.GetSection("Notifications:Email:ExcludedRecipients").Get<string[]>();
        if (excluded is not null)
        {
            foreach (var ex in excluded)
            {
                if (!string.IsNullOrWhiteSpace(ex))
                {
                    emails.Remove(ex.Trim());
                }
            }
        }

        return emails.ToList();
    }

    private static IReadOnlyList<string> ResolveSmsRecipients(EffectiveAlertRule rule, RoleUserContacts roleContacts)
    {
        var recipients = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in rule.Recipients)
        {
            if (!string.IsNullOrWhiteSpace(r))
            {
                recipients.Add(r.Trim());
            }
        }

        if (rule.NotifyRoles)
        {
            foreach (var m in roleContacts.MobileNumbers)
            {
                if (!string.IsNullOrWhiteSpace(m))
                {
                    recipients.Add(m.Trim());
                }
            }
        }

        return recipients.ToList();
    }

    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromMinutes(330), "India Standard Time", "IST");
    }

    internal static string FormatIstTimestamp(DateTimeOffset value)
    {
        var istTime = TimeZoneInfo.ConvertTime(value.ToUniversalTime(), IstTimeZone);
        return $"{istTime:yyyy-MM-dd HH:mm:ss} IST";
    }

    internal static string BuildAlertEmailHtml(AlertRecord alert, string? portalBaseUrl = null)
    {
        static string H(string? s) => System.Net.WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(s) ? "-" : s.Trim());

        var occurredAtIst = FormatIstTimestamp(alert.OccurredAt);
        var dueAtIst = FormatIstTimestamp(alert.DueAt);

        var (accentColor, tintBg, tintBorder, badgeTextColor) = alert.Level switch
        {
            AlertLevel.CRITICAL => ("#dc2626", "#fef2f2", "#fecaca", "#b91c1c"),
            AlertLevel.HIGH => ("#ea580c", "#fff7ed", "#fed7aa", "#c2410c"),
            AlertLevel.MEDIUM => ("#d97706", "#fffbeb", "#fde68a", "#b45309"),
            _ => ("#2563eb", "#eff6ff", "#bfdbfe", "#1d4ed8")
        };

        var (subjectLabel, subjectValue) = !string.IsNullOrWhiteSpace(alert.ContainerNo)
            ? ("Container No", alert.ContainerNo.Trim())
            : !string.IsNullOrWhiteSpace(alert.DeviceId ?? alert.EquipmentId)
                ? ("Device / Equipment", (alert.DeviceId ?? alert.EquipmentId)!.Trim())
                : !string.IsNullOrWhiteSpace(alert.TaskId)
                    ? ("Task ID", alert.TaskId.Trim())
                    : ("Module", alert.Module.ToString());

        var actionDisplay = H(alert.SystemAction.Replace('_', ' '));
        var slaMinutes = Math.Max(1, (int)Math.Round((alert.DueAt - alert.RaisedAt).TotalMinutes));

        var baseUrl = string.IsNullOrWhiteSpace(portalBaseUrl)
            ? "https://smartyard.prosperinfotech.com"
            : portalBaseUrl.Trim().TrimEnd('/');
        var encodedAlertNo = Uri.EscapeDataString(alert.AlertNumber);
        var inspectUrl = H($"{baseUrl}/alerts?alert={encodedAlertNo}");
        var acknowledgeUrl = H($"{baseUrl}/alerts?alert={encodedAlertNo}&action=acknowledge");

        var searchTarget = !string.IsNullOrWhiteSpace(alert.ContainerNo)
            ? alert.ContainerNo.Trim()
            : !string.IsNullOrWhiteSpace(alert.VisitId)
                ? alert.VisitId.Trim()
                : null;
        var containerButtonHtml = searchTarget is not null
            ? $"""
                <a href="{H($"{baseUrl}/gate/visits?search={Uri.EscapeDataString(searchTarget)}")}" style="display:inline-block;background-color:#ffffff;color:#334155;border:1px solid #cbd5e1;text-decoration:none;font-size:13px;font-weight:600;padding:9px 15px;border-radius:8px;">
                  View Visit / Container
                </a>
                """
            : string.Empty;

        var expectedDisplay = H(alert.ExpectedValue);
        var actualHtml = !string.IsNullOrWhiteSpace(alert.ActualValue)
            ? $"""<span style="display:inline-block;background-color:#fef2f2;color:#b91c1c;font-family:Consolas,monospace;font-size:12px;font-weight:600;padding:3px 8px;border-radius:4px;border:1px solid #fecaca;">{H(alert.ActualValue)}</span>"""
            : """<span style="color:#64748b;">-</span>""";

        var verificationText = H(!string.IsNullOrWhiteSpace(alert.VerificationSummary) ? alert.VerificationSummary : alert.Description);

        return $"""
            <!DOCTYPE html>
            <html lang="en">
            <body style="margin:0;padding:24px 12px;background-color:#f1f5f9;font-family:'Segoe UI',-apple-system,BlinkMacSystemFont,Roboto,Arial,sans-serif;color:#0f172a;line-height:1.5;">
              <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="max-width:660px;margin:0 auto;">
                <tr>
                  <td>
                    <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="background-color:#ffffff;border:1px solid #e2e8f0;border-radius:14px;overflow:hidden;">
                      <tr>
                        <td style="background-color:#0f172a;padding:14px 24px;border-bottom:3px solid {accentColor};">
                          <table role="presentation" cellpadding="0" cellspacing="0" width="100%">
                            <tr>
                              <td style="vertical-align:middle;">
                                <span style="display:inline-block;background-color:#1e293b;border:1px solid #334155;color:#f8fafc;font-size:11px;font-weight:700;letter-spacing:0.08em;text-transform:uppercase;padding:4px 10px;border-radius:6px;">
                                  CFS SMARTYARD &bull; ALERTS
                                </span>
                                <span style="display:inline-block;margin-left:8px;color:#94a3b8;font-size:12px;font-weight:600;letter-spacing:0.04em;">
                                  {H(alert.Module.ToString())}
                                </span>
                              </td>
                              <td align="right" style="vertical-align:middle;">
                                <span style="display:inline-block;background-color:{accentColor};color:#ffffff;font-size:11px;font-weight:700;letter-spacing:0.06em;text-transform:uppercase;padding:4px 11px;border-radius:999px;">
                                  &#9679; {H(alert.Level.ToString())} PRIORITY
                                </span>
                              </td>
                            </tr>
                          </table>
                        </td>
                      </tr>
                      <tr>
                        <td style="background-color:{tintBg};padding:20px 24px 18px 24px;border-bottom:1px solid {tintBorder};">
                          <div style="font-size:12px;font-weight:700;color:{badgeTextColor};letter-spacing:0.05em;text-transform:uppercase;margin-bottom:4px;">
                            Alert ID: {H(alert.AlertNumber)} &nbsp;&bull;&nbsp; Status: {H(alert.Status.ToString())} &nbsp;&bull;&nbsp; Occurrence #{alert.OccurrenceCount}
                          </div>
                          <h2 style="margin:0;font-size:20px;line-height:1.3;font-weight:700;color:#0f172a;">
                            {H(alert.Title)}
                          </h2>
                          <p style="margin:6px 0 0 0;font-size:14px;line-height:1.45;color:#475569;">
                            {H(alert.Description)}
                          </p>
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:20px 24px 8px 24px;">
                          <table role="presentation" cellpadding="0" cellspacing="0" width="100%">
                            <tr>
                              <td width="32%" style="background-color:#f8fafc;border:1px solid #e2e8f0;border-radius:10px;padding:12px 14px;vertical-align:top;">
                                <div style="font-size:11px;font-weight:700;color:#64748b;text-transform:uppercase;letter-spacing:0.05em;">{H(subjectLabel)}</div>
                                <div style="margin-top:5px;font-family:Consolas,monospace;font-size:15px;font-weight:700;color:#0f172a;">{H(subjectValue)}</div>
                              </td>
                              <td width="2%"></td>
                              <td width="32%" style="background-color:#fef2f2;border:1px solid #fecaca;border-radius:10px;padding:12px 14px;vertical-align:top;">
                                <div style="font-size:11px;font-weight:700;color:#991b1b;text-transform:uppercase;letter-spacing:0.05em;">System Action</div>
                                <div style="margin-top:5px;font-size:13px;font-weight:700;color:#b91c1c;">{actionDisplay}</div>
                              </td>
                              <td width="2%"></td>
                              <td width="32%" style="background-color:#fffbeb;border:1px solid #fde68a;border-radius:10px;padding:12px 14px;vertical-align:top;">
                                <div style="font-size:11px;font-weight:700;color:#92400e;text-transform:uppercase;letter-spacing:0.05em;">Response SLA Due</div>
                                <div style="margin-top:5px;font-size:13px;font-weight:700;color:#b45309;">{dueAtIst}</div>
                                <div style="font-size:11px;color:#b45309;margin-top:2px;">{slaMinutes}m response SLA</div>
                              </td>
                            </tr>
                          </table>
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:12px 24px 8px 24px;">
                          <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="background-color:#ffffff;border:1px solid #e2e8f0;border-radius:10px;overflow:hidden;">
                            <tr>
                              <td style="padding:10px 14px;background-color:#f8fafc;border-bottom:1px solid #e2e8f0;font-size:11px;font-weight:700;color:#475569;text-transform:uppercase;letter-spacing:0.06em;">
                                Operational Context &amp; Telemetry
                              </td>
                            </tr>
                            <tr>
                              <td style="padding:4px 14px;">
                                <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="font-size:13.5px;">
                                  <tr>
                                    <td style="padding:9px 4px;border-bottom:1px solid #f1f5f9;color:#64748b;font-weight:600;width:155px;">Alert Code</td>
                                    <td style="padding:9px 4px;border-bottom:1px solid #f1f5f9;">
                                      <span style="display:inline-block;background-color:#f1f5f9;color:#0f172a;font-family:Consolas,monospace;font-size:12px;font-weight:700;padding:3px 8px;border-radius:5px;border:1px solid #cbd5e1;">{H(alert.Code)}</span>
                                    </td>
                                  </tr>
                                  <tr>
                                    <td style="padding:9px 4px;border-bottom:1px solid #f1f5f9;color:#64748b;font-weight:600;">Visit / Task / Device</td>
                                    <td style="padding:9px 4px;border-bottom:1px solid #f1f5f9;">
                                      <span style="display:inline-block;background-color:#eff6ff;color:#1d4ed8;font-size:12px;font-weight:600;padding:2px 8px;border-radius:4px;margin-right:4px;">Visit: {H(alert.VisitId)}</span>
                                      <span style="display:inline-block;background-color:#f1f5f9;color:#334155;font-size:12px;font-weight:600;padding:2px 8px;border-radius:4px;margin-right:4px;">Device: {H(alert.DeviceId ?? alert.EquipmentId)}</span>
                                      <span style="display:inline-block;background-color:#f8fafc;color:#64748b;font-size:12px;padding:2px 8px;border-radius:4px;border:1px solid #e2e8f0;">Task: {H(alert.TaskId)}</span>
                                    </td>
                                  </tr>
                                  <tr>
                                    <td style="padding:9px 4px;border-bottom:1px solid #f1f5f9;color:#64748b;font-weight:600;">Location / Slot</td>
                                    <td style="padding:9px 4px;border-bottom:1px solid #f1f5f9;color:#0f172a;font-weight:500;">{H(alert.Location)}</td>
                                  </tr>
                                  <tr>
                                    <td style="padding:9px 4px;border-bottom:1px solid #f1f5f9;color:#64748b;font-weight:600;">Expected &rarr; Actual</td>
                                    <td style="padding:9px 4px;border-bottom:1px solid #f1f5f9;">
                                      <span style="color:#64748b;font-family:Consolas,monospace;font-size:12.5px;">{expectedDisplay}</span>
                                      <span style="color:#94a3b8;padding:0 6px;">&rarr;</span>
                                      {actualHtml}
                                    </td>
                                  </tr>
                                  <tr>
                                    <td style="padding:9px 4px;color:#64748b;font-weight:600;">Occurred At (IST)</td>
                                    <td style="padding:9px 4px;color:#0f172a;font-weight:600;">{occurredAtIst}</td>
                                  </tr>
                                </table>
                              </td>
                            </tr>
                          </table>
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:10px 24px 8px 24px;">
                          <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="background-color:#f8fafc;border-left:4px solid #2563eb;border-top:1px solid #e2e8f0;border-right:1px solid #e2e8f0;border-bottom:1px solid #e2e8f0;border-radius:0 8px 8px 0;">
                            <tr>
                              <td style="padding:11px 14px;">
                                <div style="font-size:11px;font-weight:700;color:#1e40af;text-transform:uppercase;letter-spacing:0.05em;margin-bottom:3px;">
                                  &#10003; Automated Verification Evidence
                                </div>
                                <div style="font-size:13px;line-height:1.45;color:#1e293b;">
                                  {verificationText}
                                </div>
                              </td>
                            </tr>
                          </table>
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:16px 24px 22px 24px;">
                          <table role="presentation" cellpadding="0" cellspacing="0" width="100%">
                            <tr>
                              <td>
                                <a href="{inspectUrl}" style="display:inline-block;background-color:#0f172a;color:#ffffff;text-decoration:none;font-size:13px;font-weight:700;padding:10px 18px;border-radius:8px;margin-right:8px;">
                                  Inspect &amp; Resolve Alert &rarr;
                                </a>
                                <a href="{acknowledgeUrl}" style="display:inline-block;background-color:{tintBg};color:{badgeTextColor};border:1px solid {tintBorder};text-decoration:none;font-size:13px;font-weight:700;padding:9px 15px;border-radius:8px;margin-right:8px;">
                                  Acknowledge
                                </a>
                                {containerButtonHtml}
                              </td>
                            </tr>
                          </table>
                        </td>
                      </tr>
                      <tr>
                        <td style="background-color:#f8fafc;border-top:1px solid #e2e8f0;padding:12px 24px;">
                          <table role="presentation" cellpadding="0" cellspacing="0" width="100%">
                            <tr>
                              <td style="font-size:11.5px;color:#64748b;">
                                <strong>CFS SmartYard Alerts</strong> &bull; Automated real-time operational alert (IST)
                              </td>
                              <td align="right" style="font-size:11.5px;color:#94a3b8;">
                                Source: {H(alert.SourceService ?? "CFS.Alerts")}
                              </td>
                            </tr>
                          </table>
                        </td>
                      </tr>
                    </table>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
    }

    internal static string BuildDeduplicationKey(
        string code,
        string? containerNo,
        string? deviceId,
        string? equipmentId,
        string? taskId,
        string? userId,
        string? entityOverride)
    {
        var entity = !string.IsNullOrWhiteSpace(entityOverride)
            ? entityOverride.Trim().ToUpperInvariant()
            : !string.IsNullOrWhiteSpace(containerNo)
                ? $"C:{containerNo.Trim().ToUpperInvariant()}"
                : !string.IsNullOrWhiteSpace(deviceId)
                    ? $"D:{deviceId.Trim().ToUpperInvariant()}"
                    : !string.IsNullOrWhiteSpace(equipmentId)
                        ? $"E:{equipmentId.Trim().ToUpperInvariant()}"
                        : !string.IsNullOrWhiteSpace(taskId)
                            ? $"T:{taskId.Trim().ToUpperInvariant()}"
                            : !string.IsNullOrWhiteSpace(userId)
                                ? $"U:{userId.Trim().ToUpperInvariant()}"
                                : "SITE";

        return $"{code.Trim().ToUpperInvariant()}|{entity}";
    }

    private static string? TrimOrNull(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
}
