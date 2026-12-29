using FluentValidation;
using Microsoft.Extensions.Configuration;

namespace CFS.YardOps.Application.YardEvents;

public sealed class UpdateYardEventValidator : AbstractValidator<UpdateYardEventCommand>
{
    public UpdateYardEventValidator() : this(null)
    {
    }

    public UpdateYardEventValidator(IConfiguration? configuration)
    {
        var isTestingMode = configuration?.GetValue<bool>("YardEvents:HardwareTestingMode") ?? false;
        if (isTestingMode)
        {
            // In Hardware Testing Mode, skip strict validation to allow raw hardware telemetry through.
            return;
        }

        RuleFor(x => x)
            .Must(x => (x.Id.HasValue && x.Id.Value != Guid.Empty) ||
                       !string.IsNullOrWhiteSpace(x.SourceEventId) ||
                       !string.IsNullOrWhiteSpace(x.TaskId) ||
                       (!string.IsNullOrWhiteSpace(x.DeviceId) &&
                        !string.IsNullOrWhiteSpace(x.VisitId) &&
                        x.Event is not null && !string.IsNullOrWhiteSpace(x.Event.EventStatus) &&
                        x.Container is not null && !string.IsNullOrWhiteSpace(x.Container.ContainerNumber)))
            .WithMessage("Either Id, SourceEventId, TaskId, or natural event keys (DeviceId, VisitId, EventStatus, ContainerNumber) must be provided to identify the yard event.");

        When(x => !string.IsNullOrWhiteSpace(x.VisitId), () =>
        {
            RuleFor(x => x.VisitId)
                .MaximumLength(100);
        });

        When(x => !string.IsNullOrWhiteSpace(x.EventType), () =>
        {
            RuleFor(x => x.EventType)
                .MaximumLength(50);
        });

        When(x => !string.IsNullOrWhiteSpace(x.DeviceId), () =>
        {
            RuleFor(x => x.DeviceId)
                .MaximumLength(100);
        });

        When(x => x.Container is not null, () =>
        {
            When(x => !string.IsNullOrWhiteSpace(x.Container!.ContainerNumber), () =>
            {
                RuleFor(x => x.Container!.ContainerNumber)
                    .Matches("^[A-Za-z]{4}[0-9]{7}$")
                    .WithMessage("Container number must follow the standard 4-letter prefix and 7-digit format.");
            });

            RuleFor(x => x.Container!.ContainerNumberConfidence)
                .InclusiveBetween(0, 1);

            When(x => !string.IsNullOrWhiteSpace(x.Container!.Size), () =>
            {
                RuleFor(x => x.Container!.Size)
                    .Must(x => x.Equals("20FT", StringComparison.OrdinalIgnoreCase) || x.Equals("40FT", StringComparison.OrdinalIgnoreCase))
                    .WithMessage("Container size must be 20FT or 40FT.");
            });
        });

        When(x => x.Event is not null, () =>
        {
            When(x => !string.IsNullOrWhiteSpace(x.Event!.EventStatus), () =>
            {
                RuleFor(x => x.Event!.EventStatus)
                    .Must(x => x.Equals("PICK", StringComparison.OrdinalIgnoreCase) || x.Equals("DROP", StringComparison.OrdinalIgnoreCase))
                    .WithMessage("eventStatus must be PICK or DROP.");
            });
        });

        When(x => x.Gps is not null, () =>
        {
            RuleFor(x => x.Gps!.Latitude)
                .InclusiveBetween(-90, 90);

            RuleFor(x => x.Gps!.Longitude)
                .InclusiveBetween(-180, 180);
        });

        When(x => x.Images is not null, () =>
        {
            RuleFor(x => x.Images!)
                .Must(x => x.Count <= 10)
                .WithMessage("At most 10 images are allowed.");
        });

        When(x => !string.IsNullOrWhiteSpace(x.Tier), () =>
        {
            RuleFor(x => x.Tier)
                .Must(Common.ParkingTierRules.IsValidTierCode)
                .WithMessage("Tier must be 'G', '1', '2', or '3'.");
        });
    }
}
