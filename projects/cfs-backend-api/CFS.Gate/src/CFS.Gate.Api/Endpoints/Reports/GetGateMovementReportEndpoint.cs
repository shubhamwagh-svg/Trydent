using CFS.Gate.Application.Reports.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Reports;

public sealed class GetGateMovementReportEndpoint(ISender sender)
    : Endpoint<GetGateMovementReportRequest, GetGateMovementReportResponse>
{
    public override void Configure()
    {
        Get("gate/reports/movement", "gate/reports/gate-in-gate-out", "gate/reports");
        AuthSchemes("Bearer");
        Policies("site-reports.view|gate-events.view|gate.visits.read");
        Tags("Reports");
        Summary(s =>
        {
            s.Summary = "Comprehensive Gate In & Gate Out Movement Report";
            s.Description = "Returns a paginated, high-performance report containing all detailed Gate In and Gate Out fields, correlated arrival/departure events, multi-container breakdown, driver/truck information, dwell times, and image metadata. Optimized for sub-second responses and reporting dashboards.";
        });
    }

    public override async Task HandleAsync(GetGateMovementReportRequest req, CancellationToken ct)
    {
        var createdByUserId = req.CreatedByUserId ?? req.UserId;
        var query = new GetGateMovementReportQuery(
            req.VisitNumber,
            req.ContainerNumber,
            req.TruckNumber,
            req.DriverName,
            req.DriverId,
            req.Status,
            req.From,
            req.To,
            req.GateInFrom,
            req.GateInTo,
            req.GateOutFrom,
            req.GateOutTo,
            req.DeviceId,
            req.EventType,
            createdByUserId,
            req.Page,
            req.PageSize);

        var result = await sender.Send(query, ct);

        var totalPages = result.PageSize > 0
            ? (int)Math.Ceiling((double)result.TotalCount / (double)result.PageSize)
            : 0;

        await Send.OkAsync(
            new GetGateMovementReportResponse(
                result.Items,
                result.Page,
                result.PageSize,
                result.TotalCount,
                totalPages),
            ct);
    }
}
