namespace CFS.Integration.Application.GatePass.Dto;

public sealed record GatePassItem(
    string Sendor,
    string Receiver,
    string GatePassNumber,
    string ContainerNumber,
    string ContainerSize,
    string CargoStatus,
    string CycleType,
    string GateType,
    string GatePassStatus,
    string? ContainerType = null,
    string? MovementCategory = null,
    string? SpecialHandling = null);
