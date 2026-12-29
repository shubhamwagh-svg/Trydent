using CFS.Integration.Application.GatePass.Command;
using CFS.Integration.Application.GatePass.Dto;
using FastEndpoints;
using MediatR;

namespace CFS.Integration.Api.Endpoints.GatePass;

public sealed class UpdateGatePassEndpoint(ISender sender) : Endpoint<GatePassBatchRequest, GatePassBatchResponse>
{
    public override void Configure()
    {
        Put("integration/gate-pass");
        AllowAnonymous();
        Tags("Integration - Gate Pass");
        Summary(s =>
        {
            s.Summary = "Update or cancel one or more gate-pass records.";
            s.Description = "Partner-authenticated B2B endpoint. Accepts a single gate-pass object or an array of gate-pass objects. Requires X-Partner-Code, X-Integration-Key and preferably Idempotency-Key headers.";
        });
    }

    public override async Task HandleAsync(GatePassBatchRequest req, CancellationToken ct)
    {
        if (req is null || req.Count == 0)
        {
            AddError("At least one gate-pass item is required.");
            await Send.ErrorsAsync(400, ct);
            return;
        }

        if (req.Count > 500)
        {
            AddError("A maximum of 500 gate-pass records is allowed per request.");
            await Send.ErrorsAsync(400, ct);
            return;
        }

        var externalMessageId = HttpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(externalMessageId))
            externalMessageId = $"AUTO-{Guid.NewGuid():N}";

        var command = new ReceiveGatePassBatchCommand(
            req.Select(x => new GatePassItem(
                x.Sendor, x.Receiver, x.GatePassNumber, x.ContainerNumber,
                x.ContainerSize, x.CargoStatus, x.CycleType, x.GateType, x.GatePassStatus,
                x.ContainerType, x.MovementCategory, x.SpecialHandling)).ToArray(),
            true,
            externalMessageId,
            HttpContext.TraceIdentifier);

        var result = await sender.Send(command, ct);

        var response = new GatePassBatchResponse(
            result.CorrelationId, result.Received, result.Accepted, result.Rejected, result.Duplicates,
            result.Items.Select(x => new GatePassItemResponse(x.GatePassNumber, x.Status, x.ErrorCode, x.Message)).ToArray());

        var status = result.Accepted > 0
            ? 202
            : (result.Rejected > 0
                ? (result.Duplicates == 0 && result.Items.All(x => x.ErrorCode == "GATE_PASS_NOT_FOUND") ? 404 : 400)
                : 200);
        await Send.ResponseAsync(response, status, ct);
    }
}
