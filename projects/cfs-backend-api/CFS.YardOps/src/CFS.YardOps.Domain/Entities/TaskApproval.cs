using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Domain.Entities;

public sealed class TaskApproval
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public string? TaskId { get; set; }
    public string ContainerNo { get; set; } = string.Empty;
    public string FromSlot { get; set; } = string.Empty;
    public string ToSlot { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;

    public TaskType Type { get; set; } = TaskType.DROP;
    public TaskPriority Priority { get; set; } = TaskPriority.MEDIUM;
    public string? EquipmentId { get; set; }
    public DateTimeOffset Due { get; set; }

    public ApprovalStatus Status { get; set; } = ApprovalStatus.PENDING;
    public string RequestedBy { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public string? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? RejectionReason { get; set; }
}

