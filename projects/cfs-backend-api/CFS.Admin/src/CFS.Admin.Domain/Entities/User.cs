namespace CFS.Admin.Domain;

public sealed class User : Entity 
{
    public Guid Id { get; set; } = Guid.CreateVersion7(); 
    public required string UserName { get; set; } 
    public required string NormalizedUserName { get; set; } 
    public required string FirstName { get; set; } 
    public required string LastName { get; set; } 
    public string? Email { get; set; } 
    public string? NormalizedEmail { get; set; } 
    public string? MobileNumber { get; set; } 
    public string? Designation { get; set; }
    public string Status { get; set; } = "Active"; // Active, Inactive, Locked, Invited
    public bool IsActive { get; set; } = true; 
    public bool IsSystemAdmin { get; set; } 
    public bool EmailVerified { get; set; } 
    public bool TwoFactorEnabled { get; set; }
    public int FailedLoginCount { get; set; } 
    public DateTimeOffset? LockoutEnd { get; set; } 
    public int TokenVersion { get; set; } = 1; 
    public DateTimeOffset? LastLoginAt { get; set; } 
    public string? InvitationTokenHash { get; set; }
    public DateTimeOffset? InvitationExpiry { get; set; }
    public string? InvitedBy { get; set; }
    public string? InvitationStatus { get; set; }
    public string? CreatedBy { get; set; }
    public string? UpdatedBy { get; set; }
    public UserCredential Credential { get; set; } = null!; 
    public List<UserSite> UserSites { get; set; } = []; 
    public List<UserClientRole> ClientRoles { get; set; } = []; 
    public List<RefreshToken> RefreshTokens { get; set; } = []; 
}
