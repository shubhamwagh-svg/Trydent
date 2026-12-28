using CFS.Integration.Application.GatePass.Dto;
using MediatR;

namespace CFS.Integration.Application.GatePass.Command;

public sealed record ReceiveGatePassBatchCommand(
    IReadOnlyList<GatePassItem> Items,
    bool IsUpdate,
    string ExternalMessageId,
    string CorrelationId) : IRequest<GatePassBatchResult>;
