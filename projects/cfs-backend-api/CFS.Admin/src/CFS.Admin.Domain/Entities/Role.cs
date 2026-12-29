namespace CFS.Admin.Domain;

public sealed class Role 
{ 
    public int Id { get; set; } 
    public required string Name { get; set; } 
    public required string DisplayName { get; set; } 
    public RoleScope Scope { get; set; } 
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public bool FullAccess { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }

    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}
