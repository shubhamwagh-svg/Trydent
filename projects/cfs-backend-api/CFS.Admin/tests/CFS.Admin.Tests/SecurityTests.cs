using Xunit;
using CFS.Admin.Domain;
using CFS.Admin.Infrastructure;

namespace CFS.Admin.Tests;

public sealed class SecurityTests
{
    [Fact]
    public void ClientAdmin_HasClientAndUserManagementPermissions_ButNotSystemRole()
    {
        var permissions = RolePermissionCatalog.Resolve([SystemRoles.ClientAdmin]);

        Assert.Contains(Permissions.ClientView, permissions);
        Assert.Contains(Permissions.SiteManage, permissions);
        Assert.Contains(Permissions.UserManage, permissions);
        Assert.Contains(Permissions.RoleAssign, permissions);
        Assert.DoesNotContain(Permissions.ClientManage, permissions);
    }

    [Fact]
    public void SiteAdmin_HasOnlySiteScopedAdministrativePermissions()
    {
        var permissions = RolePermissionCatalog.Resolve([SystemRoles.SiteAdmin]);

        Assert.Contains(Permissions.SiteView, permissions);
        Assert.Contains(Permissions.UserManage, permissions);
        Assert.Contains(Permissions.RoleAssign, permissions);
        Assert.DoesNotContain(Permissions.ClientManage, permissions);
        Assert.Contains(Permissions.SiteManage, permissions);
    }

    [Fact]
    public void PasswordHasher_RoundTripsAndRejectsWrongPassword()
    {
        var service = new PasswordService();
        var user = NewUser();
        const string password = "Cfs-Strong!Password2026";

        var hash = service.Hash(user, password);

        Assert.NotEqual(password, hash);
        Assert.True(service.Verify(user, hash, password));
        Assert.False(service.Verify(user, hash, "Wrong-Password!2026"));
    }

    private static User NewUser() => new()
    {
        UserName = "test.user",
        NormalizedUserName = "TEST.USER",
        FirstName = "Test",
        LastName = "User"
    };
}
