namespace CFS.Alerts.Domain.Entities;

/// <summary>
/// Immutable append-only audit row for every alert state change.
/// Rules: Never delete an alert or change its history. Every change adds a new history row.
/// </summary>
public sealed class AlertHistoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AlertId { get; set; }
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string Action { get; set; } = string.Empty; // RAISED, DEDUPLICATED, ACKNOWLEDGED, ASSIGNED, NOTE_ADDED, STATUS_CHANGED, ESCALATED, RESOLVED, AUTO_RECOVERED
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string Details { get; set; } = string.Empty;
    public string PerformedBy { get; set; } = string.Empty;
    public Guid? PerformedByUserId { get; set; }
    public DateTimeOffset PerformedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AlertNote
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AlertId { get; set; }
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public string? Text { get; set; }
    public string ImagesJson { get; set; } = "[]";
    public string DocumentsJson { get; set; } = "[]";
    public string CreatedBy { get; set; } = string.Empty;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
