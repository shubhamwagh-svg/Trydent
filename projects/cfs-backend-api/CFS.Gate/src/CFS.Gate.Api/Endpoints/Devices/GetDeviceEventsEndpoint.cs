using CFS.Gate.Application.Devices.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Devices;

public sealed class GetDeviceEventsEndpoint(ISender sender)
    : Endpoint<GetDeviceEventsRequest, GetDeviceEventsResponse>
{
    public override void Configure()
    {
        Get("gate/devices/events");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.visits.read|gate.devices.read");
        Tags("Devices");
        Summary(s =>
        {
            s.Summary = "Get latest edge device camera status events";
            s.Description = "Returns only the latest edge device camera status record per device and location from the Device table for the authenticated site, ordered newest timestamp first.";
        });
    }

    public override async Task HandleAsync(GetDeviceEventsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(
            new GetDeviceEventsQuery(
                request.DeviceId,
                request.Location,
                request.EventId,
                request.From,
                request.To),
            ct);

        var items = result
            .Select(x => new RecordDeviceEventResponse(
                x.Id,
                x.EventId,
                x.DeviceId,
                x.Location,
                x.TotalCameras,
                x.CamerasOn,
                x.CamerasOff,
                x.Cameras,
                x.Timestamp,
                x.ReceivedAt))
            .ToArray();

        await Send.OkAsync(new GetDeviceEventsResponse(items), ct);
    }
}
