using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public sealed record AuditEntry(
    Guid? ActorUserId,
    string Action,
    string EntityType,
    string? EntityId,
    Guid? ClientId = null,
    Guid? SiteId = null,
    string? Detail = null);
