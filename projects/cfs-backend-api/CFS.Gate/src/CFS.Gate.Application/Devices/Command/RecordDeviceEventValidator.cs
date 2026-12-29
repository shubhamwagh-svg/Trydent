using FluentValidation;

namespace CFS.Gate.Application.Devices.Command;

public sealed class RecordDeviceEventValidator : AbstractValidator<RecordDeviceEventCommand>
{
    private static readonly string[] AllowedStatuses = ["ON", "OFF"];

    public RecordDeviceEventValidator()
    {
        RuleFor(x => x.EventId)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.DeviceId)
            .NotEmpty()
            .MaximumLength(100);

        RuleFor(x => x.Location)
            .NotEmpty()
            .MaximumLength(30);

        RuleFor(x => x.TotalCameras).GreaterThanOrEqualTo(0);
        RuleFor(x => x.CamerasOn).GreaterThanOrEqualTo(0);
        RuleFor(x => x.CamerasOff).GreaterThanOrEqualTo(0);

        RuleFor(x => x.Cameras)
            .NotNull()
            .Must(c => c.Count > 0)
            .WithMessage("At least one camera entry is required.");

        RuleForEach(x => x.Cameras).ChildRules(camera =>
        {
            camera.RuleFor(c => c.CameraId).NotEmpty().MaximumLength(100);
            camera.RuleFor(c => c.CameraName).NotEmpty().MaximumLength(150);
            camera.RuleFor(c => c.CameraIp).NotEmpty().MaximumLength(50);
            camera.RuleFor(c => c.Status)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .Must(s => AllowedStatuses.Contains(s.Trim().ToUpperInvariant()))
                .WithMessage("Camera status must be ON or OFF.");
        });

        RuleFor(x => x.Timestamp)
            .NotEmpty()
            .Must(ts => ts <= DateTimeOffset.UtcNow.AddMinutes(5))
            .WithMessage("Timestamp cannot be in the future.");
    }
}
