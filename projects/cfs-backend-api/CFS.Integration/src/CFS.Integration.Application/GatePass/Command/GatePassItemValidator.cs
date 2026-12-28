using CFS.Integration.Application.GatePass.Dto;
using FluentValidation;

namespace CFS.Integration.Application.GatePass.Command;

public sealed class GatePassItemValidator : AbstractValidator<GatePassItem>
{
    private static readonly string[] Sizes = ["20", "40", "45"];
    private static readonly string[] Cargo = ["EMPTY", "LOADED"];
    private static readonly string[] Cycles = ["IMPORT", "EXPORT", "DOMESTIC", "EMPTY_REPO", "BUFFER"];
    private static readonly string[] GateTypes = ["GATE_IN", "GATE_OUT"];
    private static readonly string[] Statuses =
    [
        "GATEPASS_CREATED", "GATEPASS_UPDATED", "GATEPASS_CANCELLED",
        "COMPLETED", "EXPIRED", "GATEPASS_HOLD"
    ];

    public GatePassItemValidator()
    {
        RuleFor(x => x.Sendor).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Receiver).NotEmpty().MaximumLength(100);
        RuleFor(x => x.GatePassNumber).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ContainerNumber)
            .NotEmpty().MaximumLength(20)
            .Matches("^[A-Za-z0-9-]+$").WithMessage("ContainerNumber contains unsupported characters.");
        RuleFor(x => x.ContainerSize).Must(x => Sizes.Contains(x?.Trim())).WithMessage("ContainerSize must be 20, 40 or 45.");
        RuleFor(x => x.CargoStatus).Must(x => Cargo.Contains((x ?? "").Trim().ToUpperInvariant())).WithMessage("CargoStatus must be EMPTY or LOADED.");
        RuleFor(x => x.CycleType).Must(x => Cycles.Contains((x ?? "").Trim().ToUpperInvariant())).WithMessage("CycleType is invalid.");
        RuleFor(x => x.GateType).Must(x => GateTypes.Contains((x ?? "").Trim().ToUpperInvariant())).WithMessage("GateType must be GATE_IN or GATE_OUT.");
        RuleFor(x => x.GatePassStatus).Must(x => Statuses.Contains((x ?? "").Trim().ToUpperInvariant())).WithMessage("GatePassStatus is invalid.");
        RuleFor(x => x.ContainerType).MaximumLength(20);
        RuleFor(x => x.MovementCategory).MaximumLength(50);
        RuleFor(x => x.SpecialHandling).MaximumLength(100);
    }
}
