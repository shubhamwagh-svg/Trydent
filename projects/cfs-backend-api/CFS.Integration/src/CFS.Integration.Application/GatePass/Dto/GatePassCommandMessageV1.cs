namespace CFS.Integration.Application.GatePass.Dto;

public sealed record GatePassCommandMessageV1(
    int SchemaVersion,
    Guid MessageId,
    Guid PartnerId,
    Guid? ClientId,
    Guid? SiteId,
    string Action,
    string GatePassNumber,
    string ContainerNumber,
    string ContainerSize,
    string CargoStatus,
    string CycleType,
    string GateType,
    string GatePassStatus,
    DateTimeOffset ReceivedAt,
    string CorrelationId,
    string? ContainerType = null,
    string? MovementCategory = null,
    string? SpecialHandling = null);
