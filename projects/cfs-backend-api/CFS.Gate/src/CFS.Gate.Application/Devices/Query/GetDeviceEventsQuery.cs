using CFS.Gate.Application.Devices.Dto;
using MediatR;

namespace CFS.Gate.Application.Devices.Query;

public sealed record GetDeviceEventsQuery(
    string? DeviceId = null,
    string? Location = null,
    string? EventId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null) : IRequest<IReadOnlyList<DeviceEventResponseDto>>;
