using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.GateEvents.Dto;
using MediatR;

namespace CFS.Gate.Application.GateEvents.Query;

public sealed class GetGateCountsHandler(
    IVisitRepository repository,
    IRequestContextAccessor context) : IRequestHandler<GetGateCountsQuery, GateCountsDto>
{
    public Task<GateCountsDto> Handle(GetGateCountsQuery request, CancellationToken ct)
    {
        var ctx = context.GetRequiredContext(GatePermissions.VisitsRead);
        var targetUserId = request.UserId ?? ctx.UserId;
        var filterByUser = request.FilterByUser ?? false;

        return repository.GetGateCountsAsync(
            ctx.ClientId,
            ctx.SiteId,
            targetUserId,
            request.Date,
            filterByUser,
            request.From,
            request.To,
            ct);
    }
}
