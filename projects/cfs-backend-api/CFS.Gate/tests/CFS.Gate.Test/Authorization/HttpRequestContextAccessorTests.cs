using System.Security.Claims;
using CFS.Gate.Api.Authorization;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Xunit;

namespace CFS.Gate.Test;

public sealed class HttpRequestContextAccessorTests
{
    [Fact]
    public void SystemAdminRequiresClientAndSiteHeaders()
    {
        var userId = Guid.NewGuid();
        var accessor = CreateAccessor(
            Claims(userId, new Claim("role", "SystemAdmin")),
            new GateAuthorizationOptions
            {
                SystemAdminPermissions = [GatePermissions.DevicesRead]
            });

        Assert.Throws<BadRequestException>(() =>
            accessor.GetRequiredContext(GatePermissions.DevicesRead));
    }

    [Fact]
    public void SystemAdminCanUseConfiguredReadPermissionWithSelectedTenant()
    {
        var userId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();

        var accessor = CreateAccessor(
            Claims(userId, new Claim("role", "SystemAdmin")),
            new GateAuthorizationOptions
            {
                SystemAdminPermissions = [GatePermissions.DevicesRead]
            },
            clientId,
            siteId);

        var context = accessor.GetRequiredContext(GatePermissions.DevicesRead);

        Assert.Equal(userId, context.UserId);
        Assert.Equal(clientId, context.ClientId);
        Assert.Equal(siteId, context.SiteId);
    }

    [Fact]
    public void SystemAdminCannotUsePermissionNotConfiguredForSystemAdmin()
    {
        var accessor = CreateAccessor(
            Claims(Guid.NewGuid(), new Claim("role", "SystemAdmin")),
            new GateAuthorizationOptions
            {
                SystemAdminPermissions = [GatePermissions.DevicesRead]
            },
            Guid.NewGuid(),
            Guid.NewGuid());

        Assert.Throws<ForbiddenException>(() =>
            accessor.GetRequiredContext(GatePermissions.DevicesManage));
    }

    [Fact]
    public void SiteUserCannotSelectSiteOutsideSignedTokenScope()
    {
        var userId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var allowedSite = Guid.NewGuid();
        var selectedSite = Guid.NewGuid();

        var accessor = CreateAccessor(
            Claims(
                userId,
                new Claim("client_id", clientId.ToString()),
                new Claim("site_role", $"{allowedSite}|Viewer")),
            new GateAuthorizationOptions
            {
                RolePermissions = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Viewer"] = [GatePermissions.DevicesRead]
                }
            },
            null,
            selectedSite);

        Assert.Throws<ForbiddenException>(() =>
            accessor.GetRequiredContext(GatePermissions.DevicesRead));
    }

    [Fact]
    public void NonSystemAdminCannotOverrideClientIdHeader()
    {
        var tokenClient = Guid.NewGuid();
        var site = Guid.NewGuid();

        var accessor = CreateAccessor(
            Claims(
                Guid.NewGuid(),
                new Claim("client_id", tokenClient.ToString()),
                new Claim("site_role", $"{site}|Viewer")),
            new GateAuthorizationOptions
            {
                RolePermissions = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Viewer"] = [GatePermissions.DevicesRead]
                }
            },
            Guid.NewGuid(),
            site);

        Assert.Throws<ForbiddenException>(() =>
            accessor.GetRequiredContext(GatePermissions.DevicesRead));
    }

    [Fact]
    public void SiteAccessRolesArrayIsSupported()
    {
        var client = Guid.NewGuid();
        var site = Guid.NewGuid();
        var siteAccess = $"{{\"siteId\":\"{site}\",\"roles\":[\"Viewer\",\"Operator\"]}}";

        var accessor = CreateAccessor(
            Claims(
                Guid.NewGuid(),
                new Claim("client_id", client.ToString()),
                new Claim("site_access", siteAccess)),
            new GateAuthorizationOptions
            {
                RolePermissions = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Operator"] = [GatePermissions.GateEventsCreate]
                }
            },
            null,
            site);

        var context = accessor.GetRequiredContext(GatePermissions.GateEventsCreate);
        Assert.Equal(client, context.ClientId);
        Assert.Equal(site, context.SiteId);
    }


    [Fact]
    public void GateEventContextUsesClientAndSiteFromTokenWithoutTenantHeaders()
    {
        var userId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();

        var accessor = CreateAccessor(
            Claims(
                userId,
                new Claim("client_id", clientId.ToString()),
                new Claim("site_id", siteId.ToString()),
                new Claim("role", "Operator")),
            new GateAuthorizationOptions
            {
                RolePermissions = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Operator"] = [GatePermissions.GateEventsCreate]
                }
            });

        var contexts = accessor.GetRequiredTokenContexts(GatePermissions.GateEventsCreate);

        var context = Assert.Single(contexts);
        Assert.Equal(userId, context.UserId);
        Assert.Equal(clientId, context.ClientId);
        Assert.Equal(siteId, context.SiteId);
    }

    [Fact]
    public void GateEventContextSupportsPluralAdminClaimsAndSiteSpecificRoles()
    {
        var userId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var site1 = Guid.NewGuid();
        var site2 = Guid.NewGuid();

        var accessor = CreateAccessor(
            Claims(
                userId,
                new Claim("client_ids", $"[\"{clientId}\"]"),
                new Claim("site_ids", $"[\"{site1}\",\"{site2}\"]"),
                new Claim("site_role", $"{site1}|Viewer"),
                new Claim("site_role", $"{site2}|Operator")),
            new GateAuthorizationOptions
            {
                RolePermissions = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Viewer"] = [GatePermissions.VisitsRead],
                    ["Operator"] = [GatePermissions.GateEventsCreate]
                }
            });

        var contexts = accessor.GetRequiredTokenContexts(GatePermissions.GateEventsCreate);

        var context = Assert.Single(contexts);
        Assert.Equal(clientId, context.ClientId);
        Assert.Equal(site2, context.SiteId);
    }

    [Fact]
    public void SiteAdminCanUseConfiguredSiteAdminPermissions()
    {
        var userId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();

        var accessor = CreateAccessor(
            Claims(
                userId,
                new Claim("client_id", clientId.ToString()),
                new Claim("site_id", siteId.ToString()),
                new Claim("is_site_admin", "true")),
            new GateAuthorizationOptions
            {
                SiteAdminPermissions = [GatePermissions.DevicesManage]
            },
            clientId,
            siteId);

        var context = accessor.GetRequiredContext(GatePermissions.DevicesManage);

        Assert.Equal(userId, context.UserId);
        Assert.Equal(clientId, context.ClientId);
        Assert.Equal(siteId, context.SiteId);
    }

    [Fact]
    public void UserCanUseConfiguredUserPermissions()
    {
        var userId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();

        var accessor = CreateAccessor(
            Claims(
                userId,
                new Claim("client_id", clientId.ToString()),
                new Claim("site_id", siteId.ToString()),
                new Claim("is_user", "true")),
            new GateAuthorizationOptions
            {
                UserPermissions = [GatePermissions.VisitsRead]
            },
            clientId,
            siteId);

        var context = accessor.GetRequiredContext(GatePermissions.VisitsRead);

        Assert.Equal(userId, context.UserId);
        Assert.Equal(clientId, context.ClientId);
        Assert.Equal(siteId, context.SiteId);
    }

    [Fact]
    public void SystemAdminCannotCreateGateEventWithoutSignedTenantScope()
    {
        var accessor = CreateAccessor(
            Claims(Guid.NewGuid(), new Claim("role", "SystemAdmin")),
            new GateAuthorizationOptions
            {
                SystemAdminPermissions = [GatePermissions.GateEventsCreate]
            });

        Assert.Throws<ForbiddenException>(() =>
            accessor.GetRequiredTokenContexts(GatePermissions.GateEventsCreate));
    }

    private static HttpRequestContextAccessor CreateAccessor(
        IEnumerable<Claim> claims,
        GateAuthorizationOptions authorizationOptions,
        Guid? clientHeader = null,
        Guid? siteHeader = null)
    {
        var identity = new ClaimsIdentity(claims, "Bearer");
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(identity)
        };

        if (clientHeader.HasValue)
            httpContext.Request.Headers["X-Client-Id"] = clientHeader.Value.ToString();

        if (siteHeader.HasValue)
            httpContext.Request.Headers["X-Site-Id"] = siteHeader.Value.ToString();

        return new HttpRequestContextAccessor(
            new HttpContextAccessor { HttpContext = httpContext },
            Options.Create(authorizationOptions));
    }

    private static Claim[] Claims(Guid userId, params Claim[] claims) =>
        [new Claim("sub", userId.ToString()), .. claims];
}
