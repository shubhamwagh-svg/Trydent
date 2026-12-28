using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Auditing;

public sealed record AdminAuditLogItemDto(
    string Id,
    DateTimeOffset At,
    string? User,
    string? By,
    string Action,
    string? Ip,
    string? Device,
    string? Item,
    string Detail,
    string EntityType,
    string? EntityId);

public sealed record AuditLogPagedResponse(
    IReadOnlyList<AdminAuditLogItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record GetAuditLogsQuery(
    string? Category = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Page = 1,
    int PageSize = 25,
    string? Q = null,
    Guid? HeaderClientId = null,
    Guid? HeaderSiteId = null) : IRequest<Result<AuditLogPagedResponse>>;

public sealed class GetAuditLogsHandler(
    IAuditLogReportReader reader,
    ICurrentUser currentUser)
    : IRequestHandler<GetAuditLogsQuery, Result<AuditLogPagedResponse>>
{
    public async Task<Result<AuditLogPagedResponse>> Handle(GetAuditLogsQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result<AuditLogPagedResponse>.Unauthorized();
        }

        var isSystemAdmin = currentUser.IsInRole(SystemRoles.SystemAdmin);
        var clientId = request.HeaderClientId
            ?? currentUser.ClientId
            ?? (currentUser.AssignedClientIds.Count == 1 ? currentUser.AssignedClientIds.First() : null);
        var siteId = request.HeaderSiteId
            ?? currentUser.SiteId
            ?? (currentUser.AssignedSiteIds.Count == 1 ? currentUser.AssignedSiteIds.First() : null);

        if (!isSystemAdmin)
        {
            var isClientAdmin = clientId.HasValue && currentUser.HasClientRole(clientId.Value, SystemRoles.ClientAdmin);
            if (siteId.HasValue
                && !isClientAdmin
                && currentUser.AssignedSiteIds.Count > 0
                && !currentUser.AssignedSiteIds.Contains(siteId.Value))
            {
                return Result<AuditLogPagedResponse>.Forbidden();
            }

            if (!siteId.HasValue && currentUser.AssignedSiteIds.Count == 1)
            {
                siteId = currentUser.AssignedSiteIds.First();
            }
        }

        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var result = await reader.GetAuditLogsPagedAsync(
            clientId,
            siteId,
            isSystemAdmin,
            request.Category,
            request.From,
            request.To,
            page,
            pageSize,
            request.Q,
            ct);

        return Result<AuditLogPagedResponse>.Success(result);
    }
}
