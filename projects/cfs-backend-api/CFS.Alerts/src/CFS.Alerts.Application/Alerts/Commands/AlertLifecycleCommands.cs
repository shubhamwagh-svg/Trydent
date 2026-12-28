using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Entities;
using CFS.Alerts.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.Alerts.Application.Alerts.Commands;

// ---------------- Acknowledge ----------------
public sealed record AcknowledgeAlertCommand(
    Guid ClientId,
    Guid SiteId,
    string AlertIdOrNumber,
    Guid ActorUserId,
    string ActorName,
    string? Note = null) : IRequest<AlertDto>;

public sealed class AcknowledgeAlertCommandHandler(
    IAlertsDbContext db,
    IAlertRealtimeDispatcher realtime)
    : IRequestHandler<AcknowledgeAlertCommand, AlertDto>
{
    public async Task<AlertDto> Handle(AcknowledgeAlertCommand request, CancellationToken ct)
    {
        var alert = await AlertLookupHelper.FindRequiredAsync(db, request.ClientId, request.SiteId, request.AlertIdOrNumber, ct);
        if (alert.Status == AlertStatus.RESOLVED)
        {
            throw new ConflictException($"Alert '{alert.AlertNumber}' is already resolved and cannot be acknowledged.");
        }

        var now = DateTimeOffset.UtcNow;
        var fromStatus = alert.Status.ToString();

        if (alert.Status == AlertStatus.OPEN)
        {
            alert.Status = AlertStatus.ACKNOWLEDGED;
        }

        alert.AcknowledgedBy = request.ActorName;
        alert.AcknowledgedAt ??= now;
        alert.AssignedTo ??= request.ActorName;
        alert.UpdatedAt = now;

        await db.AlertHistory.AddAsync(new AlertHistoryEntry
        {
            AlertId = alert.Id,
            ClientId = alert.ClientId,
            SiteId = alert.SiteId,
            Action = "ACKNOWLEDGED",
            FromStatus = fromStatus,
            ToStatus = alert.Status.ToString(),
            Details = string.IsNullOrWhiteSpace(request.Note)
                ? $"Alert acknowledged by {request.ActorName}."
                : $"Alert acknowledged by {request.ActorName}: {request.Note.Trim()}",
            PerformedBy = request.ActorName,
            PerformedByUserId = request.ActorUserId,
            PerformedAt = now
        }, ct);

        await db.SaveChangesAsync(ct);

        var dto = AlertMapper.ToDto(alert);
        await realtime.DispatchAlertUpdatedAsync(new("AlertUpdated", alert.ClientId, alert.SiteId, dto), ct);
        return dto;
    }
}

// ---------------- Assign ----------------
public sealed record AssignAlertCommand(
    Guid ClientId,
    Guid SiteId,
    string AlertIdOrNumber,
    string Assignee,
    Guid ActorUserId,
    string ActorName,
    string? Note = null) : IRequest<AlertDto>;

public sealed class AssignAlertCommandValidator : AbstractValidator<AssignAlertCommand>
{
    public AssignAlertCommandValidator()
    {
        RuleFor(x => x.AlertIdOrNumber).NotEmpty();
        RuleFor(x => x.Assignee).NotEmpty().MaximumLength(150);
    }
}

public sealed class AssignAlertCommandHandler(
    IAlertsDbContext db,
    IAlertRealtimeDispatcher realtime)
    : IRequestHandler<AssignAlertCommand, AlertDto>
{
    public async Task<AlertDto> Handle(AssignAlertCommand request, CancellationToken ct)
    {
        var alert = await AlertLookupHelper.FindRequiredAsync(db, request.ClientId, request.SiteId, request.AlertIdOrNumber, ct);
        if (alert.Status == AlertStatus.RESOLVED)
        {
            throw new ConflictException($"Alert '{alert.AlertNumber}' is already resolved and cannot be reassigned.");
        }

        var now = DateTimeOffset.UtcNow;
        var previousAssignee = alert.AssignedTo;
        var fromStatus = alert.Status.ToString();

        alert.AssignedTo = request.Assignee.Trim();
        if (alert.Status == AlertStatus.OPEN)
        {
            alert.Status = AlertStatus.ACKNOWLEDGED;
            alert.AcknowledgedBy ??= request.ActorName;
            alert.AcknowledgedAt ??= now;
        }
        alert.UpdatedAt = now;

        await db.AlertHistory.AddAsync(new AlertHistoryEntry
        {
            AlertId = alert.Id,
            ClientId = alert.ClientId,
            SiteId = alert.SiteId,
            Action = "ASSIGNED",
            FromStatus = fromStatus,
            ToStatus = alert.Status.ToString(),
            OldValue = previousAssignee,
            NewValue = alert.AssignedTo,
            Details = string.IsNullOrWhiteSpace(request.Note)
                ? $"Assigned to {alert.AssignedTo} by {request.ActorName}."
                : $"Assigned to {alert.AssignedTo} by {request.ActorName}: {request.Note.Trim()}",
            PerformedBy = request.ActorName,
            PerformedByUserId = request.ActorUserId,
            PerformedAt = now
        }, ct);

        await db.SaveChangesAsync(ct);

        var dto = AlertMapper.ToDto(alert);
        await realtime.DispatchAlertUpdatedAsync(new("AlertUpdated", alert.ClientId, alert.SiteId, dto), ct);
        return dto;
    }
}

// ---------------- Add Notes / Evidence ----------------
public sealed record AddAlertNoteCommand(
    Guid ClientId,
    Guid SiteId,
    string AlertIdOrNumber,
    string? Text,
    IReadOnlyList<string>? Images,
    IReadOnlyList<string>? Documents,
    Guid ActorUserId,
    string ActorName) : IRequest<AlertDetailDto>;

public sealed class AddAlertNoteCommandValidator : AbstractValidator<AddAlertNoteCommand>
{
    public AddAlertNoteCommandValidator()
    {
        RuleFor(x => x.AlertIdOrNumber).NotEmpty();
        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.Text) || (x.Images?.Count ?? 0) > 0 || (x.Documents?.Count ?? 0) > 0)
            .WithMessage("At least a note text, an image URL, or a document URL must be provided.");
    }
}

public sealed class AddAlertNoteCommandHandler(
    IAlertsDbContext db,
    IAlertRealtimeDispatcher realtime)
    : IRequestHandler<AddAlertNoteCommand, AlertDetailDto>
{
    public async Task<AlertDetailDto> Handle(AddAlertNoteCommand request, CancellationToken ct)
    {
        var alert = await AlertLookupHelper.FindRequiredAsync(db, request.ClientId, request.SiteId, request.AlertIdOrNumber, ct);
        if (alert.Status == AlertStatus.RESOLVED)
        {
            throw new ConflictException($"Alert '{alert.AlertNumber}' is already resolved.");
        }

        var now = DateTimeOffset.UtcNow;
        var fromStatus = alert.Status.ToString();

        var newImages = request.Images?.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList() ?? [];
        var newDocs = request.Documents?.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList() ?? [];

        if (newImages.Count > 0)
        {
            var merged = AlertMapper.DeserializeStringList(alert.ImagesJson)
                .Concat(newImages)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            alert.ImagesJson = AlertMapper.SerializeJson(merged);
        }

        if (newDocs.Count > 0)
        {
            var merged = AlertMapper.DeserializeStringList(alert.DocumentsJson)
                .Concat(newDocs)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            alert.DocumentsJson = AlertMapper.SerializeJson(merged);
        }

        // Lifecycle p.15: "3. In Progress: the user checks it and adds notes or evidence."
        if (alert.Status is AlertStatus.OPEN or AlertStatus.ACKNOWLEDGED)
        {
            alert.Status = AlertStatus.IN_PROGRESS;
            alert.AcknowledgedBy ??= request.ActorName;
            alert.AcknowledgedAt ??= now;
        }
        alert.UpdatedAt = now;

        var note = new AlertNote
        {
            AlertId = alert.Id,
            ClientId = alert.ClientId,
            SiteId = alert.SiteId,
            Text = string.IsNullOrWhiteSpace(request.Text) ? null : request.Text.Trim(),
            ImagesJson = AlertMapper.SerializeJson(newImages),
            DocumentsJson = AlertMapper.SerializeJson(newDocs),
            CreatedBy = request.ActorName,
            CreatedByUserId = request.ActorUserId,
            CreatedAt = now
        };
        await db.AlertNotes.AddAsync(note, ct);

        await db.AlertHistory.AddAsync(new AlertHistoryEntry
        {
            AlertId = alert.Id,
            ClientId = alert.ClientId,
            SiteId = alert.SiteId,
            Action = "NOTE_ADDED",
            FromStatus = fromStatus,
            ToStatus = alert.Status.ToString(),
            Details = BuildNoteSummary(note.Text, newImages.Count, newDocs.Count),
            PerformedBy = request.ActorName,
            PerformedByUserId = request.ActorUserId,
            PerformedAt = now
        }, ct);

        await db.SaveChangesAsync(ct);

        var dto = AlertMapper.ToDto(alert);
        await realtime.DispatchAlertUpdatedAsync(new("AlertUpdated", alert.ClientId, alert.SiteId, dto), ct);

        var notes = await db.AlertNotes.AsNoTracking()
            .Where(x => x.AlertId == alert.Id)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(ct);
        var history = await db.AlertHistory.AsNoTracking()
            .Where(x => x.AlertId == alert.Id)
            .OrderByDescending(x => x.PerformedAt)
            .ToListAsync(ct);

        return new AlertDetailDto(
            dto,
            notes.Select(AlertMapper.ToNoteDto).ToList(),
            history.Select(AlertMapper.ToHistoryDto).ToList());
    }

    private static string BuildNoteSummary(string? text, int imgCount, int docCount)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(text)) parts.Add(text);
        if (imgCount > 0) parts.Add($"{imgCount} image(s) attached");
        if (docCount > 0) parts.Add($"{docCount} document(s) attached");
        return string.Join(" | ", parts);
    }
}

// ---------------- Resolve ----------------
public sealed record ResolveAlertCommand(
    Guid ClientId,
    Guid SiteId,
    string AlertIdOrNumber,
    string ActionTaken,
    string? ClosureReason,
    IReadOnlyList<string>? Images,
    IReadOnlyList<string>? Documents,
    Guid ActorUserId,
    string ActorName) : IRequest<AlertDto>;

public sealed class ResolveAlertCommandValidator : AbstractValidator<ResolveAlertCommand>
{
    public ResolveAlertCommandValidator()
    {
        RuleFor(x => x.AlertIdOrNumber).NotEmpty();
        // PDF p.16: "POST /alerts/{id}/resolve — Close; action taken is mandatory"
        RuleFor(x => x.ActionTaken)
            .NotEmpty()
            .WithMessage("ActionTaken is mandatory to resolve an alert.")
            .MaximumLength(1000);
    }
}

public sealed class ResolveAlertCommandHandler(
    IAlertsDbContext db,
    IAlertRealtimeDispatcher realtime)
    : IRequestHandler<ResolveAlertCommand, AlertDto>
{
    public async Task<AlertDto> Handle(ResolveAlertCommand request, CancellationToken ct)
    {
        var alert = await AlertLookupHelper.FindRequiredAsync(db, request.ClientId, request.SiteId, request.AlertIdOrNumber, ct);
        if (alert.Status == AlertStatus.RESOLVED)
        {
            throw new ConflictException($"Alert '{alert.AlertNumber}' is already resolved.");
        }

        var now = DateTimeOffset.UtcNow;
        var fromStatus = alert.Status.ToString();

        if (request.Images is { Count: > 0 })
        {
            var merged = AlertMapper.DeserializeStringList(alert.ImagesJson)
                .Concat(request.Images.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            alert.ImagesJson = AlertMapper.SerializeJson(merged);
        }

        if (request.Documents is { Count: > 0 })
        {
            var merged = AlertMapper.DeserializeStringList(alert.DocumentsJson)
                .Concat(request.Documents.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            alert.DocumentsJson = AlertMapper.SerializeJson(merged);
        }

        // PDF p.15 Rule: "Closing an alert does not release a hold. The hold has its own approval."
        alert.Status = AlertStatus.RESOLVED;
        alert.ActionTaken = request.ActionTaken.Trim();
        alert.ClosureReason = string.IsNullOrWhiteSpace(request.ClosureReason) ? null : request.ClosureReason.Trim();
        alert.ClosedBy = request.ActorName;
        alert.ClosedAt = now;
        alert.UpdatedAt = now;

        await db.AlertHistory.AddAsync(new AlertHistoryEntry
        {
            AlertId = alert.Id,
            ClientId = alert.ClientId,
            SiteId = alert.SiteId,
            Action = "RESOLVED",
            FromStatus = fromStatus,
            ToStatus = AlertStatus.RESOLVED.ToString(),
            NewValue = alert.ActionTaken,
            Details = $"Alert resolved by {request.ActorName}. Action taken: {alert.ActionTaken}" +
                      (alert.SecurityHoldId.HasValue ? " (Note: linked System Security Hold remains active until separately approved for release.)" : string.Empty),
            PerformedBy = request.ActorName,
            PerformedByUserId = request.ActorUserId,
            PerformedAt = now
        }, ct);

        await db.SaveChangesAsync(ct);

        var dto = AlertMapper.ToDto(alert);
        await realtime.DispatchAlertUpdatedAsync(new("AlertUpdated", alert.ClientId, alert.SiteId, dto), ct);
        return dto;
    }
}

// ---------------- Update Rules ----------------
public sealed record UpdateAlertRuleItem(
    string Code,
    string? Level,
    bool? Enabled,
    double? ThresholdValue,
    string? ThresholdUnit,
    int? ResponseTimeMinutes,
    string? EscalateTo,
    IReadOnlyList<string>? Channels,
    IReadOnlyList<string>? Recipients,
    bool? NotifyRoles = null);

public sealed record UpdateAlertRulesCommand(
    Guid ClientId,
    Guid SiteId,
    IReadOnlyList<UpdateAlertRuleItem> Rules,
    string ActorName,
    Guid? ActorUserId = null) : IRequest<IReadOnlyList<AlertRuleDto>>;

public sealed class UpdateAlertRulesCommandValidator : AbstractValidator<UpdateAlertRulesCommand>
{
    public UpdateAlertRulesCommandValidator()
    {
        RuleFor(x => x.Rules).NotEmpty();
        RuleForEach(x => x.Rules).ChildRules(rule =>
        {
            rule.RuleFor(r => r.Code)
                .NotEmpty()
                .Must(c => AlertCatalog.TryGet(c, out _))
                .WithMessage(r => $"Unknown alert rule code '{r.Code}'.");
            rule.RuleFor(r => r.ResponseTimeMinutes)
                .GreaterThan(0)
                .When(r => r.ResponseTimeMinutes.HasValue);
            rule.RuleFor(r => r.Level)
                .Must(l => Enum.TryParse<AlertLevel>(l, true, out _))
                .When(r => !string.IsNullOrWhiteSpace(r.Level))
                .WithMessage("Level must be CRITICAL, HIGH, MEDIUM, or LOW.");
        });
    }
}

public sealed class UpdateAlertRulesCommandHandler(IAlertsDbContext db)
    : IRequestHandler<UpdateAlertRulesCommand, IReadOnlyList<AlertRuleDto>>
{
    public async Task<IReadOnlyList<AlertRuleDto>> Handle(UpdateAlertRulesCommand request, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var codes = request.Rules.Select(r => AlertCatalog.GetRequired(r.Code).Code).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var existingMap = await db.AlertRules
            .Where(x => x.ClientId == request.ClientId && x.SiteId == request.SiteId && codes.Contains(x.Code))
            .ToDictionaryAsync(x => x.Code, StringComparer.OrdinalIgnoreCase, ct);

        var updated = new List<AlertRuleDto>(request.Rules.Count);

        foreach (var item in request.Rules)
        {
            var def = AlertCatalog.GetRequired(item.Code);
            if (!existingMap.TryGetValue(def.Code, out var cfg))
            {
                cfg = new AlertRuleConfig
                {
                    ClientId = request.ClientId,
                    SiteId = request.SiteId,
                    Code = def.Code,
                    Module = def.Module,
                    Level = def.DefaultLevel,
                    Enabled = true,
                    ThresholdValue = def.DefaultThreshold,
                    ThresholdUnit = def.ThresholdUnit,
                    ResponseTimeMinutes = AlertCatalog.DefaultResponseMinutes(def.DefaultLevel),
                    EscalateTo = AlertCatalog.DefaultEscalationTarget(def.DefaultLevel),
                    ChannelsJson = AlertMapper.SerializeJson(AlertCatalog.DefaultChannels(def.DefaultLevel)),
                    RecipientsJson = "[]",
                    NotifyRoles = false,
                    SystemAction = def.SystemAction
                };
                await db.AlertRules.AddAsync(cfg, ct);
                existingMap[def.Code] = cfg;
            }

            var prevLevel = cfg.Level;
            var prevEnabled = cfg.Enabled;
            var prevThresholdValue = cfg.ThresholdValue;
            var prevThresholdUnit = cfg.ThresholdUnit;
            var prevResponseTimeMinutes = cfg.ResponseTimeMinutes;
            var prevEscalateTo = cfg.EscalateTo;
            var prevChannels = AlertMapper.DeserializeStringList(cfg.ChannelsJson)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim().ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var prevRecipients = AlertMapper.DeserializeStringList(cfg.RecipientsJson)
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => r.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var prevNotifyRoles = cfg.NotifyRoles;

            if (!string.IsNullOrWhiteSpace(item.Level) && Enum.TryParse<AlertLevel>(item.Level, true, out var parsedLevel))
            {
                cfg.Level = parsedLevel;
            }

            if (item.Enabled.HasValue) cfg.Enabled = item.Enabled.Value;
            if (item.ThresholdValue.HasValue) cfg.ThresholdValue = item.ThresholdValue.Value;
            if (!string.IsNullOrWhiteSpace(item.ThresholdUnit)) cfg.ThresholdUnit = item.ThresholdUnit.Trim();
            if (item.ResponseTimeMinutes.HasValue) cfg.ResponseTimeMinutes = item.ResponseTimeMinutes.Value;
            if (!string.IsNullOrWhiteSpace(item.EscalateTo)) cfg.EscalateTo = item.EscalateTo.Trim();
            if (item.Channels is not null)
            {
                var nextChannels = item.Channels
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .Select(c => c.Trim().ToLowerInvariant())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                cfg.ChannelsJson = AlertMapper.SerializeJson(nextChannels);
            }
            if (item.Recipients is not null)
            {
                var nextRecipients = item.Recipients
                    .Where(r => !string.IsNullOrWhiteSpace(r))
                    .Select(r => r.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var prevRecipientSet = prevRecipients.ToHashSet(StringComparer.OrdinalIgnoreCase);
                var nextRecipientSet = nextRecipients.ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (!prevRecipientSet.SetEquals(nextRecipientSet))
                {
                    cfg.RecipientsJson = AlertMapper.SerializeJson(nextRecipients);
                }
            }
            if (item.NotifyRoles.HasValue) cfg.NotifyRoles = item.NotifyRoles.Value;

            var changes = BuildRuleChanges(
                prevLevel, cfg.Level,
                prevEnabled, cfg.Enabled,
                prevThresholdValue, cfg.ThresholdValue,
                prevThresholdUnit, cfg.ThresholdUnit,
                prevResponseTimeMinutes, cfg.ResponseTimeMinutes,
                prevEscalateTo, cfg.EscalateTo,
                prevChannels, AlertMapper.DeserializeStringList(cfg.ChannelsJson),
                prevRecipients, AlertMapper.DeserializeStringList(cfg.RecipientsJson),
                prevNotifyRoles, cfg.NotifyRoles);

            if (changes.Count > 0)
            {
                cfg.UpdatedBy = request.ActorName;
                cfg.UpdatedAt = now;

                await db.AlertRuleHistory.AddAsync(new AlertRuleHistoryEntry
                {
                    ClientId = request.ClientId,
                    SiteId = request.SiteId,
                    Code = cfg.Code,
                    Module = cfg.Module,
                    ChangesJson = AlertMapper.SerializeJson(changes),
                    ChangedBy = request.ActorName,
                    ChangedByUserId = request.ActorUserId,
                    ChangedAt = now
                }, ct);
            }
            else if (string.IsNullOrWhiteSpace(cfg.UpdatedBy))
            {
                cfg.UpdatedBy = request.ActorName;
                cfg.UpdatedAt = now;
            }

            updated.Add(AlertMapper.ToRuleDto(def, cfg));
        }

        await db.SaveChangesAsync(ct);
        return updated;
    }

    private static List<string> BuildRuleChanges(
        AlertLevel prevLevel, AlertLevel nextLevel,
        bool prevEnabled, bool nextEnabled,
        double? prevThresholdValue, double? nextThresholdValue,
        string? prevThresholdUnit, string? nextThresholdUnit,
        int prevResponseMinutes, int nextResponseMinutes,
        string prevEscalateTo, string nextEscalateTo,
        IReadOnlyList<string> prevChannels, IReadOnlyList<string> nextChannels,
        IReadOnlyList<string> prevRecipients, IReadOnlyList<string> nextRecipients,
        bool prevNotifyRoles, bool nextNotifyRoles)
    {
        var changes = new List<string>();

        if (prevEnabled != nextEnabled)
        {
            changes.Add(nextEnabled ? "Alert turned on" : "Alert turned off");
        }

        var prevRecipientSet = prevRecipients.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextRecipientSet = nextRecipients.ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var email in nextRecipients)
        {
            if (!prevRecipientSet.Contains(email))
            {
                changes.Add($"added {email}");
            }
        }

        foreach (var email in prevRecipients)
        {
            if (!nextRecipientSet.Contains(email))
            {
                changes.Add($"removed {email}");
            }
        }

        if (prevNotifyRoles != nextNotifyRoles)
        {
            changes.Add(nextNotifyRoles ? "Role-wise mail turned on" : "Role-wise mail turned off");
        }

        if (prevLevel != nextLevel)
        {
            changes.Add($"Level changed from {prevLevel} to {nextLevel}");
        }

        if (prevThresholdValue != nextThresholdValue)
        {
            changes.Add($"Threshold changed from {prevThresholdValue?.ToString() ?? "none"} to {nextThresholdValue?.ToString() ?? "none"}");
        }

        if (!string.Equals(prevThresholdUnit, nextThresholdUnit, StringComparison.Ordinal))
        {
            changes.Add($"Threshold unit changed from {prevThresholdUnit ?? "none"} to {nextThresholdUnit ?? "none"}");
        }

        if (prevResponseMinutes != nextResponseMinutes)
        {
            changes.Add($"Response time changed from {prevResponseMinutes} to {nextResponseMinutes} min");
        }

        if (!string.Equals(prevEscalateTo, nextEscalateTo, StringComparison.Ordinal))
        {
            changes.Add($"Escalation target changed from {prevEscalateTo} to {nextEscalateTo}");
        }

        var prevChannelSet = prevChannels.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nextChannelSet = nextChannels.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!prevChannelSet.SetEquals(nextChannelSet))
        {
            changes.Add($"Channels changed from [{string.Join(", ", prevChannels)}] to [{string.Join(", ", nextChannels)}]");
        }

        return changes;
    }
}

// ---------------- Update Site Settings ----------------
public sealed record UpdateSiteAlertSettingsCommand(
    Guid ClientId,
    Guid SiteId,
    string? TimeZoneId,
    int? WorkingHoursStart,
    int? WorkingHoursEnd,
    IReadOnlyList<string>? Holidays,
    IReadOnlyList<string>? RestrictedZones,
    IReadOnlyList<string>? HoldZones,
    int? DeviceOfflineTimeoutSeconds,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? EscalationContacts,
    string ActorName) : IRequest<SiteAlertSettingsDto>;

public sealed class UpdateSiteAlertSettingsCommandHandler(IAlertsDbContext db)
    : IRequestHandler<UpdateSiteAlertSettingsCommand, SiteAlertSettingsDto>
{
    public async Task<SiteAlertSettingsDto> Handle(UpdateSiteAlertSettingsCommand request, CancellationToken ct)
    {
        var settings = await db.SiteAlertSettings
            .FirstOrDefaultAsync(x => x.ClientId == request.ClientId && x.SiteId == request.SiteId, ct);

        if (settings is null)
        {
            settings = new SiteAlertSettings
            {
                ClientId = request.ClientId,
                SiteId = request.SiteId
            };
            await db.SiteAlertSettings.AddAsync(settings, ct);
        }

        if (!string.IsNullOrWhiteSpace(request.TimeZoneId)) settings.TimeZoneId = request.TimeZoneId.Trim();
        if (request.WorkingHoursStart is >= 0 and <= 23) settings.WorkingHoursStart = request.WorkingHoursStart.Value;
        if (request.WorkingHoursEnd is >= 0 and <= 23) settings.WorkingHoursEnd = request.WorkingHoursEnd.Value;
        if (request.Holidays is not null) settings.HolidaysJson = AlertMapper.SerializeJson(request.Holidays);
        if (request.RestrictedZones is not null) settings.RestrictedZonesJson = AlertMapper.SerializeJson(request.RestrictedZones);
        if (request.HoldZones is not null) settings.HoldZonesJson = AlertMapper.SerializeJson(request.HoldZones);
        if (request.DeviceOfflineTimeoutSeconds is >= 30 and <= 3600) settings.DeviceOfflineTimeoutSeconds = request.DeviceOfflineTimeoutSeconds.Value;
        if (request.EscalationContacts is not null) settings.EscalationContactsJson = AlertMapper.SerializeJson(request.EscalationContacts);

        settings.UpdatedBy = request.ActorName;
        settings.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return AlertMapper.ToSettingsDto(settings);
    }
}

// ---------------- Release System Security Hold ----------------
public sealed record ReleaseSecurityHoldCommand(
    Guid ClientId,
    Guid SiteId,
    Guid HoldId,
    string ReleaseReference,
    string ReleaseReason,
    Guid ActorUserId,
    string ActorName,
    bool IsSeniorCfsStaff) : IRequest<SystemSecurityHoldDto>;

public sealed class ReleaseSecurityHoldCommandValidator : AbstractValidator<ReleaseSecurityHoldCommand>
{
    public ReleaseSecurityHoldCommandValidator()
    {
        RuleFor(x => x.HoldId).NotEmpty();
        RuleFor(x => x.ReleaseReference).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ReleaseReason).NotEmpty().MaximumLength(500);
    }
}

public sealed class ReleaseSecurityHoldCommandHandler(
    IAlertsDbContext db,
    ISender sender)
    : IRequestHandler<ReleaseSecurityHoldCommand, SystemSecurityHoldDto>
{
    public async Task<SystemSecurityHoldDto> Handle(ReleaseSecurityHoldCommand request, CancellationToken ct)
    {
        var hold = await db.SystemSecurityHolds
            .FirstOrDefaultAsync(x => x.ClientId == request.ClientId && x.SiteId == request.SiteId && x.Id == request.HoldId, ct)
            ?? throw new NotFoundException($"System security hold '{request.HoldId}' was not found.");

        if (!request.IsSeniorCfsStaff)
        {
            await sender.Send(new RaiseAlertCommand(
                ClientId: request.ClientId,
                SiteId: request.SiteId,
                Code: "HOLD_RELEASE_DENIED",
                ContainerNo: hold.ContainerNo,
                HoldId: hold.Id.ToString(),
                UserId: request.ActorUserId.ToString(),
                Description: $"Unauthorised user '{request.ActorName}' attempted to release System Security Hold {hold.Id}.",
                VerificationSummary: "Verified role lacks senior CFS release authority.",
                SourceService: "CFS.Alerts"), ct);

            throw new ForbiddenException("Only designated senior CFS staff may release a System Security Hold.");
        }

        if (hold.Status == SecurityHoldStatus.RELEASED)
        {
            throw new ConflictException($"System security hold '{hold.Id}' is already released.");
        }

        hold.Status = SecurityHoldStatus.RELEASED;
        hold.ReleasedAt = DateTimeOffset.UtcNow;
        hold.ReleasedBy = request.ActorName;
        hold.ReleasedByUserId = request.ActorUserId;
        hold.ReleaseReference = request.ReleaseReference.Trim();
        hold.ReleaseReason = request.ReleaseReason.Trim();

        await db.SaveChangesAsync(ct);

        await sender.Send(new RaiseAlertCommand(
            ClientId: request.ClientId,
            SiteId: request.SiteId,
            Code: "HOLD_RELEASED",
            ContainerNo: hold.ContainerNo,
            HoldId: hold.Id.ToString(),
            UserId: request.ActorUserId.ToString(),
            Description: $"System Security Hold released by {request.ActorName} (Ref: {hold.ReleaseReference}).",
            VerificationSummary: "Verified senior CFS approval reference recorded.",
            SourceService: "CFS.Alerts"), ct);

        return AlertMapper.ToHoldDto(hold);
    }
}

internal static class AlertLookupHelper
{
    public static async Task<AlertRecord> FindRequiredAsync(
        IAlertsDbContext db,
        Guid clientId,
        Guid siteId,
        string idOrNumber,
        CancellationToken ct)
    {
        var trimmed = idOrNumber.Trim();
        AlertRecord? alert;

        if (Guid.TryParse(trimmed, out var guid))
        {
            alert = await db.Alerts.FirstOrDefaultAsync(
                x => x.ClientId == clientId && x.SiteId == siteId && x.Id == guid, ct);
        }
        else
        {
            var upper = trimmed.ToUpperInvariant();
            alert = await db.Alerts.FirstOrDefaultAsync(
                x => x.ClientId == clientId && x.SiteId == siteId && x.AlertNumber.ToUpper() == upper, ct);
        }

        return alert ?? throw new NotFoundException($"Alert '{idOrNumber}' was not found.");
    }
}
