using System.Security.Claims;
using CFS.Admin.Application.Abstractions;

namespace CFS.Admin.Api;

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal Principal => accessor.HttpContext?.User ?? new ClaimsPrincipal();
    public bool IsAuthenticated => Principal.Identity?.IsAuthenticated == true;
    public Guid UserId => Guid.TryParse(Principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? Principal.FindFirstValue("sub"), out var value) ? value : Guid.Empty;
    public string? UserName => Principal.FindFirstValue(ClaimTypes.Name) ?? Principal.FindFirstValue("preferred_username") ?? Principal.FindFirstValue("name") ?? (UserId != Guid.Empty ? UserId.ToString() : null);
    public Guid? ClientId => Guid.TryParse(Principal.FindFirstValue("client_id"), out var value) ? value : null;
    public Guid? SiteId => Guid.TryParse(Principal.FindFirstValue("site_id"), out var value) ? value : null;
    public IReadOnlyCollection<string> Roles => Principal.FindAll("role")
        .Concat(Principal.FindAll(ClaimTypes.Role))
        .Select(x => x.Value)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
    public IReadOnlyCollection<string> Permissions => Principal.FindAll("permission").Select(x => x.Value).Distinct(StringComparer.Ordinal).ToArray();
    public IReadOnlyCollection<Guid> AssignedClientIds => ParseIds("client_ids");
    public IReadOnlyCollection<Guid> AssignedSiteIds => ParseIds("site_ids");
    public bool IsInRole(string role) => Principal.IsInRole(role) || Roles.Contains(role, StringComparer.OrdinalIgnoreCase);
    public bool HasPermission(string permission) => Permissions.Contains(permission, StringComparer.Ordinal);
    public bool HasClientRole(Guid clientId, string role) => Principal.FindAll("client_role").Any(x => ScopedRoleMatches(x.Value, clientId, role));
    public bool HasSiteRole(Guid siteId, string role) => Principal.FindAll("site_role").Any(x => ScopedRoleMatches(x.Value, siteId, role));

    private IReadOnlyCollection<Guid> ParseIds(string claimType) => Principal.FindAll(claimType)
        .Select(x => Guid.TryParse(x.Value, out var id) ? id : Guid.Empty)
        .Where(x => x != Guid.Empty)
        .Distinct()
        .ToArray();

    private static bool ScopedRoleMatches(string value, Guid scopeId, string role)
    {
        var parts = value.Split('|', 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 && Guid.TryParse(parts[0], out var id) && id == scopeId && string.Equals(parts[1], role, StringComparison.OrdinalIgnoreCase);
    }
}
