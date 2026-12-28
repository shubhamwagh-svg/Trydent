namespace CFS.YardOps.Domain.Entities;

public sealed class YardTaskValidation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TaskId { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public bool Passed { get; set; }
}

