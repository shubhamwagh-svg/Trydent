using System.Security.Claims;
using CFS.YardOps.Api.Authorization;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class AuthorizationTests
{
    [Fact]
    public async Task PermissionAuthorizationHandler_WhenUserHasSpotRequestsManage_AllowsYardInventoryView()
    {
        var handler = new PermissionAuthorizationHandler();
        var requirement = new PermissionRequirement("yard-inventory.view");

        var claims = new List<Claim>
        {
            new("role", "StackerOperator"),
            new("permission", "spot-requests.manage")
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var user = new ClaimsPrincipal(identity);
        var context = new AuthorizationHandlerContext([requirement], user, null);

        await handler.HandleAsync(context);

        Assert.True(context.HasSucceeded);
    }

    [Fact]
    public async Task PermissionAuthorizationHandler_WhenUserLacksPermission_Fails()
    {
        var handler = new PermissionAuthorizationHandler();
        var requirement = new PermissionRequirement("yard-inventory.view");

        var claims = new List<Claim>
        {
            new("role", "StackerOperator"),
            new("permission", "some-other-permission")
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var user = new ClaimsPrincipal(identity);
        var context = new AuthorizationHandlerContext([requirement], user, null);

        await handler.HandleAsync(context);

        Assert.False(context.HasSucceeded);
    }
}
