namespace CFS.Admin.Domain;

public sealed class Permission
{
    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Label { get; set; }
    public required string GroupCode { get; set; }
    public required string GroupName { get; set; }
    public string? Icon { get; set; }
    public required string Portal { get; set; } // "Site" or "Admin"
    public int DisplayOrder { get; set; }

    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}
