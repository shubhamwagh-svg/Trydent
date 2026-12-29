namespace CFS.Admin.Domain;

public static class RolePermissionCatalog
{
    private static readonly IReadOnlyDictionary<string, string[]> Map = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [SystemRoles.SystemAdmin] = [Permissions.ClientView, Permissions.ClientManage, Permissions.SiteView, Permissions.SiteManage, Permissions.UserView, Permissions.UserManage, Permissions.RoleAssign],
        [SystemRoles.ClientAdmin] = [Permissions.ClientView, Permissions.SiteView, Permissions.SiteManage, Permissions.UserView, Permissions.UserManage, Permissions.RoleAssign],
        [SystemRoles.SiteAdmin] = [Permissions.SiteView, Permissions.SiteManage, Permissions.UserView, Permissions.UserManage, Permissions.RoleAssign],
        [SystemRoles.User] = [Permissions.SiteView],
        [SystemRoles.CustomOfficer] = [Permissions.CustomsHoldCreate, Permissions.CustomsHoldRelease, Permissions.CustomsModuleView, Permissions.YardInventoryManage, Permissions.YardInventoryView, Permissions.SiteView],
        [SystemRoles.CustomsOfficer] = [Permissions.CustomsHoldCreate, Permissions.CustomsHoldRelease, Permissions.CustomsModuleView, Permissions.YardInventoryManage, Permissions.YardInventoryView, Permissions.SiteView]
    };

    public static IReadOnlyCollection<string> Resolve(IEnumerable<string> roles) => roles
        .Distinct(StringComparer.Ordinal)
        .SelectMany(role => Map.TryGetValue(role, out var permissions) ? permissions : [])
        .Distinct(StringComparer.Ordinal)
        .ToArray();
}
