using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Application.Visits.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed class GetVisitTabCountsRequest : TenantScopedRequest
{
    public string? VisitNumber { get; set; }
    public string? ContainerNumber { get; set; }
    public string? TruckNumber { get; set; }
    public string? Status { get; set; }
    public string? GateStatus { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public DateTimeOffset? EventFrom { get; set; }
    public DateTimeOffset? EventTo { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public Guid? UserId { get; set; }
    public string? EventType { get; set; }
    public string? Direction { get; set; }
    public string? Search { get; set; }
    public string? Size { get; set; }
    public decimal? MinConfidence { get; set; }
    public decimal? MaxConfidence { get; set; }
}

public sealed class GetVisitTabCountsEndpoint(ISender sender) : Endpoint<GetVisitTabCountsRequest, VisitTabsCountsDto>
{
    public override void Configure()
    {
        Get("gate/visits/counts");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.visits.read");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Get Gate visit counts per tab and exception bucket";
            s.Description = "Returns counts for All, Active, Pending, Reviewed, Manual, and each exception category matching the base search/filter criteria.";
        });
    }

    public override async Task HandleAsync(GetVisitTabCountsRequest req, CancellationToken ct)
    {
        var createdByUserId = req.CreatedByUserId ?? req.UserId;
        var eventType = !string.IsNullOrWhiteSpace(req.EventType) ? req.EventType : req.Direction;
        var result = await sender.Send(new GetVisitTabCountsQuery(
            req.VisitNumber,
            req.ContainerNumber,
            req.TruckNumber,
            req.Status,
            req.From,
            req.To,
            createdByUserId,
            eventType,
            req.EventFrom,
            req.EventTo,
            req.Search,
            req.Size,
            req.MinConfidence,
            req.MaxConfidence,
            req.GateStatus), ct);
        await Send.OkAsync(result, ct);
    }
}
