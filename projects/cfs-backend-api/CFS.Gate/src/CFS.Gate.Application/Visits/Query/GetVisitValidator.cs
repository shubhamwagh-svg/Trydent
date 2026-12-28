using FluentValidation;

namespace CFS.Gate.Application.Visits.Query;

public sealed class GetVisitValidator : AbstractValidator<GetVisitQuery>
{
    private static readonly HashSet<string> AllowedEventTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "GATE_IN",
        "GATE_OUT",
        "IN",
        "OUT",
        "ARRIVAL",
        "DEPARTURE"
    };

    public GetVisitValidator()
    {
        RuleFor(x => x.VisitId).NotEmpty();
        RuleFor(x => x.EventType)
            .Must(x => string.IsNullOrWhiteSpace(x) || AllowedEventTypes.Contains(x.Trim()))
            .WithMessage("eventType must be GATE_IN or GATE_OUT.");
    }
}
