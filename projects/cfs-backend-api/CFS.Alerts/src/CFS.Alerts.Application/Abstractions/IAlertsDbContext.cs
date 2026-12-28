using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CFS.Alerts.Application.Abstractions;

public interface IAlertsDbContext
{
    DbSet<AlertRecord> Alerts { get; }
    DbSet<AlertHistoryEntry> AlertHistory { get; }
    DbSet<AlertNote> AlertNotes { get; }
    DbSet<AlertRuleConfig> AlertRules { get; }
    DbSet<AlertRuleHistoryEntry> AlertRuleHistory { get; }
    DbSet<SiteAlertSettings> SiteAlertSettings { get; }
    DbSet<SystemSecurityHold> SystemSecurityHolds { get; }
    DbSet<DeviceStatusRecord> DeviceStatuses { get; }
    DbSet<DeviceStatusHistory> DeviceStatusHistory { get; }
    DbSet<NotificationDispatchLog> NotificationDispatchLogs { get; }
    DbSet<CustomReportRecord> CustomReports { get; }
    DbSet<ReportScheduleRecord> ReportSchedules { get; }
    DbSet<ReportDeliveryLogRecord> ReportDeliveryLogs { get; }
    DbSet<ReportDeliveryRecipientRecord> ReportDeliveryRecipients { get; }

    Task<long> NextAlertSequenceAsync(CancellationToken ct = default);
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

public sealed record RequestContext(
    Guid UserId,
    string UserName,
    Guid ClientId,
    Guid SiteId,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<string> Permissions,
    string? Email = null)
{
    public bool IsSystemAdmin => Roles.Any(r => string.Equals(r, "SystemAdmin", StringComparison.OrdinalIgnoreCase));
    public bool IsSeniorCfsStaff =>
        IsSystemAdmin ||
        Roles.Any(r =>
            string.Equals(r, "ClientAdmin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r, "SiteAdmin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r, "SeniorCfsManager", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(r, "OperationsManager", StringComparison.OrdinalIgnoreCase)) ||
        Permissions.Any(p =>
            string.Equals(p, "alerts.security-hold.release", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p, "alerts.manage", StringComparison.OrdinalIgnoreCase));
}

public interface IRequestContextAccessor
{
    RequestContext GetRequiredContext();
    RequestContext? TryGetContext();
}

public interface IAlertRealtimeDispatcher
{
    Task DispatchAlertRaisedAsync(AlertRealtimeEventDto payload, CancellationToken ct = default);
    Task DispatchAlertUpdatedAsync(AlertRealtimeEventDto payload, CancellationToken ct = default);
    Task DispatchDeviceStatusChangedAsync(DeviceStatusChangedEventDto payload, CancellationToken ct = default);
}

public sealed record NotificationRequest(
    Guid AlertId,
    string AlertNumber,
    Guid ClientId,
    Guid SiteId,
    string Channel,
    string Recipient,
    string Subject,
    string Body);

public sealed record NotificationResult(bool Succeeded, string Status, string? ErrorMessage = null);

public interface INotificationSender
{
    Task<NotificationResult> SendAsync(NotificationRequest request, CancellationToken ct = default);
}
