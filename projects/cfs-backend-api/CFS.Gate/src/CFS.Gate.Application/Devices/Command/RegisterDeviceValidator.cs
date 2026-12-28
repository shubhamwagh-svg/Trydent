using FluentValidation;

namespace CFS.Gate.Application.Devices.Command;
public sealed class RegisterDeviceValidator:AbstractValidator<RegisterDeviceCommand>
{
    public RegisterDeviceValidator()
    {
        RuleFor(x=>x.DeviceId).NotEmpty().MaximumLength(100);RuleFor(x=>x.Name).NotEmpty().MaximumLength(150);
    }
}
