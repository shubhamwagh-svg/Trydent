using CFS.Gate.Application.GateEvents.Dto;
using MediatR;

namespace CFS.Gate.Application.GateEvents.Command;

public sealed record CreateGateEventCommand(
    string VisitId,
    string EventType,
    string DeviceId,
    DateTimeOffset CapturedAt,
    IReadOnlyList<ContainerInput> Containers,
    TruckInput Truck,
    DriverInput? Driver) : IRequest<GateEventResponse>;
