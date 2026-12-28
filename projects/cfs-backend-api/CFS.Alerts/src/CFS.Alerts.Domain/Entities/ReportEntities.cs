namespace CFS.Alerts.Domain.Entities;

/// <summary>
/// Saved custom report definition persisted per tenant, site, and owner user.
/// </summary>
public sealed class CustomReportRecord
{
    public string Id { get; set; } = string.Empty;
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public Guid OwnerUserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Source { get; set; } = string.Empty;
    public string ColsJson { get; set; } = "[]";
    public string Period { get; set; } = "all";
    public DateTimeOffset? DateFrom { get; set; }
    public DateTimeOffset? DateTo { get; set; }
    public string RulesJson { get; set; } = "[]";
    public string GroupBysJson { get; set; } = "[]";
    public string Chart { get; set; } = "none";
    public string SortBy { get; set; } = string.Empty;
    public bool AscOrder { get; set; }
    public string Format { get; set; } = "csv";
    public string? Schedule { get; set; }
    public string RecipientsJson { get; set; } = "[]";
    public string CreatedBy { get; set; } = string.Empty;
    public string CreatedByName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsDeleted { get; set; }
}

/// <summary>
/// Recurring report distribution schedule for either an inbuilt catalog report or a saved custom report.
/// </summary>
public sealed class ReportScheduleRecord
{
    public string Id { get; set; } = string.Empty;
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "Inbuilt";
    public string Report { get; set; } = string.Empty;
    public string ReportName { get; set; } = string.Empty;
    public string Frequency { get; set; } = "Daily";
    public string TimeHhMm { get; set; } = "08:00";
    public int Day { get; set; } = 1;
    public string Timezone { get; set; } = "Asia/Kolkata";
    public string Format { get; set; } = "CSV";
    public string RecipientsJson { get; set; } = "[]";
    public bool Active { get; set; } = true;
    public DateTimeOffset? LastRunAt { get; set; }
    public string? LastRunStatus { get; set; }
    public DateTimeOffset? NextRunAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsDeleted { get; set; }
}

/// <summary>
/// Immutable execution and email delivery audit log for a scheduled, manual, or retried report dispatch.
/// </summary>
public sealed class ReportDeliveryLogRecord
{
    public string Id { get; set; } = string.Empty;
    public string ScheduleId { get; set; } = string.Empty;
    public string ScheduleName { get; set; } = string.Empty;
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string Kind { get; set; } = "Inbuilt";
    public string Report { get; set; } = string.Empty;
    public string Trigger { get; set; } = "SCHEDULED";
    public DateTimeOffset? ScheduledSlotUtc { get; set; }
    public string Format { get; set; } = "CSV";
    public int RowCount { get; set; }
    public string? FileName { get; set; }
    public long FileSizeBytes { get; set; }
    public string Status { get; set; } = "PENDING";
    public bool MailSent { get; set; }
    public int SentCount { get; set; }
    public int FailedCount { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public long DurationMs { get; set; }
    public string? ErrorMessage { get; set; }
    public int RetryCount { get; set; }
    public string? ParentLogId { get; set; }
    public string TriggeredBy { get; set; } = "system";

    public ICollection<ReportDeliveryRecipientRecord> Recipients { get; set; } = new List<ReportDeliveryRecipientRecord>();
}

/// <summary>
/// Per-recipient SMTP delivery outcome attached to a <see cref="ReportDeliveryLogRecord"/>.
/// </summary>
public sealed class ReportDeliveryRecipientRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string LogId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Status { get; set; } = "PENDING";
    public DateTimeOffset? SentAt { get; set; }
    public string? ProviderMessageId { get; set; }
    public string? ErrorMessage { get; set; }
    public int AttemptCount { get; set; }
}
