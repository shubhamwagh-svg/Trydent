namespace CFS.Integration.Api.Endpoints.GatePass;

public sealed class GatePassItemRequest
{
    public string Sendor { get; init; } = string.Empty;
    public string Receiver { get; init; } = string.Empty;
    public string GatePassNumber { get; init; } = string.Empty;
    public string ContainerNumber { get; init; } = string.Empty;
    public string ContainerSize { get; init; } = string.Empty;
    public string CargoStatus { get; init; } = string.Empty;
    public string CycleType { get; init; } = string.Empty;
    public string GateType { get; init; } = string.Empty;
    public string GatePassStatus { get; init; } = string.Empty;
    public string? ContainerType { get; init; }
    public string? MovementCategory { get; init; }
    public string? SpecialHandling { get; init; }
}
