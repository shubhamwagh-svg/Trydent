using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public sealed record ScopedSiteRole(Guid ClientId, Guid SiteId, string Role);
