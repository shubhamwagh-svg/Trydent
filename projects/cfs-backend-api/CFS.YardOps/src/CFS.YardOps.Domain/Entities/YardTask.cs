using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Domain.Entities;

public sealed class YardTask
{
    public string Id { get; set; } = string.Empty; // e.g. TSK-001302
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public TaskType Type { get; set; }
    public TaskPriority Priority { get; set; }
    public YardTaskStatus Status { get; set; }

    public string ContainerNo { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;

    public string? EquipmentId { get; set; }
    public string? OperatorId { get; set; }
    public string? OperatorName { get; set; }

    public DateTimeOffset? Due { get; set; }
    public SlaState Sla { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public string? StatusHistoryJson { get; set; }

    public string? Notes { get; set; }
    public string? ContainerSize { get; set; } // e.g. "20FT", "40FT"
    public string? ContainerType { get; set; } // e.g. "DRY", "REEFER"
    public string? IsoCode { get; set; } // e.g. "42G1"
    public string? Cycle { get; set; } // "IMPORT", "EXPORT", "EMPTY", "TRANSHIPMENT"
    public string? GroupId { get; set; }
    public string? DependsOnJson { get; set; } // JSON array of string ids
    public string? OverrideReason { get; set; }
    public double? AiScore { get; set; }

    public DateTimeOffset? PlannedStartTime { get; set; }
    public string? CustomerReference { get; set; }
    public string? MovementCategory { get; set; }
    public string? SpecialHandling { get; set; }

    public bool IsDeleted { get; set; }

    public List<YardTaskStep> Steps { get; set; } = [];
    public List<YardTaskValidation> Validations { get; set; } = [];
}

