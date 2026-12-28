namespace CFS.YardOps.Domain.Entities;

public sealed class UserTaskDisplaySettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ClientId { get; set; }
    public Guid SiteId { get; set; }
    public Guid UserId { get; set; }

    public string SettingsJson { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

