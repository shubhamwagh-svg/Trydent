using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Domain.Exceptions;
using MediatR;
using Microsoft.Extensions.Logging;

namespace CFS.Gate.Application.GateEvents.Command;

public sealed class CorrectGateEventContainerHandler(
    IVisitRepository visits,
    IGatePassRepository gatePasses,
    IUnitOfWork unitOfWork,
    IRequestContextAccessor context,
    IServiceProvider? serviceProvider = null) : IRequestHandler<CorrectGateEventContainerCommand, CorrectGateEventContainerResponse>
{
    public async Task<CorrectGateEventContainerResponse> Handle(
        CorrectGateEventContainerCommand command,
        CancellationToken ct)
    {
        var ctx = context.GetRequiredContext("gate.events.create");

        var visit = await visits.GetVisitByEventIdAsync(ctx.ClientId, ctx.SiteId, command.EventId, ct);
        if (visit is null)
            throw new NotFoundException($"Gate event '{command.EventId}' was not found.");

        var gateEvent = visit.Events.FirstOrDefault(e => e.Id == command.EventId);
        if (gateEvent is null)
            throw new NotFoundException($"Gate event '{command.EventId}' was not found.");

        var eventTypeString = gateEvent.EventType == GateEventType.GateIn ? "GATE_IN" : "GATE_OUT";

        // Tier 1: If a specific gate pass number was provided, attempt direct lookup
        GatePass? activePass = null;
        if (!string.IsNullOrWhiteSpace(command.GatePassNumber))
        {
            var passByNumber = await gatePasses.GetByGatePassNumberAsync(
                ctx.ClientId,
                ctx.SiteId,
                command.GatePassNumber.Trim(),
                ct);

            if (passByNumber is not null &&
                (passByNumber.IsDeleted == null || passByNumber.IsDeleted == false) &&
                passByNumber.Status != "GATEPASS_CANCELLED")
            {
                activePass = passByNumber;
            }
        }

        // Tier 2: Look up active pass by the corrected container number and gate direction
        if (activePass is null)
        {
            activePass = await gatePasses.FindActiveByContainerAsync(
                ctx.ClientId,
                ctx.SiteId,
                command.CorrectedContainerNumber,
                eventTypeString,
                ct);
        }

        var now = DateTimeOffset.UtcNow;
        bool isPassCreated = false;
        string? matchedPassNumber = null;

        if (activePass is not null)
        {
            activePass.MarkAsConsumed(now);
            isPassCreated = true;
            matchedPassNumber = activePass.GatePassNumber;
        }

        try
        {
            gateEvent.CorrectContainer(command.OriginalContainerNumber, command.CorrectedContainerNumber, isPassCreated);
            visit.CorrectContainerNumber(command.OriginalContainerNumber, command.CorrectedContainerNumber, now);

            await unitOfWork.SaveChangesAsync(ct);
            var invRepo = serviceProvider?.GetService(typeof(IInventoryRepository)) as IInventoryRepository;
            invRepo?.InvalidateDwellCache(ctx.ClientId, ctx.SiteId);
            if (invRepo is not null && !string.IsNullOrWhiteSpace(command.CorrectedContainerNumber))
            {
                try
                {
                    var corrNo = new string(command.CorrectedContainerNumber.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
                    if (!string.IsNullOrEmpty(corrNo))
                    {
                        await invRepo.RefreshContainerCurrentAsync(ctx.ClientId, ctx.SiteId, [corrNo], ct);
                    }
                }
                catch { }
            }
        }
        catch (DomainRuleException ex)
        {
            throw new ConflictException(ex.Message);
        }

        if (gateEvent.EventType == GateEventType.GateOut)
        {
            var logger = serviceProvider?.GetService(typeof(ILogger<CorrectGateEventContainerHandler>)) as ILogger<CorrectGateEventContainerHandler>;
            var correctedNormalized = new string(
                command.CorrectedContainerNumber
                    .Where(char.IsLetterOrDigit)
                    .Select(char.ToUpperInvariant)
                    .ToArray());

            var inventory = serviceProvider?.GetService(typeof(IInventoryRepository)) as IInventoryRepository;
            if (inventory is not null && !string.IsNullOrWhiteSpace(correctedNormalized))
            {
                try
                {
                    await inventory.MarkContainersGatedOutAsync(
                        ctx.ClientId,
                        ctx.SiteId,
                        [correctedNormalized],
                        gateEvent.CapturedAt,
                        gateEvent.SourceEventId,
                        ctx.UserId.ToString(),
                        ct);
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(
                        ex,
                        "Failed to mark corrected container {ContainerNo} as Gate Out on event {EventId}.",
                        correctedNormalized,
                        gateEvent.Id);
                }
            }

            var yardTaskReader = serviceProvider?.GetService(typeof(IYardTaskLocationReader)) as IYardTaskLocationReader;
            if (yardTaskReader is not null)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(correctedNormalized) || !string.IsNullOrWhiteSpace(visit.VisitNumber))
                    {
                        await yardTaskReader.ReleasePlacementsOnGateOutAsync(
                            ctx.ClientId,
                            ctx.SiteId,
                            string.IsNullOrWhiteSpace(correctedNormalized) ? [] : [correctedNormalized],
                            gateEvent.CapturedAt,
                            gateEvent.SourceEventId,
                            ct,
                            visit.VisitNumber);
                    }
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(
                        ex,
                        "Failed to release YardOps placements for corrected Gate-Out container {ContainerNo} on event {EventId}.",
                        correctedNormalized,
                        gateEvent.Id);
                }
            }
        }

        var status = isPassCreated ? "CORRECTED_AND_VERIFIED" : "CORRECTED_WITHOUT_GATE_PASS";
        var message = isPassCreated
            ? $"Container number updated from '{command.OriginalContainerNumber}' to '{command.CorrectedContainerNumber}'. Active Gate Pass '{matchedPassNumber}' linked and marked as consumed."
            : $"Container number updated from '{command.OriginalContainerNumber}' to '{command.CorrectedContainerNumber}'. No active matching Gate Pass found.";

        await CFS.Gate.Application.Common.Utils.GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto(
                ctx.ClientId,
                ctx.SiteId,
                "GATE_CONTAINER_CORRECTED",
                visit.VisitNumber,
                gateEvent.Id,
                matchedPassNumber,
                command.CorrectedContainerNumber,
                DateTimeOffset.UtcNow),
            serviceProvider?.GetService(typeof(ILogger<CorrectGateEventContainerHandler>)) as ILogger<CorrectGateEventContainerHandler>,
            CancellationToken.None);

        return new CorrectGateEventContainerResponse(
            gateEvent.Id,
            visit.VisitNumber,
            command.OriginalContainerNumber,
            command.CorrectedContainerNumber,
            isPassCreated,
            matchedPassNumber,
            status,
            message);
    }
}
