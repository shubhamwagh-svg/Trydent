using FluentValidation;

namespace CFS.Gate.Application.Visits.Query;
public sealed class SearchVisitsValidator:AbstractValidator<SearchVisitsQuery>
{
    public SearchVisitsValidator()
    {
        RuleFor(x => x.Page).GreaterThan(0);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        RuleFor(x => x.Status).Must(x => x is null || new[] { "IN_YARD", "DEPARTED" }.Contains(x.ToUpperInvariant()));
        RuleFor(x => x.EventTo)
            .GreaterThanOrEqualTo(x => x.EventFrom!.Value)
            .When(x => x.EventFrom.HasValue && x.EventTo.HasValue)
            .WithMessage("eventTo must be greater than or equal to eventFrom.");
        RuleFor(x => x.GateStatus)
            .Must(VisitGateRulesHelper.AreValidGateStatuses)
            .WithMessage("gateStatus must be Active, Pending, Reviewed, Manual, or a comma-separated list of those values.");
        RuleFor(x => x.MinConfidence)
            .InclusiveBetween(0m, 100m)
            .When(x => x.MinConfidence.HasValue);
        RuleFor(x => x.MaxConfidence)
            .InclusiveBetween(0m, 100m)
            .When(x => x.MaxConfidence.HasValue);
        RuleFor(x => x.MaxConfidence)
            .GreaterThanOrEqualTo(x => x.MinConfidence!.Value)
            .When(x => x.MinConfidence.HasValue && x.MaxConfidence.HasValue)
            .WithMessage("maxConfidence must be greater than or equal to minConfidence.");
    }
}
