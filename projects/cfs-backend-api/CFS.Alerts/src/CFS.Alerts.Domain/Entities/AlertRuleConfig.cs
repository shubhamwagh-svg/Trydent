using CFS.Alerts.Domain.Enums;

namespace CFS.Alerts.Domain.Entities;

/// <summary>
/// Site-scoped configurable rule for each alert code: level, threshold/limit, response SLA,
/// escalation target, notification channels, and recipients.
/// </summary>
public sealed class AlertRuleConfig
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string Code { get; set; } = string.Empty;
    public AlertModule Module { get; set; }
    public AlertLevel Level { get; set; }
    public bool Enabled { get; set; } = true;
    public double? ThresholdValue { get; set; }
    public string? ThresholdUnit { get; set; }
    public int ResponseTimeMinutes { get; set; }
    public string EscalateTo { get; set; } = string.Empty;
    public string ChannelsJson { get; set; } = "[\"portal\"]";
    public string RecipientsJson { get; set; } = "[]";
    public bool NotifyRoles { get; set; } = false;
    public string SystemAction { get; set; } = "NONE";
    public string? UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Immutable append-only audit row for every saved change to an alert rule.
/// </summary>
public sealed class AlertRuleHistoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string Code { get; set; } = string.Empty;
    public AlertModule Module { get; set; }
    public string ChangesJson { get; set; } = "[]";
    public string ChangedBy { get; set; } = string.Empty;
    public Guid? ChangedByUserId { get; set; }
    public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Per-site operational policy parameters for the Open Decisions in PN 120:
/// low-activity hours, holidays, restricted zones, hold zones, working hours, and escalation contacts.
/// </summary>
public sealed class SiteAlertSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    /// <summary>IANA or Windows timezone for working-hours / after-hours checks (default Asia/Kolkata for JNCH).</summary>
    public string TimeZoneId { get; set; } = "Asia/Kolkata";

    /// <summary>Working hours start hour (0-23), default 6 (06:00).</summary>
    public int WorkingHoursStart { get; set; } = 6;

    /// <summary>Working hours end hour (0-23), default 22 (22:00).</summary>
    public int WorkingHoursEnd { get; set; } = 22;

    /// <summary>JSON array of YYYY-MM-DD holiday dates counted as low-activity time.</summary>
    public string HolidaysJson { get; set; } = "[]";

    /// <summary>JSON array of zone names/codes or block names treated as restricted/secluded/dark areas.</summary>
    public string RestrictedZonesJson { get; set; } = "[\"RESTRICTED\",\"SECLUDED\",\"DARK\"]";

    /// <summary>JSON array of zone names/codes or category codes representing the Hold Zone.</summary>
    public string HoldZonesJson { get; set; } = "[\"HOLD\",\"HOLD_ZONE\",\"CUSTOMS_HOLD\",\"SEIZED\"]";

    /// <summary>Device heartbeat offline timeout in seconds (PDF default: 120s).</summary>
    public int DeviceOfflineTimeoutSeconds { get; set; } = 120;

    /// <summary>JSON object mapping escalation level/target to email & SMS recipient lists.</summary>
    public string EscalationContactsJson { get; set; } = "{}";

    public string? UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// System Security Hold placed automatically by the alerts system.
/// Explicitly separate from a Regulatory Hold (Customs/Agency).
/// Closing an alert NEVER releases a hold; a separate senior approval is required.
/// </summary>
public sealed class SystemSecurityHold
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string ContainerNo { get; set; } = string.Empty;
    public Guid? TriggeredByAlertId { get; set; }
    public string? TriggeredByAlertNumber { get; set; }
    public string TriggerAlertCode { get; set; } = string.Empty;
    public string HoldType { get; set; } = "SYSTEM_SECURITY_HOLD";
    public string Reason { get; set; } = string.Empty;
    public SecurityHoldStatus Status { get; set; } = SecurityHoldStatus.ACTIVE;
    public DateTimeOffset PlacedAt { get; set; } = DateTimeOffset.UtcNow;
    public string PlacedBy { get; set; } = "SYSTEM";
    public DateTimeOffset? ReleasedAt { get; set; }
    public string? ReleasedBy { get; set; }
    public Guid? ReleasedByUserId { get; set; }
    public string? ReleaseReference { get; set; }
    public string? ReleaseReason { get; set; }
}
