using CFS.YardOps.Application.YardEvents;
using FastEndpoints;
using MediatR;

namespace CFS.YardOps.Api.Endpoints.YardEvents;

public sealed class UpdateYardEventEndpoint(ISender sender) : Endpoint<UpdateYardEventRequest, UpdateYardEventResponse>
{
    public override void Configure()
    {
        Put("api/yard-events/{id:guid}", "api/yard-events");
        Policies("yard-inventory.manage");
        Tags("yard-events");
        Summary(s =>
        {
            s.Summary = "Update an existing yard event";
            s.Description = "Updates metadata, container details, GPS, sensor data, or attaches images for an existing yard event by Id or SourceEventId.";
        });
    }

    public override async Task HandleAsync(UpdateYardEventRequest r, CancellationToken ct)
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

        var command = new UpdateYardEventCommand(
            r.Id,
            r.SourceEventId,
            r.VisitId,
            r.EventType,
            r.DeviceId,
            r.CapturedAt,
            r.Container is null ? null : new ContainerInput(r.Container.ContainerNumber, r.Container.ContainerNumberConfidence, r.Container.Size),
            r.Event is null ? null : new EventInput(r.Event.EventStatus, r.Event.EventTimestamp),
            r.Gps is null ? null : new GpsInput(r.Gps.Latitude, r.Gps.Longitude, r.Gps.Altitude, r.Gps.AccuracyMeters, r.Gps.FixType, r.Gps.Satellites, r.Gps.Hdop, r.Gps.Timestamp),
            primarySensor,
            r.Images?.Select(x => new ImageInput(x.ImageType, x.CameraId, x.CapturedAt, x.Image)).ToList(),
            sensorInputs,
            r.Tier,
            r.MachineId ?? r.EquipmentId,
            r.TaskId
        );

        var result = await sender.Send(command, ct);
        var response = new UpdateYardEventResponse(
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
            result.UpdatedByUserId,
            result.UpdatedBy,
            result.CompletedBy,
            result.TaskId
        );

        await Send.OkAsync(response, ct);
    }
}
