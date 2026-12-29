using CFS.Admin.Domain;
using Xunit;

namespace CFS.Admin.Tests;

public sealed class CustomsOfficerPermissionsTests
{
    [Theory]
    [InlineData(SystemRoles.CustomOfficer)]
    [InlineData(SystemRoles.CustomsOfficer)]
    public void RolePermissionCatalog_GrantsHoldAndInventoryManagePermissions_ToCustomsOfficerOnly(string role)
    {
        var perms = RolePermissionCatalog.Resolve([role]);

        Assert.Contains(Permissions.CustomsHoldCreate, perms);
        Assert.Contains(Permissions.CustomsHoldRelease, perms);
        Assert.Contains(Permissions.CustomsModuleView, perms);
        Assert.Contains(Permissions.YardInventoryManage, perms);
    }

    [Theory]
    [InlineData(SystemRoles.SystemAdmin)]
    [InlineData(SystemRoles.ClientAdmin)]
    [InlineData(SystemRoles.SiteAdmin)]
    [InlineData(SystemRoles.User)]
    public void RolePermissionCatalog_DoesNotGrantHoldMutationPermissions_ToNonCustomsRoles(string role)
    {
        var perms = RolePermissionCatalog.Resolve([role]);

        Assert.DoesNotContain(Permissions.CustomsHoldCreate, perms);
        Assert.DoesNotContain(Permissions.CustomsHoldRelease, perms);
    }
}
