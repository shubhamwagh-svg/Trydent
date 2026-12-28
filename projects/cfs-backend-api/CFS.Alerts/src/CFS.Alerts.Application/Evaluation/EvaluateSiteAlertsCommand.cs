using CFS.Alerts.Application.DTOs;
using MediatR;

namespace CFS.Alerts.Application.Evaluation;

public sealed record EvaluateSiteAlertsCommand(Guid ClientId, Guid SiteId) : IRequest<EvaluationReportDto>;

public sealed class EvaluateSiteAlertsCommandHandler(IAlertEvaluationEngine engine)
    : IRequestHandler<EvaluateSiteAlertsCommand, EvaluationReportDto>
{
    public Task<EvaluationReportDto> Handle(EvaluateSiteAlertsCommand request, CancellationToken ct)
        => engine.EvaluateSiteAsync(request.ClientId, request.SiteId, ct);
}
