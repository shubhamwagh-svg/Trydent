using CFS.Gate.Application.GateEvents.Command;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.GateEvents;

public sealed class CorrectGateEventContainerEndpoint(ISender sender) 
    : Endpoint<CorrectGateEventContainerRequest, CorrectGateEventContainerResponse>
{
    public override void Configure()
    {
        Post("gate/events/{eventId:guid}/correct-container");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create");
        Tags("Gate Events");
        Summary(s =>
        {
            s.Summary = "Correct container number for a Gate event";
            s.Description = "Updates the container number (e.g. after confirming a fuzzy match suggestion), updates audit raw OCR history, and reconciles/consumes the matching gate pass.";
        });
    }

    public override async Task HandleAsync(CorrectGateEventContainerRequest request, CancellationToken ct)
    {
        var command = new CorrectGateEventContainerCommand(
            request.EventId,
            request.OriginalContainerNumber,
            request.CorrectedContainerNumber,
            request.GatePassNumber,
            request.Remarks);

        var result = await sender.Send(command, ct);

        await Send.OkAsync(
            new CorrectGateEventContainerResponse(
                result.EventId,
                result.VisitId,
                result.OriginalContainerNumber,
                result.CorrectedContainerNumber,
                result.IsGatePassCreated,
                result.MatchedGatePassNumber,
                result.Status,
                result.Message),
            ct);
    }
}
