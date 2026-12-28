using CFS.Gate.Application.Devices.Dto;
using MediatR;

namespace CFS.Gate.Application.Devices.Query; 
public sealed record ListDevicesQuery:IRequest<IReadOnlyList<DeviceDto>>;
