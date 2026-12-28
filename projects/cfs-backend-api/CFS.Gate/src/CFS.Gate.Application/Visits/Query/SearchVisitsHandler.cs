using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Visits.Dto;
using MediatR;

namespace CFS.Gate.Application.Visits.Query;

public sealed class SearchVisitsHandler(IVisitRepository repo, IRequestContextAccessor ctx)
    : IRequestHandler<SearchVisitsQuery, PagedResult<VisitListItemDto>>
{
    public Task<PagedResult<VisitListItemDto>> Handle(SearchVisitsQuery r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.VisitsRead);
        var createdByUserId = r.CreatedByUserId;
        return repo.SearchAsync(
            c.ClientId,
            c.SiteId,
            new VisitSearchCriteria(
                r.VisitNumber,
                r.ContainerNumber,
                r.TruckNumber,
                r.Status,
                r.From,
                r.To,
                r.Page,
                r.PageSize,
                createdByUserId,
                r.EventType,
                r.IncludeImages,
                r.EventFrom,
                r.EventTo,
                r.Search,
                r.GateStatus,
                r.Size,
                r.MinConfidence,
                r.MaxConfidence,
                r.ExceptionType,
                r.Sort),
            ct);
    }
}

