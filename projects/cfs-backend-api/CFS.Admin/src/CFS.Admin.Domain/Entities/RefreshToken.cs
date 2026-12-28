namespace CFS.Admin.Domain;

public sealed class RefreshToken : Entity 
{ 
    public Guid Id { get; set; } = Guid.CreateVersion7(); 
    public long UserDatabaseId { get; set; } 
    public User User { get; set; } = null!; 
    public required string TokenHash { get; set; } 
    public Guid FamilyId { get; set; } 
    public DateTimeOffset ExpiresAt { get; set; } 
    public DateTimeOffset? RevokedAt { get; set; } 
    public Guid? ReplacedByTokenId { get; set; } 
    public string? CreatedByIp { get; set; } 
    public string? RevokedByIp { get; set; } 
    public bool IsActive => RevokedAt is null && ExpiresAt > DateTimeOffset.UtcNow; 
}
