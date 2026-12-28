using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Reports.Dto;
using MediatR;

namespace CFS.Gate.Application.Reports.Query;

public sealed class GetGateMovementReportHandler(
    IVisitRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetGateMovementReportQuery, PagedResult<GateMovementReportItemDto>>
{
    public Task<PagedResult<GateMovementReportItemDto>> Handle(
        GetGateMovementReportQuery r,
        CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.VisitsRead);
        var createdByUserId = r.CreatedByUserId ?? (r.CreatedByUserId.HasValue ? r.CreatedByUserId : null);

        var criteria = new GateMovementReportCriteria(
            r.VisitNumber,
            r.ContainerNumber,
            r.TruckNumber,
            r.DriverName,
            r.DriverId,
            r.Status,
            r.From,
            r.To,
            r.GateInFrom,
            r.GateInTo,
            r.GateOutFrom,
            r.GateOutTo,
            r.DeviceId,
            r.EventType,
            createdByUserId,
            r.Page,
            r.PageSize);

        return repo.GetMovementReportAsync(c.ClientId, c.SiteId, criteria, ct);
    }
}
