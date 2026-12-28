using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace CFS.Gate.Api.Authorization;

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var requiresCustomsHoldMutationOnly = requirement.Permissions.All(
            p => string.Equals(p, "customs.hold.create", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(p, "customs.hold.release", StringComparison.OrdinalIgnoreCase));

        // 1. SuperAdmin / SystemAdmin / FullAccess bypass (never bypass customs hold create/release)
        if (!requiresCustomsHoldMutationOnly &&
            (context.User.IsInRole("SystemAdmin") ||
             context.User.HasClaim("role", "SystemAdmin") ||
             context.User.HasClaim(ClaimTypes.Role, "SystemAdmin") ||
             context.User.HasClaim("is_system_admin", "true") ||
             context.User.HasClaim("full_access", "true")))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        // 2. ClientAdmin bypass for client & site operations (never bypass customs hold create/release)
        if (!requiresCustomsHoldMutationOnly &&
            (context.User.IsInRole("ClientAdmin") ||
             context.User.HasClaim("role", "ClientAdmin") ||
             context.User.HasClaim(ClaimTypes.Role, "ClientAdmin")))
        {
            if (requirement.Permissions.Any(p => !p.StartsWith("sa.", StringComparison.OrdinalIgnoreCase)))
            {
                context.Succeed(requirement);
                return Task.CompletedTask;
            }
        }

        // 3. SiteAdmin bypass for site operations (never bypass customs hold create/release)
        if (!requiresCustomsHoldMutationOnly &&
            (context.User.IsInRole("SiteAdmin") ||
             context.User.HasClaim("role", "SiteAdmin") ||
             context.User.HasClaim(ClaimTypes.Role, "SiteAdmin")))
        {
            if (requirement.Permissions.Any(p => !p.StartsWith("sa.", StringComparison.OrdinalIgnoreCase) &&
                                                 !p.StartsWith("admin.", StringComparison.OrdinalIgnoreCase)))
            {
                context.Succeed(requirement);
                return Task.CompletedTask;
            }
        }

        // 4. Customs Officer role grants customs hold permissions + yard-inventory.manage
        var isCustomsOfficer = context.User.FindAll("role")
            .Concat(context.User.FindAll(ClaimTypes.Role))
            .Concat(context.User.FindAll("role_names"))
            .Any(c => IsCustomsOfficerRole(c.Value));

        if (isCustomsOfficer)
        {
            var customsRolePerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "customs.hold.create",
                "customs.hold.release",
                "customs.module.view",
                "yard-inventory.manage",
                "yard-inventory.view",
                "inventory.write",
                "inventory.read"
            };

            if (requirement.Permissions.Any(customsRolePerms.Contains))
            {
                context.Succeed(requirement);
                return Task.CompletedTask;
            }
        }

        // 4. Dynamic Permission Claim check (JWT 'permission' or 'permissions' claims)
        var userPerms = context.User.Claims
            .Where(c => string.Equals(c.Type, "permission", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(c.Type, "permissions", StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (userPerms.Count > 0)
        {
            foreach (var reqPerm in requirement.Permissions)
            {
                if (userPerms.Contains(reqPerm) || MatchesAlias(reqPerm, userPerms))
                {
                    context.Succeed(requirement);
                    return Task.CompletedTask;
                }
            }
        }

        return Task.CompletedTask;
    }

    private static bool MatchesAlias(string permission, HashSet<string> available)
    {
        return permission.ToLowerInvariant() switch
        {
            "gate.events.create" => available.Contains("gate-events.manage"),
            "gate-events.manage" => available.Contains("gate.events.create"),
            "gate.events.read" => available.Contains("gate-events.view") || available.Contains("gate-events.manage"),
            "gate-events.view" => available.Contains("gate.events.read") || available.Contains("gate.visits.read"),
            "gate.visits.read" => available.Contains("gate-events.view") || available.Contains("gate-events.manage"),
            "gate.images.read" => available.Contains("gate-events.view") || available.Contains("gate-events.manage"),
            "gate.devices.read" => available.Contains("gate-events.view") || available.Contains("site-settings.view") || available.Contains("site-settings.manage"),
            "gate.devices.manage" => available.Contains("gate-events.manage") || available.Contains("site-settings.manage"),
            "inventory.read" => available.Contains("yard-inventory.view") || available.Contains("yard-inventory.manage"),
            "yard-inventory.view" => available.Contains("inventory.read") || available.Contains("spot-requests.manage"),
            "inventory.write" => available.Contains("yard-inventory.manage"),
            "yard-inventory.manage" => available.Contains("inventory.write"),
            _ => false
        };
    }

    private static bool IsCustomsOfficerRole(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
            return false;

        foreach (var part in rawValue.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var compact = new string(part.Where(char.IsLetterOrDigit).ToArray());
            if (string.Equals(compact, "CustomOfficer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(compact, "CustomsOfficer", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
