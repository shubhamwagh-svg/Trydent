using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid UserId { get; }
    string? UserName { get; }
    Guid? ClientId { get; }
    Guid? SiteId { get; }
    IReadOnlyCollection<string> Roles { get; }
    IReadOnlyCollection<string> Permissions { get; }
    IReadOnlyCollection<Guid> AssignedClientIds { get; }
    IReadOnlyCollection<Guid> AssignedSiteIds { get; }
    bool IsInRole(string role);
    bool HasPermission(string permission);
    bool HasClientRole(Guid clientId, string role);
    bool HasSiteRole(Guid siteId, string role);
}
