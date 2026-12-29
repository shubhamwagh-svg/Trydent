using CFS.Alerts.Domain.Enums;

namespace CFS.Alerts.Domain.Entities;

/// <summary>
/// Common alert record shared across all CFS modules (PN 120 compliant).
/// Alerts are never deleted and history is append-only.
/// </summary>
public sealed class AlertRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Human-readable sequential identifier such as ALT-000123.</summary>
    public string AlertNumber { get; set; } = string.Empty;

    // Identity
    public string Code { get; set; } = string.Empty;
    public AlertModule Module { get; set; }
    public AlertLevel Level { get; set; }
    public AlertStatus Status { get; set; } = AlertStatus.OPEN;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string SystemAction { get; set; } = "NONE";
    public AlertBasis Basis { get; set; }

    // Scope
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    // Linked records (empty/null when not relevant)
    public string? ContainerNo { get; set; }
    public string? TaskId { get; set; }
    public string? YardEventId { get; set; }
    public string? VisitId { get; set; }
    public string? HoldId { get; set; }

    // What happened
    public string? ExpectedValue { get; set; }
    public string? ActualValue { get; set; }
    public string? Location { get; set; }
    public string? Gps { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset RaisedAt { get; set; } = DateTimeOffset.UtcNow;

    // Who and what
    public string? OperatorId { get; set; }
    public string? EquipmentId { get; set; }
    public string? DeviceId { get; set; }
    public string? UserId { get; set; }
    public string? CustomerName { get; set; }

    // Evidence (JSON arrays of URLs)
    public string ImagesJson { get; set; } = "[]";
    public string DocumentsJson { get; set; } = "[]";

    // Handling & SLA
    public string? AssignedTo { get; set; }
    public string? AcknowledgedBy { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public int EscalationLevel { get; set; }
    public string? EscalatedTo { get; set; }
    public DateTimeOffset? LastEscalatedAt { get; set; }

    // Closure
    public string? ActionTaken { get; set; }
    public string? ClosureReason { get; set; }
    public string? ClosedBy { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }

    // Deduplication & multi-check verification audit
    public string DeduplicationKey { get; set; } = string.Empty;
    public int OccurrenceCount { get; set; } = 1;
    public DateTimeOffset LastOccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public string? VerificationSummary { get; set; }
    public string? SourceService { get; set; }
    public Guid? SecurityHoldId { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<AlertHistoryEntry> History { get; set; } = [];
    public List<AlertNote> Notes { get; set; } = [];
}
