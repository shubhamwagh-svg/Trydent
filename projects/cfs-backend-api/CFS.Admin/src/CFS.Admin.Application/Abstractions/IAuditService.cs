using CFS.Admin.Domain;

namespace CFS.Admin.Application.Abstractions;

public interface IAuditService
{
    Task WriteAsync(AuditEntry entry, CancellationToken ct = default);
}
