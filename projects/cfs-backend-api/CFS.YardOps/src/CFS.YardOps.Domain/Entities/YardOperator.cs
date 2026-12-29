namespace CFS.YardOps.Domain.Entities;

public sealed class YardOperator
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public string OperatorId { get; set; } = string.Empty; // e.g. OP-01
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = "Available"; // Available, Busy, Offline
    public string Role { get; set; } = "Operator";
}

