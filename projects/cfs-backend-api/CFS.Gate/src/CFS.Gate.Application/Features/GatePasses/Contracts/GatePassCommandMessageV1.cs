using CFS.Gate.Application.Features.GatePasses.Commands;

namespace CFS.Gate.Application.Features.GatePasses.Contracts;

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
    string? SpecialHandling = null)
{
    public ProcessGatePassCommand ToCommand(
        string serviceBusMessageId,
        string? subject = null,
        string? serviceBusCorrelationId = null)
    {
        return new ProcessGatePassCommand(
            MessageId: serviceBusMessageId,
            CorrelationId:
                !string.IsNullOrWhiteSpace(serviceBusCorrelationId)
                    ? serviceBusCorrelationId
                    : CorrelationId,
            Subject: subject,
            Action: Action,
            GatePassNumber: GatePassNumber,
            ContainerNumber: ContainerNumber,
            ContainerSize: ContainerSize,
            CargoStatus: CargoStatus,
            CycleType: CycleType,
            GateType: GateType,
            Status: GatePassStatus,
            PartnerId: PartnerId,
            ClientId: ClientId
                ?? throw new InvalidOperationException("ClientId is required."),
            SiteId: SiteId
                ?? throw new InvalidOperationException("SiteId is required."),
            ContainerType: ContainerType,
            MovementCategory: MovementCategory,
            SpecialHandling: SpecialHandling);
    }
}
