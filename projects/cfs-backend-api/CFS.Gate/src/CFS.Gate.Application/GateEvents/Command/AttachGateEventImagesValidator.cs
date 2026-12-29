using FluentValidation;

namespace CFS.Gate.Application.GateEvents.Command;

public sealed class AttachGateEventImagesValidator : AbstractValidator<AttachGateEventImagesCommand>
{
    private static readonly string[] ImageTypes = ["FRONT", "REAR", "LEFT", "RIGHT", "OVERVIEW", "TRUCK", "OTHER"];

    public AttachGateEventImagesValidator()
    {
        RuleFor(x => x.EventId)
            .NotEmpty()
            .WithMessage("EventId is required.");

        RuleFor(x => x.Containers)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(x => x.Count is >= 1 and <= 2)
            .WithMessage("Between 1 and 2 containers are required.");

        RuleForEach(x => x.Containers).ChildRules(container =>
        {
            container.RuleFor(x => x.ContainerNumber)
                .NotEmpty()
                .MaximumLength(20);

            container.RuleFor(x => x.ContainerNumberConfidence)
                .InclusiveBetween(0, 100)
                .When(x => x.ContainerNumberConfidence.HasValue);

            container.RuleFor(x => x.Size)
                .MaximumLength(10)
                .When(x => !string.IsNullOrWhiteSpace(x.Size));

            container.RuleFor(x => x.Images)
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .Must(images => images.Count is > 0 and <= 5)
                .WithMessage("Between 1 and 5 camera images are required for each container.")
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
    }
}
