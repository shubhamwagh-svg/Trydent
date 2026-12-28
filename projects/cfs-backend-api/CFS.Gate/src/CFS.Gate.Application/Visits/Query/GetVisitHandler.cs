using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Visits.Dto;
using MediatR;

namespace CFS.Gate.Application.Visits.Query;

public sealed class GetVisitHandler(IVisitRepository repo, IRequestContextAccessor ctx) : IRequestHandler<GetVisitQuery, VisitDetailsDto?>
{
    public Task<VisitDetailsDto?> Handle(GetVisitQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.VisitsRead);
        return repo.GetDetailsAsync(c.ClientId, c.SiteId, request.VisitId, request.EventType, ct);
    }
}
