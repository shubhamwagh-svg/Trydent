using FluentValidation;

namespace CFS.Gate.Application.Reports.Query;

public sealed class GetGateMovementReportValidator : AbstractValidator<GetGateMovementReportQuery>
{
    public GetGateMovementReportValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThan(0)
            .WithMessage("Page must be greater than 0.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 200)
            .WithMessage("PageSize must be between 1 and 200.");

        RuleFor(x => x.Status)
            .Must(x => x is null || new[] { "IN_YARD", "DEPARTED", "AWAITING_ARRIVAL" }.Contains(x.ToUpperInvariant()))
            .WithMessage("Status must be IN_YARD, DEPARTED, or AWAITING_ARRIVAL.");

        RuleFor(x => x.EventType)
            .Must(x => x is null || new[] { "GATE_IN", "GATE_OUT", "ARRIVAL", "DEPARTURE", "IN", "OUT" }.Contains(x.ToUpperInvariant()))
            .WithMessage("EventType must be GATE_IN or GATE_OUT.");
    }
}
