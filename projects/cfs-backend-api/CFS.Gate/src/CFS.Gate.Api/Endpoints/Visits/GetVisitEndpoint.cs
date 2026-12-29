using CFS.Gate.Application.Visits.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed class GetVisitEndpoint(ISender sender) : Endpoint<GetVisitRequest, GetVisitResponse>
{
    public override void Configure()
    {
        Get("gate/visits/{VisitId}");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.visits.read");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Get Gate visit details";
            s.Description = "Returns full details for a single visit including events, containers, and images. Supports optional eventType (GATE_IN or GATE_OUT) query parameter to return only images for that gate event type.";
        });
    }

    public override async Task HandleAsync(GetVisitRequest request, CancellationToken ct)
    {
        var item = await sender.Send(new GetVisitQuery(request.VisitId, request.EventType), ct);
        if (item is null)
        {
            await Send.NotFoundAsync(ct);
            return;
        }

        var events = item.Events.Select(e => new GetVisitEventDto(
            e.Id,
            e.SourceEventId,
            e.EventType,
            e.DeviceId,
            e.CapturedAt,
            e.ReceivedAt,
            e.CreatedByUserId,
            e.DetectedContainerNumber,
            e.DetectedContainerConfidence,
            e.DetectedContainerSize,
            e.DetectedTruckNumber,
            e.DetectedTruckConfidence,
            e.Images.Select(i => new GetVisitImageDto(
                i.Id,
                i.ImageType,
                i.CameraId,
                i.CapturedAt,
                i.ImageUrl,
                i.SizeBytes,
                i.Width,
                i.Height)).ToArray(),
            e.GateStatus
        )).ToArray();

        var containers = item.Containers.Select(c => new GetVisitContainerDto(
            c.Id,
            c.ContainerNumber,
            c.ContainerNumberConfidence,
            c.Size,
            c.Position,
            c.IsoCode,
            c.Images.Select(i => new GetVisitImageDto(
                i.Id,
                i.ImageType,
                i.CameraId,
                i.CapturedAt,
                i.ImageUrl,
                i.SizeBytes,
                i.Width,
                i.Height)).ToArray(),
            c.Location,
            c.DamageFlag,
            c.GateType,
            c.ContainerType,
            c.ImportType,
            c.IgmNumber,
            c.ItemNumber,
            c.Hazardous,
            c.OnHold,
            c.Buffer,
            c.Machine,
            c.TrailerNumber,
            c.SealNo,
            c.Notes
        )).ToArray();

        await Send.OkAsync(new GetVisitResponse(
            item.Id,
            item.VisitId,
            item.ContainerNumber,
            item.ContainerConfidence,
            item.ContainerSize,
            item.TruckNumber,
            item.TruckConfidence,
            item.DriverName,
            item.DriverId,
            item.Status,
            item.ArrivedAt,
            item.DepartedAt,
            item.CreatedAt,
            item.UpdatedAt,
            events,
            containers,
            item.Source,
            item.BookingNo,
            item.DocsStatus,
            item.TaskId,
            item.GatePassNo,
            item.ReviewStatus,
            item.ReviewNotes,
            item.ReviewedByUserId,
            item.ReviewedAt,
            item.SealNo,
            item.Notes,
            item.Location,
            item.GateType,
            item.ContainerType,
            item.ImportType,
            item.IgmNumber,
            item.ItemNumber,
            item.Hazardous,
            item.OnHold,
            item.Buffer,
            item.Machine,
            item.TrailerNumber,
            item.DamageFlag,
            item.LastEditedByUserId,
            item.LastEditedByUserName,
            item.LastEditedAt,
            item.Audits,
            item.GateStatus,
            item.ReviewedByUserName,
            item.Exceptions,
            item.DriverMobile,
            item.Transporter,
            item.ExpectedContainerNumber,
            item.ExpectedTruckNumber), ct);
    }
}
