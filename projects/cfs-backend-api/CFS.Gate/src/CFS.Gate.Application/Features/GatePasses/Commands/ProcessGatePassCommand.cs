using MediatR;

namespace CFS.Gate.Application.Features.GatePasses.Commands;

public sealed record ProcessGatePassCommand(
    string MessageId,
    string? CorrelationId,
    string? Subject,
    string Action,
    string GatePassNumber,
    string ContainerNumber,
    string? ContainerSize,
    string? CargoStatus,
    string? CycleType,
    string GateType,
    string Status,
    Guid? PartnerId,
    Guid ClientId,
    Guid SiteId,
    string? PartnerCode = null,
    string? Sender = null,
    string? Receiver = null,
    string? TruckNumber = null,
    string? DriverName = null,
    string? GateId = null,
    string? ContainerType = null,
    string? MovementCategory = null,
    string? SpecialHandling = null) : IRequest<ProcessGatePassResult>
{
    public string GatePassStatus => Status;
}
