namespace CFS.Admin.Domain;

public sealed class UserSite : Entity 
{
    public long UserDatabaseId { get; set; } 
    public User User { get; set; } = null!; 
    public long SiteDatabaseId { get; set; } 
    public Site Site { get; set; } = null!; 
    public int RoleId { get; set; } 
    public Role Role { get; set; } = null!; 
    public bool IsActive { get; set; } = true; 
}
