namespace CFS.YardOps.Application.Tasks.DTOs;

public sealed record AuditLogDto(
    string Id,
    string? TaskId,
    string Entity,
    string Action,
    string Details,
    string PerformedBy,
    DateTimeOffset PerformedAt);

public sealed record AdminAuditPagedResponse(
    IReadOnlyList<AuditLogDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

