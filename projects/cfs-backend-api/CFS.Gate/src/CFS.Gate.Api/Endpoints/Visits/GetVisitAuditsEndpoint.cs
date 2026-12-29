using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Application.Visits.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed class GetVisitAuditsRequest : TenantScopedRequest
{
    public string VisitId { get; set; } = string.Empty;
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public sealed class GetVisitAuditsEndpoint(ISender sender) : Endpoint<GetVisitAuditsRequest, PagedResult<VisitAuditDto>>
{
    public override void Configure()
    {
        Get("gate/visits/{VisitId}/audits");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.visits.read");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Get audit history for a Gate visit";
            s.Description = "Returns newest-first audit log entries (creation, manual corrections, approvals, flags, rejections) for a visit.";
        });
    }

    public override async Task HandleAsync(GetVisitAuditsRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new GetVisitAuditsQuery(req.VisitId, req.Page, req.PageSize), ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class GetSiteVisitAuditsRequest : TenantScopedRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Q { get; set; }
}

public sealed class GetSiteVisitAuditsEndpoint(ISender sender) : Endpoint<GetSiteVisitAuditsRequest, PagedResult<GateEditAuditItemDto>>
{
    public override void Configure()
    {
        Get("gate/visits/audits");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.visits.read");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Get site-wide gate visit edit audits for System & Audit reports";
            s.Description = "Returns paged gate visit edits and manual corrections with old/new values and actor, newest first.";
        });
    }

    public override async Task HandleAsync(GetSiteVisitAuditsRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new GetSiteVisitAuditsQuery(req.From, req.To, req.Page, req.PageSize, req.Q), ct);
        await Send.OkAsync(result, ct);
    }
}
