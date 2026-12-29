using CFS.Gate.Application.GateEvents.Dto;
using MediatR;

namespace CFS.Gate.Application.GateEvents.Command;

public sealed record AttachGateEventImagesCommand(
    Guid EventId,
    IReadOnlyList<ContainerImagesInput> Containers) : IRequest<AttachGateEventImagesResult>;
