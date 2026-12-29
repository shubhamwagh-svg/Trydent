namespace CFS.Admin.Domain;

public sealed class PasswordResetToken : Entity 
{ 
    public Guid Id { get; set; } = Guid.CreateVersion7(); 
    public long UserDatabaseId { get; set; } 
    public User User { get; set; } = null!; 
    public required string TokenHash { get; set; } 
    public DateTimeOffset ExpiresAt { get; set; } 
    public DateTimeOffset? UsedAt { get; set; } 
    public bool IsActive => UsedAt is null && ExpiresAt > DateTimeOffset.UtcNow; 
}
