using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public sealed record UserAccessSnapshot(
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<Guid> ClientIds,
    IReadOnlyCollection<Guid> SiteIds,
    IReadOnlyCollection<ScopedClientRole> ClientRoles,
    IReadOnlyCollection<ScopedSiteRole> SiteRoles,
    IReadOnlyCollection<string>? Permissions = null);
