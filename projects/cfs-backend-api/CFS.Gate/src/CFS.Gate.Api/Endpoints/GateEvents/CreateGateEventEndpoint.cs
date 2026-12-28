using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.GateEvents.Command;
using CFS.Gate.Application.GateEvents.Dto;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class CreateGateEventEndpoint(ISender sender) : Endpoint<CreateGateEventRequest, CreateGateEventResponse>
{
    public override void Configure()
    {
        Post("gate/events");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create");
        Tags("Gate Events");
        Summary(s =>
        {
            s.Summary = "Capture Gate IN or Gate OUT";
            s.Description = "Tenant-scoped, device-validated and idempotent Gate event ingestion. ClientId and SiteId are resolved from the signed CFS.Admin token. The request supports one or two containers, with images grouped under the container they belong to.";
        });
    }

    public override async Task HandleAsync(CreateGateEventRequest request, CancellationToken ct)
    {
        var resolvedContainers = request.GetResolvedContainers();
        if (resolvedContainers.Count == 0)
            throw new BadRequestException("Container details are required.");

        if (request.Truck is null || string.IsNullOrWhiteSpace(request.Truck.TruckNumber))
            throw new BadRequestException("Truck number is required.");

        var containers = resolvedContainers
            .Select(container => new ContainerInput(
                container.ContainerNumber,
                container.ContainerNumberConfidence,
                container.Size,
                container.Position,
                container.Images?.Select(image => new ImageInput(
                    image.ImageType,
                    image.CameraId,
                    image.CapturedAt,
                    image.Image)).ToArray() ?? [],
                container.Location,
                container.DamageFlag,
                container.GateType,
                container.ContainerType,
                container.ImportType,
                container.IgmNumber,
                container.ItemNumber,
                container.Hazardous,
                container.OnHold,
                container.Buffer,
                container.Machine,
                container.TrailerNumber,
                container.SealNo,
                container.Notes))
            .ToArray();

        var command = new CreateGateEventCommand(
            request.VisitId,
            request.EventType,
            request.DeviceId,
            request.CapturedAt,
            containers,
            new TruckInput(request.Truck.TruckNumber, request.Truck.TruckConfidence),
            request.Driver is null ? null : new DriverInput(
                request.Driver.DriverName,
                request.Driver.DriverId,
                request.Driver.DriverMobile,
                request.Driver.Transporter));

        var result = await sender.Send(command, ct);

        await Send.OkAsync(
            new CreateGateEventResponse(
                result.VisitDatabaseId,
                result.VisitId,
                result.EventId,
                result.SourceEventId,
                result.EventType,
                result.CapturedAt,
                result.Images.Select(i => new GateEventImageDto(
                    i.Id,
                    i.ImageType,
                    i.CameraId,
                    i.CapturedAt,
                    i.ImageUrl,
                    i.SizeBytes,
                    i.Width,
                    i.Height)).ToArray(),
                result.IsGatePassCreated,
                result.AlertStatus,
                result.AlertMessage,
                result.ContainerStatuses?.Select(c => new ContainerGatePassStatusResponse(
                    c.ContainerNumber,
                    c.IsGatePassCreated,
                    c.GatePassNumber,
                    c.Suggestion is null ? null : new ContainerFuzzySuggestionResponse(
                        c.Suggestion.OriginalOcrNumber,
                        c.Suggestion.SuggestedContainerNumber,
                        c.Suggestion.GatePassNumber,
                        c.Suggestion.GatePassId,
                        c.Suggestion.EditDistance,
                        c.Suggestion.SimilarityPercentage))).ToArray() ?? [],
                result.Suggestions?.Select(s => new ContainerFuzzySuggestionResponse(
                    s.OriginalOcrNumber,
                    s.SuggestedContainerNumber,
                    s.GatePassNumber,
                    s.GatePassId,
                    s.EditDistance,
                    s.SimilarityPercentage)).ToArray() ?? [],
                result.IsTaskCreated,
                result.TaskCreationError,
                result.TaskStatuses?.Select(t => new GateInTaskStatusResponse(
                    t.ContainerNumber,
                    t.IsTaskCreated,
                    t.TaskId,
                    t.UsedFallback,
                    t.ErrorMessage)).ToArray()),
            ct);
    }
}
