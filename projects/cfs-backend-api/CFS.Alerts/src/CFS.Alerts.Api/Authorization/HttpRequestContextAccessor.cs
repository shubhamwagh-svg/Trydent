using System.Security.Claims;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Common;

namespace CFS.Alerts.Api.Authorization;

public sealed class HttpRequestContextAccessor(IHttpContextAccessor accessor) : IRequestContextAccessor
{
    public RequestContext GetRequiredContext()
    {
        var httpContext = accessor.HttpContext
            ?? throw new ForbiddenException("HTTP context unavailable.");

        var user = httpContext.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            throw new ForbiddenException("Authentication required.");
        }

        var roles = user.Claims
            .Where(c => string.Equals(c.Type, "role", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(c.Type, ClaimTypes.Role, StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var permissions = user.Claims
            .Where(c => string.Equals(c.Type, "permission", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(c.Type, "permissions", StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var isSystemAdmin = roles.Any(r => string.Equals(r, "SystemAdmin", StringComparison.OrdinalIgnoreCase)) ||
                            user.HasClaim("is_system_admin", "true");

        var userId = GetGuidClaim(user, ClaimTypes.NameIdentifier, "sub", "user_id");
        var email = user.FindFirst("email")?.Value
            ?? user.FindFirst(ClaimTypes.Email)?.Value;
        var userName = user.FindFirst("unique_name")?.Value
            ?? user.FindFirst("name")?.Value
            ?? user.FindFirst(ClaimTypes.Name)?.Value
            ?? email
            ?? userId.ToString();

        var allowedClients = GetGuidClaims(user, "client_id", "client_ids");
        var allowedSites = GetGuidClaims(user, "site_id", "site_ids");

        var headerClientRaw = httpContext.Request.Headers["X-Client-Id"].FirstOrDefault();
        var headerSiteRaw = httpContext.Request.Headers["X-Site-Id"].FirstOrDefault();

        Guid clientId;
        if (Guid.TryParse(headerClientRaw, out var headerClient) && headerClient != Guid.Empty)
        {
            // Tenant isolation: non-SystemAdmin cannot override client_id with an X-Client-Id header
            if (!isSystemAdmin && allowedClients.Count > 0 && !allowedClients.Contains(headerClient))
            {
                throw new ForbiddenException("X-Client-Id header does not match the signed token client scope.");
            }
            clientId = headerClient;
        }
        else if (allowedClients.Count > 0)
        {
            clientId = allowedClients.First();
        }
        else
        {
            throw new ForbiddenException("A valid client_id claim or X-Client-Id header is required.");
        }

        Guid siteId;
        if (Guid.TryParse(headerSiteRaw, out var headerSite) && headerSite != Guid.Empty)
        {
            if (!isSystemAdmin && allowedSites.Count > 0 && !allowedSites.Contains(headerSite))
            {
                throw new ForbiddenException("X-Site-Id header is outside the signed token site scope.");
            }
            siteId = headerSite;
        }
        else if (allowedSites.Count > 0)
        {
            siteId = allowedSites.First();
        }
        else
        {
            throw new ForbiddenException("A valid site_id claim or X-Site-Id header is required.");
        }

        return new RequestContext(userId, userName, clientId, siteId, roles, permissions, email);
    }

    public RequestContext? TryGetContext()
    {
        try
        {
            var httpContext = accessor.HttpContext;
            if (httpContext?.User?.Identity?.IsAuthenticated != true)
            {
                return null;
            }
            return GetRequiredContext();
        }
        catch
        {
            return null;
        }
    }

    private static Guid GetGuidClaim(ClaimsPrincipal user, params string[] claimNames)
    {
        foreach (var name in claimNames)
        {
            foreach (var claim in user.FindAll(name))
            {
                if (Guid.TryParse(claim.Value.Trim(), out var id) && id != Guid.Empty)
                {
                    return id;
                }
            }
        }

        throw new ForbiddenException($"Token does not contain a valid {string.Join('/', claimNames)} claim.");
    }

    private static HashSet<Guid> GetGuidClaims(ClaimsPrincipal user, params string[] claimNames)
    {
        return claimNames
            .SelectMany(name => user.FindAll(name))
            .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(v => Guid.TryParse(v, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToHashSet();
    }
}
