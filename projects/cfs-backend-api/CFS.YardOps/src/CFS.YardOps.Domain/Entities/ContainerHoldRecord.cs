namespace CFS.YardOps.Domain.Entities;

public sealed class ContainerHoldRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }

    public string ContainerNo { get; set; } = string.Empty;
    public string Type { get; set; } = "Customs";
    public string Reason { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset Since { get; set; } = DateTimeOffset.UtcNow;
}

