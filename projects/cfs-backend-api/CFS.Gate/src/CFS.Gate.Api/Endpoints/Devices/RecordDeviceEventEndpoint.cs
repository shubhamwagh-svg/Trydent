using CFS.Gate.Application.Devices.Command;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Devices;

public sealed class RecordDeviceEventEndpoint(ISender sender)
    : Endpoint<RecordDeviceEventRequest, RecordDeviceEventResponse>
{
    public override void Configure()
    {
        Post("gate/devices/events");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create|gate.devices.manage");
        Tags("Devices");
        Summary(s =>
        {
            s.Summary = "Ingest edge device camera status event";
            s.Description = "Tenant-scoped, idempotent ingestion for external edge gate camera health/status events stored in the Device table.";
        });
    }

    public override async Task HandleAsync(RecordDeviceEventRequest request, CancellationToken ct)
    {
        var command = new RecordDeviceEventCommand(
            request.EventId,
            request.DeviceId,
            request.Location,
            request.TotalCameras,
            request.CamerasOn,
            request.CamerasOff,
            request.Cameras ?? [],
            request.Timestamp);

        var result = await sender.Send(command, ct);

        await Send.OkAsync(
            new RecordDeviceEventResponse(
                result.Id,
                result.EventId,
                result.DeviceId,
                result.Location,
                result.TotalCameras,
                result.CamerasOn,
                result.CamerasOff,
                result.Cameras,
                result.Timestamp,
                result.ReceivedAt),
            ct);
    }
}
