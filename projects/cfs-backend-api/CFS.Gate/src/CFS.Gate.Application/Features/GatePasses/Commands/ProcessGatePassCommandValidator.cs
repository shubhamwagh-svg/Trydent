using FluentValidation;

namespace CFS.Gate.Application.Features.GatePasses.Commands;

public sealed class ProcessGatePassCommandValidator : AbstractValidator<ProcessGatePassCommand>
{
    private static readonly HashSet<string> AllowedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "CREATE",
        "UPDATE",
        "CANCEL"
    };

    private static readonly HashSet<string> AllowedGateTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "GATE_IN",
        "GATE_OUT",
        "IN",
        "OUT"
    };

    public ProcessGatePassCommandValidator()
    {
        RuleFor(x => x.MessageId)
            .NotEmpty().WithMessage("MessageId is required.")
            .MaximumLength(200).WithMessage("MessageId cannot exceed 200 characters.");

        RuleFor(x => x.Action)
            .NotEmpty().WithMessage("Action is required.")
            .Must(a => !string.IsNullOrWhiteSpace(a) && AllowedActions.Contains(a.Trim()))
            .WithMessage("Action must be CREATE, UPDATE or CANCEL.");

        RuleFor(x => x.ClientId)
            .NotEmpty().WithMessage("ClientId is required for multi-tenant isolation.");

        RuleFor(x => x.SiteId)
            .NotEmpty().WithMessage("SiteId is required for site-level scope.");

        RuleFor(x => x.GatePassNumber)
            .NotEmpty().WithMessage("GatePassNumber is required.")
            .MaximumLength(50).WithMessage("GatePassNumber cannot exceed 50 characters.");

        RuleFor(x => x.ContainerNumber)
            .NotEmpty().WithMessage("ContainerNumber is required.")
            .MaximumLength(20).WithMessage("ContainerNumber cannot exceed 20 characters.");

        // ERP Gate Pass uses GATE_IN / GATE_OUT (also accept legacy IN / OUT)
        RuleFor(x => x.GateType)
            .NotEmpty().WithMessage("GateType is required.")
            .Must(gt => !string.IsNullOrWhiteSpace(gt) && AllowedGateTypes.Contains(gt.Trim()))
            .WithMessage("GateType must be GATE_IN or GATE_OUT.");

        RuleFor(x => x.Status)
            .NotEmpty().WithMessage("Status is required.")
            .MaximumLength(30).WithMessage("Status cannot exceed 30 characters.");

        RuleFor(x => x.ContainerSize)
            .MaximumLength(10).WithMessage("ContainerSize cannot exceed 10 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.ContainerSize));

        RuleFor(x => x.CargoStatus)
            .MaximumLength(30).WithMessage("CargoStatus cannot exceed 30 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.CargoStatus));

        RuleFor(x => x.CycleType)
            .MaximumLength(30).WithMessage("CycleType cannot exceed 30 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.CycleType));

        RuleFor(x => x.PartnerCode)
            .MaximumLength(50).WithMessage("PartnerCode cannot exceed 50 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.PartnerCode));

        RuleFor(x => x.Sender)
            .MaximumLength(150).WithMessage("Sender cannot exceed 150 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.Sender));

        RuleFor(x => x.Receiver)
            .MaximumLength(150).WithMessage("Receiver cannot exceed 150 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.Receiver));

        // Optional metadata fields (TruckNumber, DriverName, GateId) - NEVER mandatory in ERP Gate Pass contract
        RuleFor(x => x.TruckNumber)
            .MaximumLength(30).WithMessage("TruckNumber cannot exceed 30 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.TruckNumber));

        RuleFor(x => x.DriverName)
            .MaximumLength(100).WithMessage("DriverName cannot exceed 100 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.DriverName));

        RuleFor(x => x.GateId)
            .MaximumLength(50).WithMessage("GateId cannot exceed 50 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.GateId));
    }
}
