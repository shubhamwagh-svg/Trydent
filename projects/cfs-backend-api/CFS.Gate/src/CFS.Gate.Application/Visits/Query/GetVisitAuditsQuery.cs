using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Visits.Dto;
using MediatR;

namespace CFS.Gate.Application.Visits.Query;

public sealed record GetVisitAuditsQuery(string VisitId, int Page = 1, int PageSize = 20)
    : IRequest<PagedResult<VisitAuditDto>>;

public sealed class GetVisitAuditsHandler(
    IVisitRepository visits,
    IRequestContextAccessor requestContext)
    : IRequestHandler<GetVisitAuditsQuery, PagedResult<VisitAuditDto>>
{
    public Task<PagedResult<VisitAuditDto>> Handle(GetVisitAuditsQuery request, CancellationToken ct)
    {
        var ctx = requestContext.GetRequiredContext(GatePermissions.VisitsRead);
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        return visits.GetAuditsAsync(ctx.ClientId, ctx.SiteId, request.VisitId, page, pageSize, ct);
    }
}

public sealed record GetSiteVisitAuditsQuery(
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Page = 1,
    int PageSize = 25,
    string? Q = null) : IRequest<PagedResult<GateEditAuditItemDto>>;

public sealed class GetSiteVisitAuditsHandler(
    IVisitRepository visits,
    IRequestContextAccessor requestContext)
    : IRequestHandler<GetSiteVisitAuditsQuery, PagedResult<GateEditAuditItemDto>>
{
    public Task<PagedResult<GateEditAuditItemDto>> Handle(GetSiteVisitAuditsQuery request, CancellationToken ct)
    {
        var ctx = requestContext.GetRequiredContext(GatePermissions.VisitsRead);
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        return visits.GetSiteAuditsAsync(ctx.ClientId, ctx.SiteId, request.From, request.To, page, pageSize, request.Q, ct);
    }
}
