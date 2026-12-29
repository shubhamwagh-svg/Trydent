using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using MediatR;

namespace CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;

public sealed class GetGatePassesQueryHandler(
    IGatePassRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetGatePassesQuery, PagedResult<GatePassListItemDto>>
{
    public Task<PagedResult<GatePassListItemDto>> Handle(GetGatePassesQuery request, CancellationToken ct)
    {
        var context = ctx.GetRequiredContext(GatePermissions.VisitsRead);
        return repo.SearchAsync(context.ClientId, context.SiteId, request.Criteria, ct);
    }
}
