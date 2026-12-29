using FluentValidation;

namespace CFS.Gate.Application.GateEvents.Command;

public sealed class CreateGateEventValidator : AbstractValidator<CreateGateEventCommand>
{
    private static readonly string[] EventTypes = ["GATE_IN", "GATE_OUT", "IN", "OUT", "ARRIVAL", "DEPARTURE"];
    private static readonly string[] ImageTypes = ["FRONT", "REAR", "LEFT", "RIGHT", "OVERVIEW", "TRUCK", "OTHER"];

    public CreateGateEventValidator()
    {
        RuleFor(x => x.VisitId).MaximumLength(50);

        RuleFor(x => x.EventType)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(x => EventTypes.Contains(x.ToUpperInvariant()))
            .WithMessage("EventType must be GATE_IN, GATE_OUT, IN, or OUT.");

        RuleFor(x => x.DeviceId).NotEmpty().MaximumLength(100);
        RuleFor(x => x.CapturedAt)
            .NotEmpty()
            .Must(at => at <= DateTimeOffset.UtcNow.AddMinutes(5))
            .WithMessage("CapturedAt timestamp cannot be in the future.");

        RuleFor(x => x.Containers)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(x => x.Count is >= 1 and <= 2)
            .WithMessage("One or two containers are required.")
            .Must(x => x.Select(c => c.ContainerNumber?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == x.Count)
            .WithMessage("ContainerNumber must be unique within an event.");

        RuleForEach(x => x.Containers).ChildRules(container =>
        {
            container.RuleFor(x => x.ContainerNumber).NotEmpty().MaximumLength(20);
            container.RuleFor(x => x.ContainerNumberConfidence)
                .InclusiveBetween(0, 1)
                .When(x => x.ContainerNumberConfidence.HasValue);
            container.RuleFor(x => x.Size)
                .MaximumLength(10)
                .When(x => !string.IsNullOrWhiteSpace(x.Size));
            container.RuleFor(x => x.Position)
                .MaximumLength(20)
                .When(x => !string.IsNullOrWhiteSpace(x.Position));

            container.RuleFor(x => x.Images)
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .Must(images => images.Count is >= 0 and <= 5)
                .WithMessage("Between 0 and 5 camera images are allowed for each container.")
                .Must(images => images.Select(i => i.CameraId?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == images.Count)
                .WithMessage("CameraId must be unique within each container.");

            container.RuleForEach(x => x.Images).ChildRules(image =>
            {
                image.RuleFor(x => x.ImageType)
                    .Cascade(CascadeMode.Stop)
                    .NotEmpty()
                    .Must(x => ImageTypes.Contains(x.ToUpperInvariant()))
                    .WithMessage("ImageType is invalid.");
                image.RuleFor(x => x.CameraId).NotEmpty().MaximumLength(100);
                image.RuleFor(x => x.CapturedAt).NotEmpty();
                image.RuleFor(x => x.Image).NotEmpty();
            });
        });

        RuleFor(x => x.Truck).NotNull();
        RuleFor(x => x.Truck.TruckNumber).NotEmpty().MaximumLength(30).When(x => x.Truck is not null);
        RuleFor(x => x.Driver!.DriverName).MaximumLength(150).When(x => x.Driver is not null && !string.IsNullOrWhiteSpace(x.Driver.DriverName));
        RuleFor(x => x.Driver!.DriverId).MaximumLength(50).When(x => x.Driver is not null && !string.IsNullOrWhiteSpace(x.Driver.DriverId));
    }
}
