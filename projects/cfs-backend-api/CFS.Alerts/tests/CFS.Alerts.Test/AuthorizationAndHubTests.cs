using System.Security.Claims;
using System.Security.Cryptography;
using CFS.Alerts.Api.Authorization;
using CFS.Alerts.Api.Hubs;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace CFS.Alerts.Test;

public sealed class AuthorizationAndHubTests
{
    [Fact]
    public void HttpRequestContextAccessor_RejectsNonSystemAdminClientOverride()
    {
        var tokenClientId = Guid.NewGuid();
        var otherClientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var ctx = new DefaultHttpContext();
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", userId.ToString()),
            new Claim("client_id", tokenClientId.ToString()),
            new Claim("site_id", siteId.ToString()),
            new Claim("role", "SiteAdmin")
        ], "Bearer"));
        ctx.Request.Headers["X-Client-Id"] = otherClientId.ToString();
        ctx.Request.Headers["X-Site-Id"] = siteId.ToString();

        var accessor = new HttpRequestContextAccessor(new HttpContextAccessor { HttpContext = ctx });
        Assert.Throws<ForbiddenException>(() => accessor.GetRequiredContext());
    }

    [Fact]
    public void HttpRequestContextAccessor_AllowsSystemAdminCrossTenantSelection()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var ctx = new DefaultHttpContext();
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", userId.ToString()),
            new Claim("role", "SystemAdmin")
        ], "Bearer"));
        ctx.Request.Headers["X-Client-Id"] = clientId.ToString();
        ctx.Request.Headers["X-Site-Id"] = siteId.ToString();

        var accessor = new HttpRequestContextAccessor(new HttpContextAccessor { HttpContext = ctx });
        var reqCtx = accessor.GetRequiredContext();

        Assert.Equal(clientId, reqCtx.ClientId);
        Assert.Equal(siteId, reqCtx.SiteId);
        Assert.True(reqCtx.IsSystemAdmin);
        Assert.True(reqCtx.IsSeniorCfsStaff);
    }

    [Theory]
    [InlineData("tasks.view", "alerts.view", true)]
    [InlineData("gate-events.manage", "alerts.resolve", true)]
    [InlineData("yard-inventory.view", "devices.view", true)]
    [InlineData("alerts.view", "alerts.rules.manage", false)]
    public async Task PermissionHandler_MapsExistingCfsAdminPermissionsCleanly(
        string userPermission, string requiredPermission, bool shouldSucceed)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", Guid.NewGuid().ToString()),
            new Claim("permission", userPermission)
        ], "Bearer"));

        var req = new PermissionRequirement([requiredPermission]);
        var authCtx = new AuthorizationHandlerContext([req], user, null);
        var handler = new PermissionAuthorizationHandler();
        await handler.HandleAsync(authCtx);

        Assert.Equal(shouldSucceed, authCtx.HasSucceeded);
    }

    [Fact]
    public void SignalRDispatcher_TargetsSiteOperatorEquipmentAndTaskGroupsForTablets()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var alert = new AlertDto(
            "ALT-000001", Guid.NewGuid(), "OPERATOR_WRONG_CONTAINER", "OPERATOR", "CRITICAL", "OPEN",
            "Title", "Desc", clientId, siteId, "CSQU3054383", "TSK-10", null, null, null,
            null, null, null, null, "OP-7", "RS-2", null, null,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(5),
            [], [], "STOP_TASK", "PN_120", null, null, null, 0, null, null, null, null, null, 1, DateTimeOffset.UtcNow, null, null);

        var groups = SignalRAlertRealtimeDispatcher.BuildAlertGroups(clientId, siteId, alert);
        Assert.Equal(4, groups.Count);
        Assert.Contains(AlertsHub.SiteGroup(clientId, siteId), groups);
        Assert.Contains(AlertsHub.OperatorGroup(clientId, siteId, "OP-7"), groups);
        Assert.Contains(AlertsHub.EquipmentGroup(clientId, siteId, "RS-2"), groups);
        Assert.Contains(AlertsHub.TaskGroup(clientId, siteId, "TSK-10"), groups);
    }

    [Fact]
    public void JwtPublicKeyLoader_SupportsMultipleKeysAndRejectsPrivateKeys()
    {
        using var rsa = RSA.Create(2048);
        var pubPem = rsa.ExportSubjectPublicKeyInfoPem();
        var privPem = rsa.ExportPkcs8PrivateKeyPem();

        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Keys:0:KeyId"] = "cfs-admin-rsa-1",
                ["Jwt:Keys:0:PublicKeyPem"] = pubPem,
                ["Jwt:Keys:1:KeyId"] = "cfs-admin-rsa-2",
                ["Jwt:Keys:1:PublicKeyPem"] = pubPem
            })
            .Build();

        var keys = JwtPublicKeyLoader.LoadAll(cfg, new StubHostEnvironment());
        Assert.Equal(2, keys.Count);
        Assert.Equal("cfs-admin-rsa-1", keys[0].KeyId);
        Assert.Equal("cfs-admin-rsa-2", keys[1].KeyId);

        var badCfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Keys:0:KeyId"] = "bad",
                ["Jwt:Keys:0:PublicKeyPem"] = privPem
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() => JwtPublicKeyLoader.LoadAll(badCfg, new StubHostEnvironment()));
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "CFS.Alerts.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
