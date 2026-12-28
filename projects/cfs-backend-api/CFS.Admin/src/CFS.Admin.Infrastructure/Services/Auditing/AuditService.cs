using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;

namespace CFS.Admin.Infrastructure;

public sealed class AuditService(AdminDbContext db, IRequestContext requestContext) : IAuditService
{
    public async Task WriteAsync(AuditEntry entry, CancellationToken ct = default)
    {
        db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = entry.ActorUserId,
            Action = entry.Action,
            EntityType = entry.EntityType,
            EntityId = entry.EntityId,
            ClientId = entry.ClientId,
            SiteId = entry.SiteId,
            Detail = entry.Detail,
            IpAddress = requestContext.IpAddress,
            UserAgent = requestContext.UserAgent,
            CorrelationId = requestContext.CorrelationId
        });
        await db.SaveChangesAsync(ct);
    }
}
