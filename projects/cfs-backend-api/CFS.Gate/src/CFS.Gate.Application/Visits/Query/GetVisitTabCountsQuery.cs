using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Visits.Dto;
using FluentValidation;
using MediatR;

namespace CFS.Gate.Application.Visits.Query;

public sealed record GetVisitTabCountsQuery(
    string? VisitNumber,
    string? ContainerNumber,
    string? TruckNumber,
    string? Status,
    DateTimeOffset? From,
    DateTimeOffset? To,
    Guid? CreatedByUserId = null,
    string? EventType = null,
    DateTimeOffset? EventFrom = null,
    DateTimeOffset? EventTo = null,
    string? Search = null,
    string? Size = null,
    decimal? MinConfidence = null,
    decimal? MaxConfidence = null,
    string? GateStatus = null) : IRequest<VisitTabsCountsDto>;

public sealed class GetVisitTabCountsValidator : AbstractValidator<GetVisitTabCountsQuery>
{
    public GetVisitTabCountsValidator()
    {
        RuleFor(x => x.GateStatus)
            .Must(VisitGateRulesHelper.AreValidGateStatuses)
            .WithMessage("gateStatus must be Active, Pending, Reviewed, Manual, or a comma-separated list of those values.");
    }
}

public sealed class GetVisitTabCountsHandler(
    IVisitRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<GetVisitTabCountsQuery, VisitTabsCountsDto>
{
    public Task<VisitTabsCountsDto> Handle(GetVisitTabCountsQuery r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.VisitsRead);
        return repo.GetTabCountsAsync(
            c.ClientId,
            c.SiteId,
            new VisitSearchCriteria(
                r.VisitNumber,
                r.ContainerNumber,
                r.TruckNumber,
                r.Status,
                r.From,
                r.To,
                1,
                1,
                r.CreatedByUserId,
                r.EventType,
                false,
                r.EventFrom,
                r.EventTo,
                r.Search,
                GateStatus: r.GateStatus,
                Size: r.Size,
                MinConfidence: r.MinConfidence,
                MaxConfidence: r.MaxConfidence),
            ct);
    }
}
