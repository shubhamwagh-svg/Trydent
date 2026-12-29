using CFS.Admin.Application.Auditing;

namespace CFS.Admin.Application.Abstractions;

public interface IAuditLogReportReader
{
    Task<AuditLogPagedResponse> GetAuditLogsPagedAsync(
        Guid? clientId,
        Guid? siteId,
        bool isSystemAdmin,
        string? category,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        string? q,
        CancellationToken ct = default);
}
