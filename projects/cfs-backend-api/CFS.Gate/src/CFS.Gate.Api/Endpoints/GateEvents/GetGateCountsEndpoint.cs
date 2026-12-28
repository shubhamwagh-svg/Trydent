using CFS.Gate.Application.GateEvents.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class GetGateCountsEndpoint(ISender sender)
    : Endpoint<GetGateCountsRequest, GetGateCountsResponse>
{
    public override void Configure()
    {
        Get("gate/counts");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.visits.read");
        Tags("GateEvents");
        Summary(s =>
        {
            s.Summary = "Get Gate In, Gate Out, Today, In Review, and OCR Verified counts";
            s.Description = "Returns live database metrics for the authenticated client, site, and user extracted from token/context API. Provides total gate-in, total gate-out, today's gate-in, today's gate-out, in-review count, and OCR verified count.";
        });
    }

    public override async Task HandleAsync(GetGateCountsRequest req, CancellationToken ct)
    {
        var targetUserId = req.CreatedByUserId ?? req.UserId;
        var effectiveFrom = req.EventFrom ?? req.From;
        var effectiveTo = req.EventTo ?? req.To;
        var query = new GetGateCountsQuery(
            targetUserId,
            req.Date,
            req.FilterByUser,
            effectiveFrom,
            effectiveTo);

        var result = await sender.Send(query, ct);

        await Send.OkAsync(
            new GetGateCountsResponse(
                result.ClientId,
                result.SiteId,
                result.UserId,
                result.TotalGateIn,
                result.TotalGateOut,
                result.GateInReviewCount,
                result.GateOutReviewCount,
                result.GateInOcrVerifiedCount,
                result.GateOutOcrVerifiedCount,
                result.TotalCount,
                result.PendingReview,
                result.OcrVerified,
                result.ActiveAlert),
            ct);
    }
}
