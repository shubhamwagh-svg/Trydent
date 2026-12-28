using FluentValidation;
using Microsoft.Extensions.Configuration;

namespace CFS.YardOps.Application.YardEvents;

public sealed class CreateYardEventValidator : AbstractValidator<CreateYardEventCommand>
{
    public CreateYardEventValidator() : this(null)
    {
    }

    public CreateYardEventValidator(IConfiguration? configuration)
    {
        var isTestingMode = configuration?.GetValue<bool>("YardEvents:HardwareTestingMode") ?? false;
        if (isTestingMode)
        {
            // In Hardware Testing Mode, skip strict validation to allow raw hardware telemetry through.
            return;
        }

        When(x => !IsTargetUpdatePost(x), () =>
        {
            RuleFor(x => x.VisitId)
                .NotEmpty()
                .MaximumLength(100);

            RuleFor(x => x.EventType)
                .NotEmpty()
                .MaximumLength(50);

            RuleFor(x => x.DeviceId)
                .NotEmpty()
                .MaximumLength(100);

            RuleFor(x => x.Container)
                .NotNull();

            RuleFor(x => x.Container!.ContainerNumber)
                .NotEmpty()
                .Matches("^[A-Za-z]{4}[0-9]{7}$")
                .When(x => x.Container is not null);

            RuleFor(x => x.Container!.ContainerNumberConfidence)
                .InclusiveBetween(0, 1)
                .When(x => x.Container is not null);

            RuleFor(x => x.Event)
                .NotNull();

            RuleFor(x => x.Event!.EventStatus)
                .Must(x => x is not null && (x.Equals("PICK", StringComparison.OrdinalIgnoreCase) || x.Equals("DROP", StringComparison.OrdinalIgnoreCase)))
                .WithMessage("eventStatus must be PICK or DROP.")
                .When(x => x.Event is not null);

            RuleFor(x => x.Gps)
                .NotNull();

            RuleFor(x => x.Gps!.Latitude)
                .InclusiveBetween(-90, 90)
                .When(x => x.Gps is not null);

            RuleFor(x => x.Gps!.Longitude)
                .InclusiveBetween(-180, 180)
                .When(x => x.Gps is not null);

            RuleFor(x => x.Tier)
                .NotEmpty()
                .WithMessage("Tier is required.")
                .Must(Common.ParkingTierRules.IsValidTierCode)
                .WithMessage("Tier must be 'G', '1', '2', or '3'.");
        });

        When(x => IsTargetUpdatePost(x), () =>
        {
            When(x => x.Event is not null && !string.IsNullOrWhiteSpace(x.Event.EventStatus), () =>
            {
                RuleFor(x => x.Event!.EventStatus)
                    .Must(x => x.Equals("PICK", StringComparison.OrdinalIgnoreCase) || x.Equals("DROP", StringComparison.OrdinalIgnoreCase))
                    .WithMessage("eventStatus must be PICK or DROP.");
            });

            When(x => x.Container is not null && !string.IsNullOrWhiteSpace(x.Container.ContainerNumber)
                      && !x.Container.ContainerNumber.Trim().Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase), () =>
            {
                RuleFor(x => x.Container!.ContainerNumber)
                    .Matches("^[A-Za-z]{4}[0-9]{7}$");
            });

            When(x => !string.IsNullOrWhiteSpace(x.Tier), () =>
            {
                RuleFor(x => x.Tier)
                    .Must(Common.ParkingTierRules.IsValidTierCode)
                    .WithMessage("Tier must be 'G', '1', '2', or '3'.");
            });
        });

        RuleFor(x => x.Images)
            .Must(x => x is null || x.Count <= 10)
            .WithMessage("At most 10 images are allowed.");
    }

    private static bool IsTargetUpdatePost(CreateYardEventCommand x) =>
        ((x.Id.HasValue && x.Id.Value != Guid.Empty) ||
         !string.IsNullOrWhiteSpace(x.SourceEventId) ||
         !string.IsNullOrWhiteSpace(x.TaskId)) &&
        string.IsNullOrWhiteSpace(x.VisitId) &&
        string.IsNullOrWhiteSpace(x.DeviceId) &&
        x.Images is { Count: > 0 };
}
