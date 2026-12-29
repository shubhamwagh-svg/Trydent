using System.Security.Claims;
using CFS.Admin.Domain;
using Microsoft.AspNetCore.Authorization;

namespace CFS.Admin.Infrastructure.Security;

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        // 1. SuperAdmin / SystemAdmin / FullAccess bypass
        if (context.User.IsInRole(SystemRoles.SystemAdmin) ||
            context.User.HasClaim("role", SystemRoles.SystemAdmin) ||
            context.User.HasClaim(ClaimTypes.Role, SystemRoles.SystemAdmin) ||
            context.User.HasClaim("is_system_admin", "true") ||
            context.User.HasClaim("full_access", "true"))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        // 2. ClientAdmin bypass for non-system admin permissions
        if (context.User.IsInRole(SystemRoles.ClientAdmin) ||
            context.User.HasClaim("role", SystemRoles.ClientAdmin) ||
            context.User.HasClaim(ClaimTypes.Role, SystemRoles.ClientAdmin))
        {
            if (requirement.Permissions.Any(p => !p.StartsWith("sa.", StringComparison.OrdinalIgnoreCase)))
            {
                context.Succeed(requirement);
                return Task.CompletedTask;
            }
        }

        // 3. SiteAdmin bypass for site permissions
        if (context.User.IsInRole(SystemRoles.SiteAdmin) ||
            context.User.HasClaim("role", SystemRoles.SiteAdmin) ||
            context.User.HasClaim(ClaimTypes.Role, SystemRoles.SiteAdmin))
        {
            if (requirement.Permissions.Any(p => !p.StartsWith("sa.", StringComparison.OrdinalIgnoreCase) &&
                                                 !p.StartsWith("admin.", StringComparison.OrdinalIgnoreCase)))
            {
                context.Succeed(requirement);
                return Task.CompletedTask;
            }
        }

        // 4. Dynamic Permission Claim check (JWT 'permission' or 'permissions' claims)
        var userPermissions = context.User.Claims
            .Where(c => string.Equals(c.Type, "permission", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(c.Type, "permissions", StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // If any user has 'spot-requests.manage', also provide 'yard-inventory.view'
        if (userPermissions.Contains("spot-requests.manage"))
        {
            userPermissions.Add("yard-inventory.view");
        }

        if (requirement.Permissions.Any(p => userPermissions.Contains(p)))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        return Task.CompletedTask;
    }
}
