using CFS.Gate.Application.Devices.Dto;
using MediatR;

namespace CFS.Gate.Application.Devices.Command;
public sealed record RegisterDeviceCommand(string DeviceId,string Name,bool IsActive=true):IRequest<DeviceDto>;
