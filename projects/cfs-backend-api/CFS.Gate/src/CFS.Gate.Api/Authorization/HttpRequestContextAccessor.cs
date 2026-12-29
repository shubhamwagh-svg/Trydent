using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using System.Text.Json;

namespace CFS.Gate.Api.Authorization;

public sealed class HttpRequestContextAccessor(
    IHttpContextAccessor http,
    IOptions<GateAuthorizationOptions> options)
    : IRequestContextAccessor
{
    public string? GetAuthorizationHeader()
        => http.HttpContext?.Request.Headers.Authorization.FirstOrDefault();

    public RequestContext GetRequiredContext(string permission)
    {
        var ctx = GetAuthenticatedHttpContext();
        var userId = ResolveUserId(ctx.User);

        var isSystemAdmin = IsSystemAdmin(ctx.User);
        var isClientAdmin = IsClientAdmin(ctx.User);
        var isSiteAdmin = IsSiteAdmin(ctx.User);
        var isUser = IsUser(ctx.User);

        var clientId = ResolveClientIdFromHeaderAwareContext(ctx, isSystemAdmin);
        var siteId = ResolveSiteIdFromHeader(ctx);

        var siteAccess = ReadAccess(ctx.User);
        HashSet<string> roles;

        if (isSystemAdmin)
        {
            roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemAdmin"
            };
        }
        else
        {
            if (!siteAccess.TryGetValue(siteId, out roles!))
            {
                throw new ForbiddenException(
                    "The selected site is not present in the token's authorized site scope.");
            }
        }

        EnsurePermission(
            roles,
            permission,
            isSystemAdmin,
            isClientAdmin,
            isSiteAdmin,
            isUser,
            siteId,
            ctx.User);

        return new RequestContext(userId, clientId, siteId);
    }

    public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission)
    {
        var ctx = GetAuthenticatedHttpContext();
        var userId = ResolveUserId(ctx.User);

        var isSystemAdmin = IsSystemAdmin(ctx.User);
        var isClientAdmin = IsClientAdmin(ctx.User);
        var isSiteAdmin = IsSiteAdmin(ctx.User);
        var isUser = IsUser(ctx.User);

        // Operational Gate event ingestion must be anchored to tenant/site scope
        // carried by the signed Admin token. A global SystemAdmin token intentionally
        // has no tenant scope and is read-only by default, so it cannot use this flow.
        if (isSystemAdmin)
        {
            throw new ForbiddenException(
                "SystemAdmin tokens do not carry tenant/site scope for Gate event creation. Use a tenant-scoped operational token.");
        }

        var clientIds = ReadGuidClaims(ctx.User, "client_id", "client_ids");

        if (clientIds.Count == 0)
        {
            throw new ForbiddenException(
                "The token does not contain a valid client_id or client_ids claim.");
        }

        if (clientIds.Count != 1)
        {
            throw new ForbiddenException(
                "Gate event creation requires the token to resolve to exactly one client.");
        }

        var clientId = clientIds[0];
        var siteAccess = ReadAccess(ctx.User);

        if (siteAccess.Count == 0)
        {
            throw new ForbiddenException(
                "The token does not contain an authorized site scope.");
        }

        var contexts = new List<RequestContext>(siteAccess.Count);

        foreach (var (siteId, roles) in siteAccess)
        {
            if (HasPermission(
                roles,
                permission,
                isSystemAdmin: false,
                isClientAdmin,
                isSiteAdmin,
                isUser,
                ctx.User))
            {
                contexts.Add(new RequestContext(userId, clientId, siteId));
            }
        }

        if (contexts.Count == 0)
        {
            throw new ForbiddenException(
                $"Permission '{permission}' is required for at least one site represented by the token.");
        }

        return contexts;
    }

    public string GetUserName()
    {
        var ctx = http.HttpContext;
        var user = ctx?.User;
        if (user is null) return "System User";

        var firstName = user.FindFirst("first_name")?.Value?.Trim();
        var lastName = user.FindFirst("last_name")?.Value?.Trim();
        var fullName = string.Join(" ",
            new[] { firstName, lastName }.Where(v => !string.IsNullOrWhiteSpace(v)));

        var name = user.FindFirst("name")?.Value
            ?? (!string.IsNullOrWhiteSpace(fullName) ? fullName : null)
            ?? user.FindFirst(ClaimTypes.Name)?.Value
            ?? user.FindFirst("preferred_username")?.Value
            ?? user.FindFirst("unique_name")?.Value
            ?? user.FindFirst("user_name")?.Value
            ?? user.FindFirst(ClaimTypes.Email)?.Value
            ?? user.FindFirst("email")?.Value
            ?? user.FindFirst("sub")?.Value;

        return !string.IsNullOrWhiteSpace(name) ? name.Trim() : "System User";
    }

    private HttpContext GetAuthenticatedHttpContext()
    {
        var ctx = http.HttpContext
            ?? throw new UnauthorizedException("HTTP request context is unavailable.");

        if (ctx.User.Identity?.IsAuthenticated != true)
            throw new UnauthorizedException("Authentication is required.");

        return ctx;
    }

    private static Guid ResolveUserId(ClaimsPrincipal principal) =>
        FindGuid(principal, ClaimTypes.NameIdentifier)
        ?? FindGuid(principal, "sub")
        ?? FindGuid(principal, "user_id")
        ?? throw new ForbiddenException(
            "The token does not contain a valid user identifier.");

    private Guid ResolveClientIdFromHeaderAwareContext(
        HttpContext ctx,
        bool isSystemAdmin)
    {
        var headerValue = ctx.Request.Headers["X-Client-Id"].FirstOrDefault();

        if (isSystemAdmin)
        {
            if (!Guid.TryParse(headerValue, out var selectedClientId))
            {
                throw new BadRequestException(
                    "X-Client-Id header is required for SystemAdmin requests and must be a valid GUID.");
            }

            return selectedClientId;
        }

        var tokenClientIds = ReadGuidClaims(ctx.User, "client_id", "client_ids");

        if (tokenClientIds.Count == 0)
        {
            throw new ForbiddenException(
                "The token does not contain a valid client_id or client_ids claim.");
        }

        if (tokenClientIds.Count != 1)
        {
            throw new ForbiddenException(
                "The authenticated token must resolve to exactly one client for this request.");
        }

        var tokenClientId = tokenClientIds[0];

        if (!string.IsNullOrWhiteSpace(headerValue))
        {
            if (!Guid.TryParse(headerValue, out var headerClientId))
                throw new BadRequestException(
                    "X-Client-Id must be a valid GUID when supplied.");

            if (headerClientId != tokenClientId)
            {
                throw new ForbiddenException(
                    "X-Client-Id does not match the authenticated client scope.");
            }
        }

        return tokenClientId;
    }

    private static Guid ResolveSiteIdFromHeader(HttpContext ctx)
    {
        var siteHeader = ctx.Request.Headers["X-Site-Id"].FirstOrDefault()
            ?? ctx.Request.Headers["Site-ID"].FirstOrDefault();

        if (Guid.TryParse(siteHeader, out var siteId))
        {
            return siteId;
        }

        var tokenSiteIds = ReadGuidClaims(ctx.User, "site_id", "site_ids", "SiteId", "siteId");
        if (tokenSiteIds.Count == 1)
        {
            return tokenSiteIds[0];
        }

        var access = ReadAccess(ctx.User);
        if (access.Count == 1)
        {
            return access.Keys.First();
        }

        throw new BadRequestException(
            "X-Site-Id header is required and must be a valid GUID.");
    }

    private void EnsurePermission(
        IEnumerable<string> roles,
        string permission,
        bool isSystemAdmin,
        bool isClientAdmin,
        bool isSiteAdmin,
        bool isUser,
        Guid siteId,
        ClaimsPrincipal principal)
    {
        if (!HasPermission(
            roles,
            permission,
            isSystemAdmin,
            isClientAdmin,
            isSiteAdmin,
            isUser,
            principal))
        {
            if (string.Equals(permission, CFS.Gate.Application.Common.Security.GatePermissions.CustomsHoldCreate, StringComparison.OrdinalIgnoreCase))
            {
                throw new InventoryApiException(403, "Only a customs officer can create a hold.");
            }

            if (string.Equals(permission, CFS.Gate.Application.Common.Security.GatePermissions.CustomsHoldRelease, StringComparison.OrdinalIgnoreCase))
            {
                throw new InventoryApiException(403, "Only a customs officer can release a hold.");
            }

            throw new ForbiddenException(
                $"Permission '{permission}' is required for site '{siteId}'.");
        }
    }

    private bool HasPermission(
        IEnumerable<string> roles,
        string permission,
        bool isSystemAdmin,
        bool isClientAdmin,
        bool isSiteAdmin,
        bool isUser,
        ClaimsPrincipal? principal = null)
    {
        var isCustomsHoldMutation = CFS.Gate.Application.Common.Security.GatePermissions.IsCustomsHoldMutationPermission(permission);

        // 1. Direct permission claims from JWT
        if (principal is not null)
        {
            var userPerms = principal.Claims
                .Where(c => string.Equals(c.Type, "permission", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(c.Type, "permissions", StringComparison.OrdinalIgnoreCase))
                .Select(c => c.Value)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (userPerms.Count > 0)
            {
                if (userPerms.Contains(permission) || MatchesAlias(permission, userPerms))
                    return true;
            }
        }

        var roleList = roles as IReadOnlyCollection<string> ?? roles.ToArray();
        var isCustomsOfficer = roleList.Any(IsCustomsOfficerRole) ||
            (principal is not null && EnumerateRoles(principal).Any(IsCustomsOfficerRole));

        if (isCustomsHoldMutation)
        {
            // Only Customs Officer role or explicit customs.hold.create / customs.hold.release claim may hold/release.
            // Admin roles (SystemAdmin, ClientAdmin, SiteAdmin) must NOT bypass this rule.
            return isCustomsOfficer;
        }

        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (isCustomsOfficer)
        {
            allowed.Add(CFS.Gate.Application.Common.Security.GatePermissions.CustomsModuleView);
            allowed.Add(CFS.Gate.Application.Common.Security.GatePermissions.YardInventoryView);
            allowed.Add(CFS.Gate.Application.Common.Security.GatePermissions.YardInventoryManage);
            allowed.Add(CFS.Gate.Application.Common.Security.GatePermissions.InventoryRead);
            allowed.Add(CFS.Gate.Application.Common.Security.GatePermissions.InventoryWrite);
        }

        // Site-specific roles from site_role/site_access claims.
        foreach (var role in roleList)
        {
            if (options.Value.RolePermissions.TryGetValue(role, out var rolePermissions))
                allowed.UnionWith(rolePermissions);
        }

        // Existing global admin permission configuration.
        if (isSystemAdmin)
            allowed.UnionWith(options.Value.SystemAdminPermissions);

        if (isClientAdmin)
            allowed.UnionWith(options.Value.ClientAdminPermissions);

        if (isSiteAdmin)
        {
            allowed.UnionWith(options.Value.SiteAdminPermissions);
            if (options.Value.RolePermissions.TryGetValue("SiteAdmin", out var siteAdminPermissions))
                allowed.UnionWith(siteAdminPermissions);
        }

        if (isUser)
        {
            allowed.UnionWith(options.Value.UserPermissions);
            if (options.Value.RolePermissions.TryGetValue("User", out var userPermissions))
                allowed.UnionWith(userPermissions);
        }

        return allowed.Contains(permission) || MatchesAlias(permission, allowed);
    }

    private static bool IsCustomsOfficerRole(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
            return false;

        var compact = new string(role.Where(char.IsLetterOrDigit).ToArray());
        return string.Equals(compact, "CustomOfficer", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(compact, "CustomsOfficer", StringComparison.OrdinalIgnoreCase);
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
            "yard-inventory.view" => available.Contains("inventory.read"),
            "inventory.write" => available.Contains("yard-inventory.manage"),
            "yard-inventory.manage" => available.Contains("inventory.write"),
            _ => false
        };
    }

    private bool IsSystemAdmin(ClaimsPrincipal principal)
    {
        if (AnyTrue(principal, options.Value.SystemAdminClaimNames))
            return true;

        return HasRole(principal, "SystemAdmin");
    }

    private bool IsClientAdmin(ClaimsPrincipal principal)
    {
        if (AnyTrue(principal, options.Value.ClientAdminClaimNames))
            return true;

        return HasRole(principal, "ClientAdmin");
    }

    private bool IsSiteAdmin(ClaimsPrincipal principal)
    {
        if (AnyTrue(principal, options.Value.SiteAdminClaimNames))
            return true;

        return HasRole(principal, "SiteAdmin");
    }

    private bool IsUser(ClaimsPrincipal principal)
    {
        if (AnyTrue(principal, options.Value.UserClaimNames))
            return true;

        return HasRole(principal, "User");
    }

    private static bool HasRole(ClaimsPrincipal principal, string role) =>
        EnumerateRoles(principal).Any(value =>
            string.Equals(value, role, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> EnumerateRoles(ClaimsPrincipal principal)
    {
        foreach (var claim in principal.FindAll("role")
                     .Concat(principal.FindAll(ClaimTypes.Role))
                     .Concat(principal.FindAll("role_names")))
        {
            foreach (var role in ParseRoleClaimValue(claim.Value))
                yield return role;
        }
    }

    private static IReadOnlyList<string> ParseRoleClaimValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return [];

        var trimmed = value.Trim();

        if (trimmed.StartsWith("[", StringComparison.Ordinal))
        {
            try
            {
                using var document = JsonDocument.Parse(trimmed);

                if (document.RootElement.ValueKind == JsonValueKind.Array)
                {
                    return document.RootElement
                        .EnumerateArray()
                        .Where(element => element.ValueKind == JsonValueKind.String)
                        .Select(element => element.GetString())
                        .Where(role => !string.IsNullOrWhiteSpace(role))
                        .Select(role => role!.Trim())
                        .ToArray();
                }
            }
            catch (JsonException)
            {
                // Fall through to scalar parsing.
            }
        }

        return trimmed.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries |
            StringSplitOptions.TrimEntries);
    }

    private static Guid? FindGuid(
        ClaimsPrincipal principal,
        string claimName)
    {
        var value = principal.FindFirst(claimName)?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }

    private static IReadOnlyList<Guid> ReadGuidClaims(
        ClaimsPrincipal principal,
        params string[] claimNames)
    {
        var result = new HashSet<Guid>();

        foreach (var claimName in claimNames)
        {
            foreach (var claim in principal.FindAll(claimName))
            {
                AddGuids(claim.Value, result);
            }
        }

        return result.ToArray();
    }

    private static void AddGuids(
        string? rawValue,
        ISet<Guid> destination)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
            return;

        var value = rawValue.Trim();

        if (Guid.TryParse(value, out var scalarGuid))
        {
            destination.Add(scalarGuid);
            return;
        }

        if (value.StartsWith("[", StringComparison.Ordinal))
        {
            try
            {
                using var document = JsonDocument.Parse(value);

                if (document.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in document.RootElement.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String
                            && Guid.TryParse(item.GetString(), out var arrayGuid))
                        {
                            destination.Add(arrayGuid);
                        }
                    }

                    return;
                }
            }
            catch (JsonException)
            {
                // Fall through to delimited parsing.
            }
        }

        foreach (var part in value.Split(
                     [',', ';', ' '],
                     StringSplitOptions.RemoveEmptyEntries |
                     StringSplitOptions.TrimEntries))
        {
            if (Guid.TryParse(part, out var parsed))
                destination.Add(parsed);
        }
    }

    private static bool AnyTrue(
        ClaimsPrincipal principal,
        IEnumerable<string> claimNames) =>
        claimNames.Any(name =>
            principal.FindAll(name).Any(claim =>
                bool.TryParse(claim.Value, out var value) && value));

    private static Dictionary<Guid, HashSet<string>> ReadAccess(
        ClaimsPrincipal principal)
    {
        var result = new Dictionary<Guid, HashSet<string>>();

        void Add(Guid siteId, string? role)
        {
            if (!result.TryGetValue(siteId, out var roles))
            {
                roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                result[siteId] = roles;
            }

            if (!string.IsNullOrWhiteSpace(role))
                roles.Add(role.Trim());
        }

        foreach (var claim in principal.FindAll("site_role"))
        {
            var value = claim.Value;
            var separatorIndex = value.IndexOf('|');

            if (separatorIndex < 0)
                separatorIndex = value.IndexOf(':');

            if (separatorIndex > 0
                && Guid.TryParse(value[..separatorIndex], out var siteId))
            {
                Add(siteId, value[(separatorIndex + 1)..]);
            }
        }

        foreach (var claim in principal.FindAll("site_access"))
        {
            try
            {
                using var document = JsonDocument.Parse(claim.Value);

                if (document.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in document.RootElement.EnumerateArray())
                        ParseSiteAccess(item, Add);
                }
                else
                {
                    ParseSiteAccess(document.RootElement, Add);
                }
            }
            catch (JsonException)
            {
                // site_access is optional. A malformed claim never grants access.
            }
        }

        var siteClaims = ReadGuidClaims(principal, "site_id", "site_ids");

        foreach (var siteId in siteClaims)
            Add(siteId, null);

        // A generic role can only be safely associated with a site when exactly
        // one site is represented. Multi-site tokens should carry site_role or
        // site_access so roles remain site-specific.
        if (siteClaims.Count == 1)
        {
            foreach (var role in EnumerateRoles(principal))
                Add(siteClaims[0], role);
        }

        return result;
    }

    private static void ParseSiteAccess(
        JsonElement element,
        Action<Guid, string?> add)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return;

        string? site = null;

        if (element.TryGetProperty("siteId", out var siteIdProperty))
            site = siteIdProperty.GetString();
        else if (element.TryGetProperty("site_id", out var siteIdSnakeProperty))
            site = siteIdSnakeProperty.GetString();

        if (!Guid.TryParse(site, out var siteId))
            return;

        if (element.TryGetProperty("role", out var roleProperty)
            && roleProperty.ValueKind == JsonValueKind.String)
        {
            add(siteId, roleProperty.GetString());
        }

        if (element.TryGetProperty("roleName", out var roleNameProperty)
            && roleNameProperty.ValueKind == JsonValueKind.String)
        {
            add(siteId, roleNameProperty.GetString());
        }

        if (element.TryGetProperty("roles", out var rolesProperty)
            && rolesProperty.ValueKind == JsonValueKind.Array)
        {
            foreach (var role in rolesProperty.EnumerateArray())
            {
                if (role.ValueKind == JsonValueKind.String)
                    add(siteId, role.GetString());
            }
        }
    }
}
