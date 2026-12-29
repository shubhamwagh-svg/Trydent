using FluentValidation;

namespace CFS.Gate.Application.GateEvents.Command;

public sealed class CorrectGateEventContainerValidator : AbstractValidator<CorrectGateEventContainerCommand>
{
    public CorrectGateEventContainerValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.OriginalContainerNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.CorrectedContainerNumber).NotEmpty().MaximumLength(20);
        RuleFor(x => x.GatePassNumber).MaximumLength(50).When(x => !string.IsNullOrWhiteSpace(x.GatePassNumber));
        RuleFor(x => x.Remarks).MaximumLength(500).When(x => !string.IsNullOrWhiteSpace(x.Remarks));
    }
}
