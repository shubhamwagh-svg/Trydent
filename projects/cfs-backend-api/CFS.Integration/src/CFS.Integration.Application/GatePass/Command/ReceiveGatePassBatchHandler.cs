using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CFS.Integration.Application.Abstractions.Persistence;
using CFS.Integration.Application.Abstractions.Security;
using CFS.Integration.Application.GatePass.Dto;
using CFS.Integration.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CFS.Integration.Application.GatePass.Command;

public sealed class ReceiveGatePassBatchHandler(
    IIntegrationRepository repository,
    IUnitOfWork unitOfWork,
    IPartnerContextAccessor partnerContext,
    GatePassItemValidator itemValidator)
    : IRequestHandler<ReceiveGatePassBatchCommand, GatePassBatchResult>
{
    public async Task<GatePassBatchResult> Handle(ReceiveGatePassBatchCommand request, CancellationToken ct)
    {
        var partner = partnerContext.GetRequiredPartner();
        var now = DateTimeOffset.UtcNow;

        var duplicateBatch = await repository.GetInboundByExternalIdAsync(partner.Id, request.ExternalMessageId, ct);
        if (duplicateBatch is not null)
        {
            var duplicateItems = request.Items
                .Select(x => new GatePassItemResult(x.GatePassNumber, "duplicate"))
                .ToArray();

            return new GatePassBatchResult(request.CorrelationId, request.Items.Count, 0, 0, duplicateItems.Length, duplicateItems);
        }

        var payloadJson = JsonSerializer.Serialize(request.Items);
        var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payloadJson)));

        var inbound = InboundMessage.Create(
            partner.Id,
            request.ExternalMessageId,
            request.IsUpdate ? "gate-pass.update.v1" : "gate-pass.create.v1",
            payloadJson,
            payloadHash,
            request.CorrelationId,
            now);

        repository.AddInbound(inbound);

        var gatePassNumbers = request.Items
            .Select(x => x.GatePassNumber)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var existingByNumber = (await repository.GetGatePassesByNumbersAsync(partner.Id, gatePassNumbers, ct))
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);

        var results = new List<GatePassItemResult>(request.Items.Count);
        var accepted = 0;
        var rejected = 0;

        foreach (var item in request.Items)
        {
            var validation = await itemValidator.ValidateAsync(item, ct);
            if (!validation.IsValid)
            {
                rejected++;
                results.Add(new GatePassItemResult(
                    item.GatePassNumber,
                    "rejected",
                    "VALIDATION_FAILED",
                    string.Join("; ", validation.Errors.Select(x => x.ErrorMessage).Distinct())));
                continue;
            }

            if (!string.Equals(item.Sendor.Trim(), partner.ExpectedSender, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(item.Receiver.Trim(), partner.ExpectedReceiver, StringComparison.OrdinalIgnoreCase))
            {
                rejected++;
                results.Add(new GatePassItemResult(
                    item.GatePassNumber,
                    "rejected",
                    "PARTNER_MISMATCH",
                    "Sendor/Receiver do not match the authenticated integration partner."));
                continue;
            }

            existingByNumber.TryGetValue(item.GatePassNumber, out var gatePass);

            if (request.IsUpdate)
            {
                if (gatePass is null)
                {
                    rejected++;
                    results.Add(new GatePassItemResult(
                        item.GatePassNumber,
                        "rejected",
                        "GATE_PASS_NOT_FOUND",
                        $"Gate pass '{item.GatePassNumber}' does not exist for update."));
                    continue;
                }

                gatePass.Apply(
                    item.ContainerNumber, item.ContainerSize, item.CargoStatus,
                    item.CycleType, item.GateType, item.GatePassStatus, now,
                    item.ContainerType, item.MovementCategory, item.SpecialHandling);
            }
            else
            {
                if (gatePass is not null)
                {
                    if (string.Equals(gatePass.GatePassStatus, item.GatePassStatus, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(gatePass.GateType, item.GateType, StringComparison.OrdinalIgnoreCase))
                    {
                        results.Add(new GatePassItemResult(item.GatePassNumber, "duplicate"));
                    }
                    else
                    {
                        rejected++;
                        results.Add(new GatePassItemResult(
                            item.GatePassNumber,
                            "rejected",
                            "GATE_PASS_ALREADY_EXISTS",
                            $"Gate pass '{item.GatePassNumber}' already exists."));
                    }
                    continue;
                }

                gatePass = GatePassRecord.Create(
                    partner.Id, item.GatePassNumber, item.ContainerNumber, item.ContainerSize,
                    item.CargoStatus, item.CycleType, item.GateType, item.GatePassStatus, now,
                    item.ContainerType, item.MovementCategory, item.SpecialHandling);
                repository.AddGatePass(gatePass);
                existingByNumber[item.GatePassNumber] = gatePass;
            }

            var messageId = Guid.NewGuid();
            var wireMessage = new GatePassCommandMessageV1(
                1,
                messageId,
                partner.Id,
                partner.ClientId,
                partner.SiteId,
                request.IsUpdate ? "UPDATE" : "CREATE",
                item.GatePassNumber,
                item.ContainerNumber.Trim().ToUpperInvariant(),
                item.ContainerSize.Trim(),
                item.CargoStatus.Trim().ToUpperInvariant(),
                item.CycleType.Trim().ToUpperInvariant(),
                item.GateType.Trim().ToUpperInvariant(),
                item.GatePassStatus.Trim().ToUpperInvariant(),
                now,
                request.CorrelationId,
                item.ContainerType?.Trim().ToUpperInvariant(),
                item.MovementCategory?.Trim().ToUpperInvariant(),
                item.SpecialHandling?.Trim().ToUpperInvariant());

            repository.AddOutbox(IntegrationOutboxMessage.Create(
                "gate-commands",
                request.IsUpdate ? "gate-pass.updated.v1" : "gate-pass.received.v1",
                messageId.ToString("N"),
                JsonSerializer.Serialize(wireMessage),
                request.CorrelationId,
                now));

            accepted++;
            results.Add(new GatePassItemResult(item.GatePassNumber, "accepted"));
        }

        if (accepted > 0)
            inbound.MarkAccepted(now);
        else if (rejected > 0)
            inbound.MarkRejected("No item in the batch was accepted.", now);
        else
            inbound.MarkAccepted(now);

        await unitOfWork.SaveChangesAsync(ct);

        return new GatePassBatchResult(
            request.CorrelationId,
            request.Items.Count,
            accepted,
            rejected,
            results.Count(x => x.Status == "duplicate"),
            results);
    }
}
