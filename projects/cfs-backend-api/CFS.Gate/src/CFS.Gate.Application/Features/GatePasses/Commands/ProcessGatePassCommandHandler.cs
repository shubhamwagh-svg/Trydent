using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace CFS.Gate.Application.Features.GatePasses.Commands;

public sealed class ProcessGatePassCommandHandler(
    IGateCommandInboxRepository inbox,
    IGatePassRepository gatePasses,
    IUnitOfWork unitOfWork,
    ILogger<ProcessGatePassCommandHandler> logger,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<ProcessGatePassCommand, ProcessGatePassResult>
{
    public async Task<ProcessGatePassResult> Handle(ProcessGatePassCommand request, CancellationToken ct)
    {
        var messageId = request.MessageId.Trim();
        var now = DateTimeOffset.UtcNow;

        // 1. Check message_id in public.gate_command_inbox
        if (await inbox.ExistsAsync(messageId, ct))
        {
            logger.LogInformation("Message {MessageId} already exists in gate_command_inbox. Safely skipping duplicate.", messageId);
            return new ProcessGatePassResult(request.GatePassNumber, "ALREADY_PROCESSED", now, $"Message {messageId} already processed.");
        }

        // 2. Multi-tenant scope from trusted message payload
        var clientId = request.ClientId;
        var siteId = request.SiteId;

        // 3. Process business operation
        var action = (request.Action ?? "CREATE").Trim().ToUpperInvariant();
        var gatePassNumber = request.GatePassNumber.Trim().ToUpperInvariant();

        var existingPass = await gatePasses.GetByGatePassNumberAsync(clientId, siteId, gatePassNumber, ct);

        string statusResult;
        string messageResult;

        switch (action)
        {
            case "CREATE":
                if (existingPass is not null)
                {
                    existingPass.Update(
                        request.ContainerNumber,
                        request.ContainerSize,
                        request.CargoStatus,
                        request.CycleType,
                        request.GateType,
                        request.Status,
                        request.PartnerId,
                        request.PartnerCode,
                        request.Sender,
                        request.Receiver,
                        now,
                        request.ContainerType,
                        request.MovementCategory,
                        request.SpecialHandling);
                    statusResult = "UPDATED_EXISTING";
                    messageResult = $"Gate pass {gatePassNumber} already existed; updated existing record.";
                    logger.LogInformation("Gate pass {GatePassNumber} already existed for client {ClientId}, site {SiteId}; updated existing record.", gatePassNumber, clientId, siteId);
                }
                else
                {
                    var newPass = GatePass.Create(
                        clientId,
                        siteId,
                        gatePassNumber,
                        request.ContainerNumber,
                        request.ContainerSize,
                        request.CargoStatus,
                        request.CycleType,
                        request.GateType,
                        request.Status,
                        request.PartnerId,
                        request.PartnerCode,
                        request.Sender,
                        request.Receiver,
                        now,
                        request.ContainerType,
                        request.MovementCategory,
                        request.SpecialHandling);
                    gatePasses.Add(newPass);
                    statusResult = "CREATED";
                    messageResult = $"Gate pass {gatePassNumber} created successfully.";
                    logger.LogInformation("Created new gate pass {GatePassNumber} for client {ClientId}, site {SiteId}", gatePassNumber, clientId, siteId);
                }
                break;

            case "UPDATE":
                if (existingPass is not null)
                {
                    existingPass.Update(
                        request.ContainerNumber,
                        request.ContainerSize,
                        request.CargoStatus,
                        request.CycleType,
                        request.GateType,
                        request.Status,
                        request.PartnerId,
                        request.PartnerCode,
                        request.Sender,
                        request.Receiver,
                        now,
                        request.ContainerType,
                        request.MovementCategory,
                        request.SpecialHandling);
                    statusResult = "UPDATED";
                    messageResult = $"Gate pass {gatePassNumber} updated successfully.";
                    logger.LogInformation("Updated gate pass {GatePassNumber} for client {ClientId}, site {SiteId}", gatePassNumber, clientId, siteId);
                }
                else
                {
                    var newPass = GatePass.Create(
                        clientId,
                        siteId,
                        gatePassNumber,
                        request.ContainerNumber,
                        request.ContainerSize,
                        request.CargoStatus,
                        request.CycleType,
                        request.GateType,
                        request.Status,
                        request.PartnerId,
                        request.PartnerCode,
                        request.Sender,
                        request.Receiver,
                        now,
                        request.ContainerType,
                        request.MovementCategory,
                        request.SpecialHandling);
                    gatePasses.Add(newPass);
                    statusResult = "CREATED";
                    messageResult = $"Gate pass {gatePassNumber} created via update upsert.";
                    logger.LogInformation("Created gate pass {GatePassNumber} for client {ClientId}, site {SiteId} via update upsert", gatePassNumber, clientId, siteId);
                }
                break;

            case "CANCEL":
                if (existingPass is not null)
                {
                    existingPass.Cancel(now);
                    statusResult = "GATEPASS_CANCELLED";
                    messageResult = $"Gate pass {gatePassNumber} cancelled successfully.";
                    logger.LogInformation("Cancelled gate pass {GatePassNumber} for client {ClientId}, site {SiteId}", gatePassNumber, clientId, siteId);
                }
                else
                {
                    var cancelledPass = GatePass.Create(
                        clientId,
                        siteId,
                        gatePassNumber,
                        request.ContainerNumber,
                        request.ContainerSize,
                        request.CargoStatus,
                        request.CycleType,
                        request.GateType,
                        "GATEPASS_CANCELLED",
                        request.PartnerId,
                        request.PartnerCode,
                        request.Sender,
                        request.Receiver,
                        now,
                        request.ContainerType,
                        request.MovementCategory,
                        request.SpecialHandling);
                    gatePasses.Add(cancelledPass);
                    statusResult = "GATEPASS_CANCELLED";
                    messageResult = $"Gate pass {gatePassNumber} recorded as cancelled.";
                    logger.LogInformation("Recorded new cancelled gate pass {GatePassNumber} for client {ClientId}, site {SiteId}", gatePassNumber, clientId, siteId);
                }
                break;

            default:
                throw new InvalidOperationException($"Unsupported gate pass action '{action}'.");
        }

        // 4. Insert inbox record
        inbox.Add(GateCommandInbox.Create(messageId, request.CorrelationId, request.Subject, now));

        // 5. Commit same transaction
        await unitOfWork.SaveChangesAsync(ct);

        await GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new GateEventNotificationDto(
                clientId,
                siteId,
                $"GATE_PASS_{statusResult}",
                VisitId: null,
                EventId: null,
                GatePassNumber: gatePassNumber,
                ContainerNumber: request.ContainerNumber,
                OccurredAt: DateTimeOffset.UtcNow),
            logger,
            CancellationToken.None);

        return new ProcessGatePassResult(gatePassNumber, statusResult, now, messageResult);
    }
}
