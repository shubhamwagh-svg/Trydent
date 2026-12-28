namespace CFS.YardOps.Domain.Entities;

public sealed class UserDisplaySettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string SettingsJson { get; set; } = "null";
    public DateTimeOffset? SavedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
