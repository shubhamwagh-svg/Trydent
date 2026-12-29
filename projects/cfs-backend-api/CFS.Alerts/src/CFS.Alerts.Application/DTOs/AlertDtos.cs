namespace CFS.Alerts.Application.DTOs;

public sealed record AlertDto(
    string Id,
    Guid InternalId,
    string Code,
    string Module,
    string Level,
    string Status,
    string Title,
    string Description,
    Guid ClientId,
    Guid SiteId,
    string? ContainerNo,
    string? TaskId,
    string? YardEventId,
    string? VisitId,
    string? HoldId,
    string? ExpectedValue,
    string? ActualValue,
    string? Location,
    string? Gps,
    string? OperatorId,
    string? EquipmentId,
    string? DeviceId,
    string? UserId,
    DateTimeOffset OccurredAt,
    DateTimeOffset RaisedAt,
    DateTimeOffset DueAt,
    IReadOnlyList<string> Images,
    IReadOnlyList<string> Documents,
    string SystemAction,
    string Basis,
    string? AssignedTo,
    string? AcknowledgedBy,
    DateTimeOffset? AcknowledgedAt,
    int EscalationLevel,
    string? EscalatedTo,
    string? ActionTaken,
    string? ClosureReason,
    string? ClosedBy,
    DateTimeOffset? ClosedAt,
    int OccurrenceCount,
    DateTimeOffset LastOccurredAt,
    string? VerificationSummary,
    Guid? SecurityHoldId);

public sealed record AlertNoteDto(
    Guid Id,
    string? Text,
    IReadOnlyList<string> Images,
    IReadOnlyList<string> Documents,
    string CreatedBy,
    DateTimeOffset CreatedAt);

public sealed record AlertDetailDto(
    AlertDto Alert,
    IReadOnlyList<AlertNoteDto> Notes,
    IReadOnlyList<AlertHistoryDto> History);

public sealed record AlertHistoryDto(
    Guid Id,
    string Action,
    string? FromStatus,
    string? ToStatus,
    string? OldValue,
    string? NewValue,
    string Details,
    string PerformedBy,
    Guid? PerformedByUserId,
    DateTimeOffset PerformedAt);

public sealed record AlertSummaryDto(
    int TotalOpen,
    int TotalAcknowledged,
    int TotalInProgress,
    int TotalResolved,
    int TotalEscalated,
    int TotalOverdueSla,
    int CriticalOpen,
    IReadOnlyDictionary<string, int> ByLevel,
    IReadOnlyDictionary<string, int> ByStatus,
    IReadOnlyDictionary<string, int> ByModule);

public sealed record AlertRuleDto(
    string Code,
    string Module,
    string Title,
    string RaiseWhen,
    string Level,
    bool Enabled,
    double? ThresholdValue,
    string? ThresholdUnit,
    int ResponseTimeMinutes,
    string EscalateTo,
    IReadOnlyList<string> Channels,
    IReadOnlyList<string> Recipients,
    string SystemAction,
    string Basis,
    bool IsFutureModule,
    string? UpdatedBy,
    DateTimeOffset? UpdatedAt,
    bool NotifyRoles = false);

public sealed record AlertRuleHistoryDto(
    string Code,
    string Module,
    string By,
    DateTimeOffset At,
    IReadOnlyList<string> Changes);

public sealed record AlertActionHistoryReportDto(
    Guid Id,
    DateTimeOffset At,
    string AlertNo,
    string Action,
    string? FromStatus,
    string? ToStatus,
    string By,
    string Detail);

public sealed record NotificationDispatchLogReportDto(
    Guid Id,
    DateTimeOffset At,
    string AlertNo,
    string Channel,
    string Recipient,
    string Subject,
    string Status,
    string? Error);

public sealed record SiteAlertSettingsDto(
    Guid ClientId,
    Guid SiteId,
    string TimeZoneId,
    int WorkingHoursStart,
    int WorkingHoursEnd,
    IReadOnlyList<string> Holidays,
    IReadOnlyList<string> RestrictedZones,
    IReadOnlyList<string> HoldZones,
    int DeviceOfflineTimeoutSeconds,
    IReadOnlyDictionary<string, IReadOnlyList<string>> EscalationContacts,
    string? UpdatedBy,
    DateTimeOffset UpdatedAt);

public sealed record SystemSecurityHoldDto(
    Guid Id,
    Guid ClientId,
    Guid SiteId,
    string ContainerNo,
    string? TriggeredByAlertNumber,
    string TriggerAlertCode,
    string HoldType,
    string Reason,
    string Status,
    DateTimeOffset PlacedAt,
    string PlacedBy,
    DateTimeOffset? ReleasedAt,
    string? ReleasedBy,
    string? ReleaseReference,
    string? ReleaseReason);

public sealed record AlertRealtimeEventDto(
    string EventType, // AlertRaised | AlertUpdated
    Guid ClientId,
    Guid SiteId,
    AlertDto Alert);

public sealed record EvaluationReportDto(
    Guid ClientId,
    Guid SiteId,
    DateTimeOffset EvaluatedAt,
    int AlertsRaised,
    int AlertsUpdated,
    int AlertsAutoRecovered,
    IReadOnlyList<string> ModulesEvaluated,
    IReadOnlyList<string> InterfaceWarnings);
