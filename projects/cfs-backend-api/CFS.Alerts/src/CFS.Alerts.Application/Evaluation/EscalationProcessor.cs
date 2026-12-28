using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Entities;
using CFS.Alerts.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CFS.Alerts.Application.Evaluation;

public interface IEscalationProcessor
{
    Task<int> ProcessOverdueEscalationsAsync(DateTimeOffset? asOfUtc = null, CancellationToken ct = default);
}

/// <summary>
/// Implements automatic SLA escalation:
/// If the response time passes while an alert is still OPEN (not yet acknowledged or resolved),
/// the alert moves to the next management level automatically, logs an immutable history row,
/// dispatches notifications, and broadcasts AlertUpdated over SignalR.
/// Once acknowledged, automatic escalation and escalation emails stop.
/// </summary>
public sealed class EscalationProcessor(
    IAlertsDbContext db,
    IAlertRuleResolver ruleResolver,
    IAlertRealtimeDispatcher realtime,
    INotificationSender notificationSender,
    IAdminDataReader adminDataReader,
    IConfiguration? configuration = null) : IEscalationProcessor
{
    private static readonly string[] EscalationLadder =
    [
        "Module supervisor",
        "Shift supervisor",
        "Operations manager",
        "Senior CFS management"
    ];

    public async Task<int> ProcessOverdueEscalationsAsync(DateTimeOffset? asOfUtc = null, CancellationToken ct = default)
    {
        if (!AlertGenerationToggle.IsEnabled(configuration))
        {
            return 0;
        }

        var now = asOfUtc ?? DateTimeOffset.UtcNow;
        var topTarget = EscalationLadder[^1];

        var overdueAlerts = await db.Alerts
            .Where(a => a.Status == AlertStatus.OPEN
                        && a.AcknowledgedAt == null
                        && a.DueAt <= now
                        && (a.EscalatedTo == null || a.EscalatedTo != topTarget))
            .OrderBy(a => a.DueAt)
            .Take(250)
            .ToListAsync(ct);

        if (overdueAlerts.Count == 0)
        {
            return 0;
        }

        var escalatedCount = 0;

        foreach (var alert in overdueAlerts)
        {
            var rule = await ruleResolver.ResolveRuleAsync(alert.ClientId, alert.SiteId, alert.Code, ct);
            var settings = await ruleResolver.GetOrDefaultSettingsAsync(alert.ClientId, alert.SiteId, ct);
            var contactsMap = AlertMapper.DeserializeContactsMap(settings.EscalationContactsJson);

            var nextEscalationLevel = alert.EscalationLevel + 1;
            var target = ResolveNextEscalationTarget(alert.Level, rule.EscalateTo, nextEscalationLevel);

            alert.EscalationLevel = nextEscalationLevel;
            alert.EscalatedTo = target;
            alert.LastEscalatedAt = now;
            alert.DueAt = now.AddMinutes(Math.Max(1, rule.ResponseTimeMinutes));
            alert.UpdatedAt = now;

            await db.AlertHistory.AddAsync(new AlertHistoryEntry
            {
                AlertId = alert.Id,
                ClientId = alert.ClientId,
                SiteId = alert.SiteId,
                Action = "ESCALATED",
                FromStatus = alert.Status.ToString(),
                ToStatus = alert.Status.ToString(),
                OldValue = $"L{nextEscalationLevel - 1}",
                NewValue = $"L{nextEscalationLevel}: {target}",
                Details = $"Response SLA breached; automatically escalated to {target} (level {nextEscalationLevel}). Next deadline: {alert.DueAt:O}.",
                PerformedBy = "SYSTEM_ESCALATION",
                PerformedAt = now
            }, ct);

            // Dispatch escalation email & SMS using role-aware recipient rules (no logged-in users added).
            var roleContacts = rule.NotifyRoles
                ? await adminDataReader.GetRoleUserContactsAsync(alert.ClientId, alert.SiteId, alert.Module, ct)
                : RoleUserContacts.Empty;
            var defaultEmails = configuration?.GetSection("Notifications:Email:DefaultRecipients").Get<string[]>() ?? [];
            var baseRecipients = contactsMap.TryGetValue(target, out var mapped) && mapped.Count > 0
                ? mapped
                : rule.Recipients.Count > 0
                    ? rule.Recipients
                    : [];
            var excludedEmails = (configuration?.GetSection("Notifications:Email:ExcludedRecipients").Get<string[]>() ?? [])
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(e => e.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var emailRecipients = baseRecipients
                .Where(e => !string.IsNullOrWhiteSpace(e) && e.Contains('@'))
                .Concat(rule.NotifyRoles ? roleContacts.Emails.Where(e => !string.IsNullOrWhiteSpace(e) && e.Contains('@')) : [])
                .Concat(defaultEmails.Where(e => !string.IsNullOrWhiteSpace(e) && e.Contains('@')))
                .Select(e => e.Trim())
                .Where(e => !excludedEmails.Contains(e))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var smsRecipients = baseRecipients
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Concat(rule.NotifyRoles ? roleContacts.MobileNumbers.Where(m => !string.IsNullOrWhiteSpace(m)) : [])
                .Select(r => r.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var channels = alert.Level == AlertLevel.CRITICAL || nextEscalationLevel >= 2
                ? new[] { "email", "sms" }
                : new[] { "email" };

            var subject = $"[ESCALATED L{nextEscalationLevel}] [{alert.Level}] {alert.AlertNumber}: {alert.Title}";
            var body = $"SLA breached for {alert.AlertNumber} ({alert.Code}). Escalated to {target}. Container: {alert.ContainerNo ?? "-"}, Status: {alert.Status}.";

            foreach (var ch in channels)
            {
                var channelRecipients = ch == "sms" ? smsRecipients : emailRecipients;
                foreach (var recipient in channelRecipients)
                {
                    var res = await notificationSender.SendAsync(
                        new NotificationRequest(alert.Id, alert.AlertNumber, alert.ClientId, alert.SiteId, ch, recipient, subject, body),
                        ct);

                    await db.NotificationDispatchLogs.AddAsync(new NotificationDispatchLog
                    {
                        AlertId = alert.Id,
                        ClientId = alert.ClientId,
                        SiteId = alert.SiteId,
                        Channel = ch,
                        Recipient = recipient,
                        Subject = subject,
                        Status = res.Status,
                        ErrorMessage = res.ErrorMessage,
                        DispatchedAt = now
                    }, ct);
                }
            }

            escalatedCount++;
        }

        await db.SaveChangesAsync(ct);

        foreach (var alert in overdueAlerts)
        {
            await realtime.DispatchAlertUpdatedAsync(
                new AlertRealtimeEventDto("AlertUpdated", alert.ClientId, alert.SiteId, AlertMapper.ToDto(alert)),
                ct);
        }

        return escalatedCount;
    }

    internal static string ResolveNextEscalationTarget(AlertLevel level, string configuredInitialTarget, int escalationLevel)
    {
        if (escalationLevel <= 1)
        {
            return !string.IsNullOrWhiteSpace(configuredInitialTarget)
                ? configuredInitialTarget
                : AlertCatalog.DefaultEscalationTarget(level);
        }

        var startIdx = Array.FindIndex(EscalationLadder, x => string.Equals(x, configuredInitialTarget, StringComparison.OrdinalIgnoreCase));
        if (startIdx < 0)
        {
            startIdx = level switch
            {
                AlertLevel.LOW => 0,
                AlertLevel.MEDIUM => 1,
                AlertLevel.HIGH => 2,
                _ => 3
            };
        }

        var idx = Math.Min(EscalationLadder.Length - 1, startIdx + escalationLevel - 1);
        return EscalationLadder[idx];
    }
}
