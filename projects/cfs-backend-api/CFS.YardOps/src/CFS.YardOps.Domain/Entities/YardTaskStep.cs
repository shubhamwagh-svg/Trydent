using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Domain.Entities;

public sealed class YardTaskStep
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TaskId { get; set; } = string.Empty;
    public int No { get; set; } // 1, 2, 3
    public string Label { get; set; } = string.Empty;
    public StepState State { get; set; } = StepState.PENDING;
    public DateTimeOffset? CompletedAt { get; set; }
}

