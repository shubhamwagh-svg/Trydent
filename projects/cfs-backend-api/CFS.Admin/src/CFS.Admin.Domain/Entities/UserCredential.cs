namespace CFS.Admin.Domain;

public sealed class UserCredential 
{ 
    public long UserDatabaseId { get; set; } 
    public User User { get; set; } = null!; 
    public required string PasswordHash { get; set; } 
    public DateTimeOffset PasswordChangedAt { get; set; } = DateTimeOffset.UtcNow; 
    public bool MustChangePassword { get; set; } 
}
