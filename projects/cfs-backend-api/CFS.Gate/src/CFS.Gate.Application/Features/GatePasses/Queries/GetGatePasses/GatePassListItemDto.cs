namespace CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;

public sealed record GatePassListItemDto(
    Guid Id,
    string GatePassNumber,
    string ContainerNumber,
    string? ContainerSize,
    string? CargoStatus,
    string? CycleType,
    string GateType,
    string Status,
    string? ContainerType,
    string? MovementCategory,
    string? SpecialHandling,
    string? PartnerCode,
    string? Sender,
    string? Receiver,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
