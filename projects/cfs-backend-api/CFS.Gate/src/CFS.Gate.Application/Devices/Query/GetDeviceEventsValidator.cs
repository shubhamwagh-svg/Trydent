using FluentValidation;

namespace CFS.Gate.Application.Devices.Query;

public sealed class GetDeviceEventsValidator : AbstractValidator<GetDeviceEventsQuery>
{
    public GetDeviceEventsValidator()
    {
        RuleFor(x => x.To)
            .Must((q, to) => !q.From.HasValue || !to.HasValue || to.Value >= q.From.Value)
            .WithMessage("'to' must be greater than or equal to 'from'.");
    }
}
