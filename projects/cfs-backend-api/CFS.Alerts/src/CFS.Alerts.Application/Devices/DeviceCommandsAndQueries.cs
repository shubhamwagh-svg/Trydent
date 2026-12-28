using System.Text.Json;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts;
using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Application.Evaluation;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Entities;
using CFS.Alerts.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.Alerts.Application.Devices;

// ---------------- Record Device Heartbeat / Shutdown / Health ----------------
public sealed record RecordDeviceHeartbeatCommand(
    Guid ClientId,
    Guid SiteId,
    string DeviceId,
    string Name,
    string Type,
    string GateOrEquipment,
    string? ReportedStatus = null, // Online | Degraded | SwitchedOff
    string? ReportedHealth = null, // Good | Warning | Critical
    DateTimeOffset? DeviceTimestamp = null,
    double? FrameRateFps = null,
    bool? CameraBlocked = null,
    bool? RecorderFailed = null,
    double? StorageRetentionDays = null,
    double? StorageUsedPercent = null,
    double? CpuPercent = null,
    double? MemoryPercent = null,
    double? DiskPercent = null,
    double? TemperatureC = null,
    string? GpsFixType = null,
    double? GpsAccuracyMeters = null,
    bool? SensorReadingBad = null,
    string? SensorReadingDetail = null,
    bool? IsPlannedShutdown = null,
    string? Reason = null,
    string? ChangedBy = null,
    bool HasActiveTaskOnEquipment = false) : IRequest<DeviceStatusDto>;

public sealed class RecordDeviceHeartbeatCommandValidator : AbstractValidator<RecordDeviceHeartbeatCommand>
{
    public RecordDeviceHeartbeatCommandValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty();
        RuleFor(x => x.SiteId).NotEmpty();
        RuleFor(x => x.DeviceId).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.GateOrEquipment).NotEmpty().MaximumLength(100);
    }
}

public sealed class RecordDeviceHeartbeatCommandHandler(
    IAlertsDbContext db,
    IAlertRuleResolver ruleResolver,
    IAlertRealtimeDispatcher realtime,
    ISender sender)
    : IRequestHandler<RecordDeviceHeartbeatCommand, DeviceStatusDto>
{
    public async Task<DeviceStatusDto> Handle(RecordDeviceHeartbeatCommand r, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var deviceId = r.DeviceId.Trim();
        var deviceType = Enum.TryParse<DeviceType>(r.Type, true, out var parsedType)
            ? parsedType
            : DeviceType.StackerEdgeBox;

        var settings = await ruleResolver.GetOrDefaultSettingsAsync(r.ClientId, r.SiteId, ct);
        var rules = await ruleResolver.ResolveAllRulesAsync(r.ClientId, r.SiteId, ct);

        var record = await db.DeviceStatuses
            .FirstOrDefaultAsync(x => x.ClientId == r.ClientId && x.SiteId == r.SiteId && x.DeviceId == deviceId, ct);

        var previousStatus = record?.Status ?? DeviceStatus.Online;
        var isNew = record is null;

        if (record is null)
        {
            record = new DeviceStatusRecord
            {
                ClientId = r.ClientId,
                SiteId = r.SiteId,
                DeviceId = deviceId,
                Name = r.Name.Trim(),
                Type = deviceType,
                GateOrEquipment = r.GateOrEquipment.Trim(),
                Status = DeviceStatus.Online,
                Health = DeviceHealth.Good,
                LastSeenAt = now,
                StatusChangedAt = now
            };
            await db.DeviceStatuses.AddAsync(record, ct);
        }
        else
        {
            record.Name = r.Name.Trim();
            record.Type = deviceType;
            record.GateOrEquipment = r.GateOrEquipment.Trim();
        }

        // Determine new status & health from heartbeat payload
        var isShutdown = string.Equals(r.ReportedStatus, "SwitchedOff", StringComparison.OrdinalIgnoreCase);
        var healthIssues = new List<(string Code, string Detail)>();

        if (!isShutdown)
        {
            EvaluateHealthChecks(r, now, rules, healthIssues);
        }

        var newStatus = isShutdown
            ? DeviceStatus.SwitchedOff
            : record.Status == DeviceStatus.Maintenance && record.MaintenanceEndsAt.HasValue && record.MaintenanceEndsAt > now
                ? DeviceStatus.Maintenance
                : healthIssues.Count > 0 || string.Equals(r.ReportedStatus, "Degraded", StringComparison.OrdinalIgnoreCase)
                    ? DeviceStatus.Degraded
                    : DeviceStatus.Online;

        var newHealth = Enum.TryParse<DeviceHealth>(r.ReportedHealth, true, out var parsedHealth)
            ? parsedHealth
            : isShutdown
                ? DeviceHealth.Critical
                : healthIssues.Any(i => rules.TryGetValue(i.Code, out var rl) && rl.Level >= AlertLevel.HIGH)
                    ? DeviceHealth.Critical
                    : healthIssues.Count > 0
                        ? DeviceHealth.Warning
                        : DeviceHealth.Good;

        record.ReadingJson = JsonSerializer.Serialize(new
        {
            r.FrameRateFps,
            r.CameraBlocked,
            r.RecorderFailed,
            r.StorageRetentionDays,
            r.StorageUsedPercent,
            r.CpuPercent,
            r.MemoryPercent,
            r.DiskPercent,
            r.TemperatureC,
            r.GpsFixType,
            r.GpsAccuracyMeters,
            r.SensorReadingBad,
            r.SensorReadingDetail,
            r.DeviceTimestamp
        });
        record.LastSeenAt = now;
        record.Health = newHealth;
        record.UpdatedAt = now;

        long? downtimeSeconds = null;
        var statusChanged = isNew || previousStatus != newStatus;

        if (statusChanged)
        {
            // Close open history entry and compute total downtime if recovering from Offline/SwitchedOff
            var openHistory = await db.DeviceStatusHistory
                .Where(h => h.ClientId == r.ClientId && h.SiteId == r.SiteId && h.DeviceId == deviceId && h.EndedAt == null)
                .OrderByDescending(h => h.StartedAt)
                .FirstOrDefaultAsync(ct);

            if (openHistory is not null)
            {
                openHistory.EndedAt = now;
                if (openHistory.NewStatus is DeviceStatus.Offline or DeviceStatus.SwitchedOff)
                {
                    downtimeSeconds = Math.Max(0, (long)(now - openHistory.StartedAt).TotalSeconds);
                    openHistory.TotalDowntimeSeconds = downtimeSeconds;
                }
            }

            record.Status = newStatus;
            record.StatusChangedAt = now;
            record.Reason = r.Reason;
            record.ChangedBy = r.ChangedBy ?? "heartbeat";

            await db.DeviceStatusHistory.AddAsync(new DeviceStatusHistory
            {
                ClientId = r.ClientId,
                SiteId = r.SiteId,
                DeviceId = deviceId,
                PreviousStatus = previousStatus,
                NewStatus = newStatus,
                Health = newHealth,
                StartedAt = now,
                Reason = r.Reason,
                ChangedBy = r.ChangedBy ?? "heartbeat"
            }, ct);
        }

        await db.SaveChangesAsync(ct);

        // Emit alerts for verified conditions
        if (isShutdown && previousStatus != DeviceStatus.Maintenance)
        {
            var inWorkingHours = IsWithinWorkingHours(now, settings);
            var level = r.IsPlannedShutdown == true && !inWorkingHours ? AlertLevel.LOW : AlertLevel.HIGH;

            await sender.Send(new RaiseAlertCommand(
                ClientId: r.ClientId,
                SiteId: r.SiteId,
                Code: "DEVICE_SWITCHED_OFF",
                LevelOverride: level,
                DeviceId: deviceId,
                EquipmentId: r.GateOrEquipment,
                Location: r.GateOrEquipment,
                UserId: r.ChangedBy,
                Description: $"Device '{record.Name}' ({deviceId}) was switched off. Reason: {r.Reason ?? "Not specified"}.",
                VerificationSummary: $"Verified explicit shutdown signal (workingHours={inWorkingHours}, planned={r.IsPlannedShutdown ?? false}).",
                SourceService: "CFS.Alerts.Devices"), ct);

            if (r.HasActiveTaskOnEquipment)
            {
                await sender.Send(new RaiseAlertCommand(
                    ClientId: r.ClientId,
                    SiteId: r.SiteId,
                    Code: "DEVICE_OFF_DURING_TASK",
                    DeviceId: deviceId,
                    EquipmentId: r.GateOrEquipment,
                    Location: r.GateOrEquipment,
                    Description: $"Stacker device '{record.Name}' ({deviceId}) switched off while a task is in progress on {r.GateOrEquipment}.",
                    VerificationSummary: "Verified device switched off while active IN_PROGRESS task assigned to equipment.",
                    SourceService: "CFS.Alerts.Devices"), ct);
            }
        }
        else if (statusChanged && previousStatus is DeviceStatus.Offline or DeviceStatus.SwitchedOff && newStatus is DeviceStatus.Online or DeviceStatus.Degraded)
        {
            // PDF p.9 & p.11: Recovery closes open offline alert and saves downtime
            await AutoCloseOfflineAlertsAsync(db, r.ClientId, r.SiteId, deviceId, downtimeSeconds ?? 0, now, realtime, ct);

            await sender.Send(new RaiseAlertCommand(
                ClientId: r.ClientId,
                SiteId: r.SiteId,
                Code: "DEVICE_BACK_ONLINE",
                DeviceId: deviceId,
                EquipmentId: r.GateOrEquipment,
                Location: r.GateOrEquipment,
                ActualValue: $"{downtimeSeconds ?? 0}s downtime",
                Description: $"Device '{record.Name}' ({deviceId}) recovered and is back online after {downtimeSeconds ?? 0}s downtime.",
                VerificationSummary: "Verified device heartbeat resumed after offline/switched-off state.",
                SourceService: "CFS.Alerts.Devices"), ct);

            // Check flapping (3+ transitions in 30 minutes)
            await CheckDeviceFlappingAsync(db, r.ClientId, r.SiteId, record, rules, now, sender, ct);
        }

        // Raise any verified health alerts (skip if in active maintenance)
        if (newStatus != DeviceStatus.Maintenance)
        {
            foreach (var (code, detail) in healthIssues)
            {
                await sender.Send(new RaiseAlertCommand(
                    ClientId: r.ClientId,
                    SiteId: r.SiteId,
                    Code: code,
                    DeviceId: deviceId,
                    EquipmentId: r.GateOrEquipment,
                    Location: r.GateOrEquipment,
                    ActualValue: detail,
                    Description: $"Device '{record.Name}' ({deviceId}): {detail}",
                    VerificationSummary: $"Verified health telemetry breach on device {deviceId}: {detail}",
                    SourceService: "CFS.Alerts.Devices"), ct);
            }
        }

        var dto = AlertMapper.ToDeviceDto(record);
        if (statusChanged)
        {
            await realtime.DispatchDeviceStatusChangedAsync(
                new DeviceStatusChangedEventDto(r.ClientId, r.SiteId, dto, previousStatus.ToString(), downtimeSeconds),
                ct);
        }

        return dto;
    }

    private static void EvaluateHealthChecks(
        RecordDeviceHeartbeatCommand r,
        DateTimeOffset now,
        IReadOnlyDictionary<string, EffectiveAlertRule> rules,
        List<(string Code, string Detail)> issues)
    {
        if (r.CameraBlocked == true)
        {
            issues.Add(("DEVICE_CAMERA_BLOCKED", "Camera lens blocked, moved, dark or blurred"));
        }

        if (r.RecorderFailed == true)
        {
            issues.Add(("DEVICE_RECORDER_FAILED", "CCTV recorder stopped or storage subsystem failed"));
        }

        var minRetentionDays = rules.TryGetValue("DEVICE_STORAGE_LOW", out var stRule) && stRule.ThresholdValue.HasValue
            ? stRule.ThresholdValue.Value
            : 180.0;
        if ((r.StorageRetentionDays.HasValue && r.StorageRetentionDays.Value < minRetentionDays) ||
            (r.StorageUsedPercent.HasValue && r.StorageUsedPercent.Value >= 90.0))
        {
            issues.Add(("DEVICE_STORAGE_LOW", $"Storage retention={r.StorageRetentionDays?.ToString("F1") ?? "n/a"}d (< {minRetentionDays}d) or usage={r.StorageUsedPercent?.ToString("F1") ?? "n/a"}%"));
        }

        var minFps = rules.TryGetValue("DEVICE_LOW_FRAME_RATE", out var fpsRule) && fpsRule.ThresholdValue.HasValue
            ? fpsRule.ThresholdValue.Value
            : 15.0;
        if (r.FrameRateFps.HasValue && r.FrameRateFps.Value < minFps)
        {
            issues.Add(("DEVICE_LOW_FRAME_RATE", $"Frame rate {r.FrameRateFps.Value:F1} fps below limit {minFps:F1} fps"));
        }

        var maxResource = rules.TryGetValue("DEVICE_EDGE_BOX_HEALTH", out var ebRule) && ebRule.ThresholdValue.HasValue
            ? ebRule.ThresholdValue.Value
            : 85.0;
        if ((r.CpuPercent.HasValue && r.CpuPercent.Value > maxResource) ||
            (r.MemoryPercent.HasValue && r.MemoryPercent.Value > maxResource) ||
            (r.DiskPercent.HasValue && r.DiskPercent.Value > maxResource) ||
            (r.TemperatureC.HasValue && r.TemperatureC.Value > 80.0))
        {
            issues.Add(("DEVICE_EDGE_BOX_HEALTH", $"CPU={r.CpuPercent}% MEM={r.MemoryPercent}% DISK={r.DiskPercent}% TEMP={r.TemperatureC}C"));
        }

        var maxAccuracyMeters = rules.TryGetValue("DEVICE_GPS_POOR_FIX", out var gpsRule) && gpsRule.ThresholdValue.HasValue
            ? gpsRule.ThresholdValue.Value
            : 2.0;
        var badFixType = !string.IsNullOrWhiteSpace(r.GpsFixType) &&
                         !r.GpsFixType.Contains("RTK", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(r.GpsFixType, "FIX", StringComparison.OrdinalIgnoreCase);
        if (badFixType || (r.GpsAccuracyMeters.HasValue && r.GpsAccuracyMeters.Value > maxAccuracyMeters))
        {
            issues.Add(("DEVICE_GPS_POOR_FIX", $"GPS fix={r.GpsFixType ?? "UNKNOWN"}, accuracy={r.GpsAccuracyMeters?.ToString("F2") ?? "n/a"}m (limit {maxAccuracyMeters}m)"));
        }

        if (r.SensorReadingBad == true)
        {
            issues.Add(("DEVICE_SENSOR_BAD_READING", r.SensorReadingDetail ?? "Sensor value stuck, missing or out of range"));
        }

        var maxDriftSeconds = rules.TryGetValue("DEVICE_TIME_NOT_SYNCED", out var timeRule) && timeRule.ThresholdValue.HasValue
            ? timeRule.ThresholdValue.Value
            : 60.0;
        if (r.DeviceTimestamp.HasValue)
        {
            var drift = Math.Abs((now - r.DeviceTimestamp.Value).TotalSeconds);
            if (drift > maxDriftSeconds)
            {
                issues.Add(("DEVICE_TIME_NOT_SYNCED", $"Clock drift {drift:F0}s exceeds {maxDriftSeconds:F0}s limit"));
            }
        }
    }

    internal static async Task AutoCloseOfflineAlertsAsync(
        IAlertsDbContext db,
        Guid clientId,
        Guid siteId,
        string deviceId,
        long downtimeSeconds,
        DateTimeOffset now,
        IAlertRealtimeDispatcher realtime,
        CancellationToken ct)
    {
        var openOfflineAlerts = await db.Alerts
            .Where(a =>
                a.ClientId == clientId &&
                a.SiteId == siteId &&
                a.DeviceId == deviceId &&
                a.Status != AlertStatus.RESOLVED &&
                (a.Code.EndsWith("_OFFLINE") || a.Code == "DEVICE_SWITCHED_OFF"))
            .ToListAsync(ct);

        foreach (var alert in openOfflineAlerts)
        {
            var from = alert.Status.ToString();
            alert.Status = AlertStatus.RESOLVED;
            alert.ActionTaken = $"Auto-recovered when device {deviceId} returned online (downtime: {downtimeSeconds}s).";
            alert.ClosureReason = "DEVICE_RECOVERED";
            alert.ClosedBy = "SYSTEM";
            alert.ClosedAt = now;
            alert.UpdatedAt = now;

            await db.AlertHistory.AddAsync(new AlertHistoryEntry
            {
                AlertId = alert.Id,
                ClientId = alert.ClientId,
                SiteId = alert.SiteId,
                Action = "AUTO_RECOVERED",
                FromStatus = from,
                ToStatus = AlertStatus.RESOLVED.ToString(),
                NewValue = $"{downtimeSeconds}s",
                Details = alert.ActionTaken,
                PerformedBy = "SYSTEM",
                PerformedAt = now
            }, ct);
        }

        if (openOfflineAlerts.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            foreach (var alert in openOfflineAlerts)
            {
                await realtime.DispatchAlertUpdatedAsync(
                    new AlertRealtimeEventDto("AlertUpdated", alert.ClientId, alert.SiteId, AlertMapper.ToDto(alert)),
                    ct);
            }
        }
    }

    internal static async Task CheckDeviceFlappingAsync(
        IAlertsDbContext db,
        Guid clientId,
        Guid siteId,
        DeviceStatusRecord record,
        IReadOnlyDictionary<string, EffectiveAlertRule> rules,
        DateTimeOffset now,
        ISender sender,
        CancellationToken ct)
    {
        var threshold = rules.TryGetValue("DEVICE_FLAPPING", out var rule) && rule.ThresholdValue.HasValue
            ? (int)rule.ThresholdValue.Value
            : 3;

        var windowStart = now.AddMinutes(-30);
        var transitionCount = await db.DeviceStatusHistory
            .AsNoTracking()
            .CountAsync(h =>
                h.ClientId == clientId &&
                h.SiteId == siteId &&
                h.DeviceId == record.DeviceId &&
                h.StartedAt >= windowStart &&
                (h.NewStatus == DeviceStatus.Offline || h.NewStatus == DeviceStatus.SwitchedOff), ct);

        if (transitionCount >= threshold)
        {
            await sender.Send(new RaiseAlertCommand(
                ClientId: clientId,
                SiteId: siteId,
                Code: "DEVICE_FLAPPING",
                DeviceId: record.DeviceId,
                EquipmentId: record.GateOrEquipment,
                Location: record.GateOrEquipment,
                ExpectedValue: $"< {threshold} drops in 30m",
                ActualValue: $"{transitionCount} offline/off transitions in 30m",
                Description: $"Device '{record.Name}' ({record.DeviceId}) went offline/on repeatedly ({transitionCount} times in 30 minutes).",
                VerificationSummary: $"Verified {transitionCount} offline transitions within 30-minute window.",
                SourceService: "CFS.Alerts.Devices"), ct);
        }
    }

    internal static bool IsWithinWorkingHours(DateTimeOffset utcNow, SiteAlertSettings settings)
    {
        TimeZoneInfo tz;
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZoneId);
        }
        catch
        {
            tz = TimeZoneInfo.Utc;
        }

        var local = TimeZoneInfo.ConvertTime(utcNow, tz);
        var holidays = AlertMapper.DeserializeStringList(settings.HolidaysJson);
        if (holidays.Contains(local.ToString("yyyy-MM-dd"), StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        return local.Hour >= settings.WorkingHoursStart && local.Hour < settings.WorkingHoursEnd;
    }
}

// ---------------- Set Device Maintenance ----------------
public sealed record SetDeviceMaintenanceCommand(
    Guid ClientId,
    Guid SiteId,
    string DeviceId,
    bool InMaintenance,
    DateTimeOffset? PlannedEndAt,
    string? Reason,
    string ActorName) : IRequest<DeviceStatusDto>;

public sealed class SetDeviceMaintenanceCommandValidator : AbstractValidator<SetDeviceMaintenanceCommand>
{
    public SetDeviceMaintenanceCommandValidator()
    {
        RuleFor(x => x.DeviceId).NotEmpty();
        RuleFor(x => x.PlannedEndAt)
            .NotNull()
            .When(x => x.InMaintenance)
            .WithMessage("PlannedEndAt is required when placing a device into maintenance.");
    }
}

public sealed class SetDeviceMaintenanceCommandHandler(
    IAlertsDbContext db,
    IAlertRealtimeDispatcher realtime)
    : IRequestHandler<SetDeviceMaintenanceCommand, DeviceStatusDto>
{
    public async Task<DeviceStatusDto> Handle(SetDeviceMaintenanceCommand r, CancellationToken ct)
    {
        var deviceId = r.DeviceId.Trim();
        var record = await db.DeviceStatuses
            .FirstOrDefaultAsync(x => x.ClientId == r.ClientId && x.SiteId == r.SiteId && x.DeviceId == deviceId, ct)
            ?? throw new NotFoundException($"Device '{deviceId}' was not found.");

        var now = DateTimeOffset.UtcNow;
        var prev = record.Status;
        var target = r.InMaintenance ? DeviceStatus.Maintenance : DeviceStatus.Online;

        var openHistory = await db.DeviceStatusHistory
            .Where(h => h.ClientId == r.ClientId && h.SiteId == r.SiteId && h.DeviceId == deviceId && h.EndedAt == null)
            .OrderByDescending(h => h.StartedAt)
            .FirstOrDefaultAsync(ct);

        if (openHistory is not null)
        {
            openHistory.EndedAt = now;
        }

        record.Status = target;
        record.StatusChangedAt = now;
        record.MaintenanceStartedAt = r.InMaintenance ? now : null;
        record.MaintenanceEndsAt = r.InMaintenance ? r.PlannedEndAt : null;
        record.Reason = string.IsNullOrWhiteSpace(r.Reason) ? (r.InMaintenance ? "Planned maintenance" : "Maintenance completed") : r.Reason.Trim();
        record.ChangedBy = r.ActorName;
        record.UpdatedAt = now;

        await db.DeviceStatusHistory.AddAsync(new DeviceStatusHistory
        {
            ClientId = r.ClientId,
            SiteId = r.SiteId,
            DeviceId = deviceId,
            PreviousStatus = prev,
            NewStatus = target,
            Health = record.Health,
            StartedAt = now,
            Reason = record.Reason,
            ChangedBy = r.ActorName
        }, ct);

        await db.SaveChangesAsync(ct);

        var dto = AlertMapper.ToDeviceDto(record);
        await realtime.DispatchDeviceStatusChangedAsync(
            new DeviceStatusChangedEventDto(r.ClientId, r.SiteId, dto, prev.ToString(), null),
            ct);

        return dto;
    }
}

// ---------------- Queries: GET /devices/status & GET /devices/{id}/status-history ----------------
public sealed record GetDevicesStatusQuery(
    Guid ClientId,
    Guid SiteId,
    string? Type = null,
    string? Status = null,
    string? GateOrEquipment = null) : IRequest<IReadOnlyList<DeviceStatusDto>>;

public sealed class GetDevicesStatusQueryHandler(IAlertsDbContext db)
    : IRequestHandler<GetDevicesStatusQuery, IReadOnlyList<DeviceStatusDto>>
{
    public async Task<IReadOnlyList<DeviceStatusDto>> Handle(GetDevicesStatusQuery r, CancellationToken ct)
    {
        var query = db.DeviceStatuses.AsNoTracking()
            .Where(x => x.ClientId == r.ClientId && x.SiteId == r.SiteId);

        if (!string.IsNullOrWhiteSpace(r.Type) && Enum.TryParse<DeviceType>(r.Type.Trim(), true, out var dt))
        {
            query = query.Where(x => x.Type == dt);
        }

        if (!string.IsNullOrWhiteSpace(r.Status) && Enum.TryParse<DeviceStatus>(r.Status.Trim(), true, out var st))
        {
            query = query.Where(x => x.Status == st);
        }

        if (!string.IsNullOrWhiteSpace(r.GateOrEquipment))
        {
            var ge = r.GateOrEquipment.Trim().ToLowerInvariant();
            query = query.Where(x => x.GateOrEquipment.ToLower().Contains(ge));
        }

        var items = await query.OrderBy(x => x.GateOrEquipment).ThenBy(x => x.DeviceId).ToListAsync(ct);
        return items.Select(AlertMapper.ToDeviceDto).ToList();
    }
}

public sealed record GetDeviceStatusHistoryQuery(
    Guid ClientId,
    Guid SiteId,
    string DeviceId,
    int Limit = 100) : IRequest<IReadOnlyList<DeviceStatusHistoryDto>>;

public sealed class GetDeviceStatusHistoryQueryHandler(IAlertsDbContext db)
    : IRequestHandler<GetDeviceStatusHistoryQuery, IReadOnlyList<DeviceStatusHistoryDto>>
{
    public async Task<IReadOnlyList<DeviceStatusHistoryDto>> Handle(GetDeviceStatusHistoryQuery r, CancellationToken ct)
    {
        var deviceId = r.DeviceId.Trim();
        var exists = await db.DeviceStatuses.AsNoTracking()
            .AnyAsync(x => x.ClientId == r.ClientId && x.SiteId == r.SiteId && x.DeviceId == deviceId, ct);

        if (!exists)
        {
            throw new NotFoundException($"Device '{deviceId}' was not found.");
        }

        var rows = await db.DeviceStatusHistory.AsNoTracking()
            .Where(x => x.ClientId == r.ClientId && x.SiteId == r.SiteId && x.DeviceId == deviceId)
            .OrderByDescending(x => x.StartedAt)
            .Take(Math.Clamp(r.Limit, 1, 500))
            .ToListAsync(ct);

        return rows.Select(AlertMapper.ToDeviceHistoryDto).ToList();
    }
}

public sealed record ListSiteDeviceStatusHistoryQuery(
    Guid ClientId,
    Guid SiteId,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? DeviceId = null,
    int Page = 1,
    int PageSize = 25,
    string? Q = null) : IRequest<PagedResult<SiteDeviceStatusHistoryReportDto>>;

public sealed class ListSiteDeviceStatusHistoryQueryHandler(IAlertsDbContext db)
    : IRequestHandler<ListSiteDeviceStatusHistoryQuery, PagedResult<SiteDeviceStatusHistoryReportDto>>
{
    public async Task<PagedResult<SiteDeviceStatusHistoryReportDto>> Handle(ListSiteDeviceStatusHistoryQuery r, CancellationToken ct)
    {
        var page = Math.Max(1, r.Page);
        var pageSize = Math.Clamp(r.PageSize, 1, 100);

        var devicesMap = await db.DeviceStatuses.AsNoTracking()
            .Where(d => d.ClientId == r.ClientId && d.SiteId == r.SiteId)
            .ToDictionaryAsync(d => d.DeviceId, StringComparer.OrdinalIgnoreCase, ct);

        var query = db.DeviceStatusHistory.AsNoTracking()
            .Where(h => h.ClientId == r.ClientId && h.SiteId == r.SiteId);

        if (r.From.HasValue)
        {
            query = query.Where(h => h.StartedAt >= r.From.Value);
        }

        if (r.To.HasValue)
        {
            query = query.Where(h => h.StartedAt < r.To.Value);
        }

        if (!string.IsNullOrWhiteSpace(r.DeviceId))
        {
            var devId = r.DeviceId.Trim().ToUpperInvariant();
            query = query.Where(h => h.DeviceId.ToUpper() == devId);
        }

        var rows = await query
            .OrderByDescending(h => h.StartedAt)
            .ThenByDescending(h => h.Id)
            .ToListAsync(ct);

        var mapped = rows.Select(h =>
        {
            devicesMap.TryGetValue(h.DeviceId, out var dev);
            return new SiteDeviceStatusHistoryReportDto(
                Id: h.Id,
                At: h.StartedAt,
                DeviceId: h.DeviceId,
                DeviceName: dev?.Name ?? h.DeviceId,
                Type: dev?.Type.ToString().ToUpperInvariant() ?? "UNKNOWN",
                Status: h.NewStatus.ToString().ToUpperInvariant(),
                PreviousStatus: h.PreviousStatus.ToString().ToUpperInvariant(),
                Detail: h.Reason,
                EndedAt: h.EndedAt,
                TotalDowntimeSeconds: h.TotalDowntimeSeconds,
                ChangedBy: h.ChangedBy);
        });

        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var term = r.Q.Trim();
            mapped = mapped.Where(x =>
                x.DeviceId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.DeviceName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.Type.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.Status.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                x.PreviousStatus.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (x.Detail?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.ChangedBy?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var filtered = mapped.ToList();
        var total = filtered.Count;
        var pageItems = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return new PagedResult<SiteDeviceStatusHistoryReportDto>(pageItems, page, pageSize, total);
    }
}
