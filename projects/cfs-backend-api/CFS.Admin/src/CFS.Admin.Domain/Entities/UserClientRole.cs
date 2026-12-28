namespace CFS.Admin.Domain;

public sealed class UserClientRole : Entity 
{ 
    public long UserDatabaseId { get; set; } 
    public User User { get; set; } = null!; 
    public long ClientDatabaseId { get; set; } 
    public Client Client { get; set; } = null!; 
    public int RoleId { get; set; } 
    public Role Role { get; set; } = null!; 
    public bool IsActive { get; set; } = true; 
}
