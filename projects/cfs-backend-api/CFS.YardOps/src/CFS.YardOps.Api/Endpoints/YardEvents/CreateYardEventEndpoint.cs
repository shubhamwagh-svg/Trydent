using CFS.YardOps.Application.YardEvents;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class CreateYardEventEndpoint(ISender sender) : Endpoint<CreateYardEventRequest, CreateYardEventResponse>
{
    public override void Configure()
    {
        Post("api/yard-events");
        Policies("yard-inventory.manage");
        Tags("yard-events");
    }

    public override async Task HandleAsync(CreateYardEventRequest r, CancellationToken ct)
    {
        var sensorInputs = r.Sensors
            ?.Select(s => new SensorInput(
                s.SensorType,
                s.SensorId,
                s.DistanceMm,
                s.PickupDetected,
                s.DropDetected,
                s.Timestamp,
                s.Pitch,
                s.Roll,
                s.TiltAngle,
                s.Value,
                s.Unit,
                s.Data)).ToList();

        var primarySensor = sensorInputs?.FirstOrDefault();

        var command = new CreateYardEventCommand(
            r.VisitId,
            r.EventType,
            r.DeviceId,
            r.CapturedAt,
            r.Container is not null
                ? new ContainerInput(r.Container.ContainerNumber, r.Container.ContainerNumberConfidence, r.Container.Size)
                : null,
            r.Event is not null
                ? new EventInput(r.Event.EventStatus, r.Event.EventTimestamp)
                : null,
            r.Gps is not null
                ? new GpsInput(r.Gps.Latitude, r.Gps.Longitude, r.Gps.Altitude, r.Gps.AccuracyMeters, r.Gps.FixType, r.Gps.Satellites, r.Gps.Hdop, r.Gps.Timestamp)
                : null,
            primarySensor,
            r.Images?.Select(x => new ImageInput(x.ImageType, x.CameraId, x.CapturedAt, x.Image)).ToList(),
            sensorInputs,
            r.Tier,
            r.MachineId ?? r.EquipmentId,
            r.Id,
            r.SourceEventId,
            r.TaskId
        );

        var result = await sender.Send(command, ct);
        var response = new CreateYardEventResponse(
            result.EventId,
            result.SourceEventId,
            result.ContainerNumber,
            result.EventStatus,
            result.ParkingSpot,
            result.Tier,
            result.Position,
            result.Status,
            result.ProcessedAt,
            result.MachineId,
            result.CreatedByUserId,
            result.CreatedBy,
            result.CompletedBy,
            result.TaskId
        );

        await Send.OkAsync(response, ct);
    }
}
