using CFS.Gate.Application.Devices.Dto;
using MediatR;

namespace CFS.Gate.Application.Devices.Command;

public sealed record RecordDeviceEventCommand(
    string EventId,
    string DeviceId,
    string Location,
    int TotalCameras,
    int CamerasOn,
    int CamerasOff,
    IReadOnlyList<DeviceCameraInput> Cameras,
    DateTimeOffset Timestamp) : IRequest<DeviceEventResponseDto>;
