using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public sealed record ScopedClientRole(Guid ClientId, string Role);
