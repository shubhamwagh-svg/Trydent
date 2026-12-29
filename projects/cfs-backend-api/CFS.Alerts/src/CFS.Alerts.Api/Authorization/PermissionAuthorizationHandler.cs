using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace CFS.Alerts.Api.Authorization;

public sealed class PermissionRequirement(IReadOnlyCollection<string> permissions) : IAuthorizationRequirement
{
    public IReadOnlyCollection<string> Permissions { get; } = permissions;
}

public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        var policy = await base.GetPolicyAsync(policyName);
        if (policy is not null) return policy;

        var permissions = policyName.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (permissions.Length == 0) return null;

        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(permissions))
            .Build();
    }
}

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private static readonly string[] ViewCompatPermissions =
    [
        "tasks.view", "gate-events.view", "yard-inventory.view", "yard-maps.view", "site.view", "sa.notifications.view"
    ];

    private static readonly string[] ManageCompatPermissions =
    [
        "tasks.manage", "gate-events.manage", "yard-inventory.manage", "site-settings.manage"
    ];

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return Task.CompletedTask;
        }

        // 1. SystemAdmin / FullAccess bypass
        if (context.User.IsInRole("SystemAdmin") ||
            context.User.HasClaim("role", "SystemAdmin") ||
            context.User.HasClaim(ClaimTypes.Role, "SystemAdmin") ||
            context.User.HasClaim("is_system_admin", "true") ||
            context.User.HasClaim("full_access", "true"))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        // 2. ClientAdmin & SiteAdmin bypass for site-level alerts/devices operations
        if (context.User.IsInRole("ClientAdmin") || context.User.HasClaim("role", "ClientAdmin") ||
            context.User.IsInRole("SiteAdmin") || context.User.HasClaim("role", "SiteAdmin"))
        {
            if (requirement.Permissions.Any(p => !p.StartsWith("sa.", StringComparison.OrdinalIgnoreCase)))
            {
                context.Succeed(requirement);
                return Task.CompletedTask;
            }
        }

        // 3. Explicit permission claims from CFS.Admin JWT
        var userPermissions = context.User.Claims
            .Where(c => string.Equals(c.Type, "permission", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(c.Type, "permissions", StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Compatibility mapping with existing CFS.Admin Site Portal permissions
        if (ViewCompatPermissions.Any(userPermissions.Contains))
        {
            userPermissions.Add("alerts.view");
            userPermissions.Add("devices.view");
        }

        if (ManageCompatPermissions.Any(userPermissions.Contains))
        {
            userPermissions.Add("alerts.manage");
            userPermissions.Add("alerts.resolve");
            userPermissions.Add("devices.manage");
        }

        if (requirement.Permissions.Any(userPermissions.Contains))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
