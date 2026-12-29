using System.Text.Json;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Entities;

namespace CFS.Alerts.Application.Alerts;

public static class AlertMapper
{
    public static IReadOnlyList<string> DeserializeStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> DeserializeContactsMap(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json);
            if (raw is null)
            {
                return new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
            }

            return raw.ToDictionary(
                kv => kv.Key,
                kv => (IReadOnlyList<string>)kv.Value,
                StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static string SerializeJson<T>(T value) => JsonSerializer.Serialize(value);

    public static AlertDto ToDto(AlertRecord alert) => new(
        Id: alert.AlertNumber,
        InternalId: alert.Id,
        Code: alert.Code,
        Module: alert.Module.ToString(),
        Level: alert.Level.ToString(),
        Status: alert.Status.ToString(),
        Title: alert.Title,
        Description: alert.Description,
        ClientId: alert.ClientId,
        SiteId: alert.SiteId,
        ContainerNo: alert.ContainerNo,
        TaskId: alert.TaskId,
        YardEventId: alert.YardEventId,
        VisitId: alert.VisitId,
        HoldId: alert.HoldId,
        ExpectedValue: alert.ExpectedValue,
        ActualValue: alert.ActualValue,
        Location: alert.Location,
        Gps: alert.Gps,
        OperatorId: alert.OperatorId,
        EquipmentId: alert.EquipmentId,
        DeviceId: alert.DeviceId,
        UserId: alert.UserId,
        OccurredAt: alert.OccurredAt,
        RaisedAt: alert.RaisedAt,
        DueAt: alert.DueAt,
        Images: DeserializeStringList(alert.ImagesJson),
        Documents: DeserializeStringList(alert.DocumentsJson),
        SystemAction: alert.SystemAction,
        Basis: alert.Basis.ToString(),
        AssignedTo: alert.AssignedTo,
        AcknowledgedBy: alert.AcknowledgedBy,
        AcknowledgedAt: alert.AcknowledgedAt,
        EscalationLevel: alert.EscalationLevel,
        EscalatedTo: alert.EscalatedTo,
        ActionTaken: alert.ActionTaken,
        ClosureReason: alert.ClosureReason,
        ClosedBy: alert.ClosedBy,
        ClosedAt: alert.ClosedAt,
        OccurrenceCount: alert.OccurrenceCount,
        LastOccurredAt: alert.LastOccurredAt,
        VerificationSummary: alert.VerificationSummary,
        SecurityHoldId: alert.SecurityHoldId);

    public static AlertHistoryDto ToHistoryDto(AlertHistoryEntry h) => new(
        h.Id,
        h.Action,
        h.FromStatus,
        h.ToStatus,
        h.OldValue,
        h.NewValue,
        h.Details,
        h.PerformedBy,
        h.PerformedByUserId,
        h.PerformedAt);

    public static AlertNoteDto ToNoteDto(AlertNote n) => new(
        n.Id,
        n.Text,
        DeserializeStringList(n.ImagesJson),
        DeserializeStringList(n.DocumentsJson),
        n.CreatedBy,
        n.CreatedAt);

    public static AlertRuleDto ToRuleDto(AlertDefinition def, AlertRuleConfig? overrideCfg)
    {
        var level = overrideCfg?.Level ?? def.DefaultLevel;
        return new AlertRuleDto(
            Code: def.Code,
            Module: def.Module.ToString(),
            Title: def.DefaultTitle,
            RaiseWhen: def.RaiseWhen,
            Level: level.ToString(),
            Enabled: overrideCfg?.Enabled ?? true,
            ThresholdValue: overrideCfg?.ThresholdValue ?? def.DefaultThreshold,
            ThresholdUnit: overrideCfg?.ThresholdUnit ?? def.ThresholdUnit,
            ResponseTimeMinutes: overrideCfg?.ResponseTimeMinutes ?? AlertCatalog.DefaultResponseMinutes(level),
            EscalateTo: !string.IsNullOrWhiteSpace(overrideCfg?.EscalateTo)
                ? overrideCfg.EscalateTo
                : AlertCatalog.DefaultEscalationTarget(level),
            Channels: overrideCfg is not null
                ? DeserializeStringList(overrideCfg.ChannelsJson)
                : AlertCatalog.DefaultChannels(level),
            Recipients: overrideCfg is not null
                ? DeserializeStringList(overrideCfg.RecipientsJson)
                : [],
            SystemAction: !string.IsNullOrWhiteSpace(overrideCfg?.SystemAction)
                ? overrideCfg.SystemAction
                : def.SystemAction,
            Basis: def.Basis.ToString(),
            IsFutureModule: def.IsFutureModule,
            UpdatedBy: overrideCfg?.UpdatedBy,
            UpdatedAt: overrideCfg?.UpdatedAt,
            NotifyRoles: overrideCfg?.NotifyRoles ?? false);
    }

    public static AlertRuleHistoryDto ToRuleHistoryDto(AlertRuleHistoryEntry entry) => new(
        Code: entry.Code,
        Module: entry.Module.ToString(),
        By: entry.ChangedBy,
        At: entry.ChangedAt,
        Changes: DeserializeStringList(entry.ChangesJson));

    public static SiteAlertSettingsDto ToSettingsDto(SiteAlertSettings settings) => new(
        settings.ClientId,
        settings.SiteId,
        settings.TimeZoneId,
        settings.WorkingHoursStart,
        settings.WorkingHoursEnd,
        DeserializeStringList(settings.HolidaysJson),
        DeserializeStringList(settings.RestrictedZonesJson),
        DeserializeStringList(settings.HoldZonesJson),
        settings.DeviceOfflineTimeoutSeconds,
        DeserializeContactsMap(settings.EscalationContactsJson),
        settings.UpdatedBy,
        settings.UpdatedAt);

    public static SystemSecurityHoldDto ToHoldDto(SystemSecurityHold hold) => new(
        hold.Id,
        hold.ClientId,
        hold.SiteId,
        hold.ContainerNo,
        hold.TriggeredByAlertNumber,
        hold.TriggerAlertCode,
        hold.HoldType,
        hold.Reason,
        hold.Status.ToString(),
        hold.PlacedAt,
        hold.PlacedBy,
        hold.ReleasedAt,
        hold.ReleasedBy,
        hold.ReleaseReference,
        hold.ReleaseReason);

    public static DeviceStatusDto ToDeviceDto(DeviceStatusRecord d) => new(
        d.DeviceId,
        d.Name,
        d.Type.ToString(),
        d.GateOrEquipment,
        d.Status.ToString(),
        d.Health.ToString(),
        d.ReadingJson,
        d.LastSeenAt,
        d.StatusChangedAt,
        d.Reason,
        d.ChangedBy,
        d.MaintenanceEndsAt);

    public static DeviceStatusHistoryDto ToDeviceHistoryDto(DeviceStatusHistory h) => new(
        h.Id,
        h.DeviceId,
        h.PreviousStatus.ToString(),
        h.NewStatus.ToString(),
        h.Health.ToString(),
        h.StartedAt,
        h.EndedAt,
        h.TotalDowntimeSeconds,
        h.Reason,
        h.ChangedBy);
}
