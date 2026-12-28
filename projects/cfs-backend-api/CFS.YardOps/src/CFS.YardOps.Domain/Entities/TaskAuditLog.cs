namespace CFS.YardOps.Domain.Entities;

public sealed class TaskAuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public string? TaskId { get; set; }
    public string Entity { get; set; } = "task";
    public string Action { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string PerformedBy { get; set; } = string.Empty;
    public DateTimeOffset PerformedAt { get; set; } = DateTimeOffset.UtcNow;
}

