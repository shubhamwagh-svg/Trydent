using CFS.Gate.Application.GateEvents.Dto;
using MediatR;

namespace CFS.Gate.Application.GateEvents.Command;

public sealed record CorrectGateEventContainerCommand(
    Guid EventId,
    string OriginalContainerNumber,
    string CorrectedContainerNumber,
    string? GatePassNumber = null,
    string? Remarks = null) : IRequest<CorrectGateEventContainerResponse>;
