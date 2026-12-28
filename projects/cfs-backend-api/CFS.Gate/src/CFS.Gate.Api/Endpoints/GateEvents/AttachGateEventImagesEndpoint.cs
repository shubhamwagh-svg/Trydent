using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.GateEvents.Command;
using CFS.Gate.Application.GateEvents.Dto;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class AttachGateEventImagesEndpoint(ISender sender)
    : Endpoint<AttachGateEventImagesRequest, AttachGateEventImagesResponse>
{
    public override void Configure()
    {
        Put("gate/events/{eventId:guid}/images");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create");
        Tags("Gate Events");
        Summary(s =>
        {
            s.Summary = "Attach extracted camera images to a Gate event";
            s.Description = "Uploads and attaches processed high-resolution camera images to an existing Gate event once OCR detection and background frame extraction are complete.";
        });
    }

    public override async Task HandleAsync(AttachGateEventImagesRequest request, CancellationToken ct)
    {
        if (request.Containers is null || request.Containers.Count == 0)
            throw new BadRequestException("Containers with images are required.");

        var containers = request.Containers
            .Select(c => new ContainerImagesInput(
                c.ContainerNumber,
                c.Images.Select(i => new ImageInput(
                    i.ImageType,
                    i.CameraId,
                    i.CapturedAt,
                    i.Image)).ToArray(),
                c.ContainerNumberConfidence,
                c.Size,
                c.Position))
            .ToArray();

        var command = new AttachGateEventImagesCommand(request.EventId, containers);
        var result = await sender.Send(command, ct);

        await Send.OkAsync(
            new AttachGateEventImagesResponse(
                result.EventId,
                result.VisitId,
                result.UploadedImagesCount,
                result.Images.Select(i => new GateEventImageDto(
                    i.Id,
                    i.ImageType,
                    i.CameraId,
                    i.CapturedAt,
                    i.ImageUrl,
                    i.SizeBytes,
                    i.Width,
                    i.Height)).ToArray(),
                result.IsTaskCreated,
                result.TaskCreationError,
                result.TaskStatuses),
            ct);
    }
}
