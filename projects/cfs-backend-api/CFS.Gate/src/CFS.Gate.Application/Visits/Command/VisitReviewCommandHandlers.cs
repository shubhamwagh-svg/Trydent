using System.Text.Json;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Domain.Entities;
using MediatR;

namespace CFS.Gate.Application.Visits.Command;

public sealed class CorrectVisitCommandHandler(
    IVisitRepository visits,
    IUnitOfWork unitOfWork,
    IRequestContextAccessor requestContext,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<CorrectVisitCommand, VisitDetailsDto>
{
    public async Task<VisitDetailsDto> Handle(CorrectVisitCommand request, CancellationToken ct)
    {
        var ctx = requestContext.GetRequiredContext(GatePermissions.GateEventsCreate);
        var userName = requestContext.GetUserName();
        var resolvedUserName = !string.IsNullOrWhiteSpace(request.UpdatedBy)
            ? request.UpdatedBy.Trim()
            : userName;

        var visit = await visits.GetForUpdateAsync(ctx.ClientId, ctx.SiteId, request.VisitId, ct)
            ?? throw new NotFoundException($"Visit '{request.VisitId}' was not found.");

        var previousStatus = visit.GateStatus;
        var changes = new Dictionary<string, object>();
        if (!string.IsNullOrWhiteSpace(request.ContainerNumber) &&
            !string.Equals(visit.ContainerNumber, request.ContainerNumber.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            changes["containerNumber"] = new { old = visit.ContainerNumber, @new = request.ContainerNumber.Trim().ToUpperInvariant() };
        }

        if (!string.IsNullOrWhiteSpace(request.Size) &&
            !string.Equals(visit.ContainerSize, request.Size.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            changes["size"] = new { old = visit.ContainerSize, @new = request.Size.Trim() };
        }

        if (!string.IsNullOrWhiteSpace(request.TruckNumber) &&
            !string.Equals(visit.TruckNumber, request.TruckNumber.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            changes["truckNumber"] = new { old = visit.TruckNumber, @new = request.TruckNumber.Trim().ToUpperInvariant() };
        }

        if (request.SealNo != null &&
            !string.Equals(visit.SealNo, request.SealNo.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            changes["sealNo"] = new { old = visit.SealNo, @new = request.SealNo.Trim() };
        }

        var targetStatus = VisitGateRulesHelper.ResolveCorrectionTargetStatus(request.Status);
        if (targetStatus is not null &&
            !string.Equals(visit.GateStatus, targetStatus, StringComparison.OrdinalIgnoreCase))
        {
            changes["status"] = new { old = visit.GateStatus, @new = targetStatus };
        }

        if (request.Notes is not null &&
            !string.Equals(visit.Notes ?? string.Empty, request.Notes.Trim(), StringComparison.Ordinal))
        {
            changes["notes"] = new { old = visit.Notes, @new = request.Notes.Trim() };
        }

        var now = DateTimeOffset.UtcNow;

        visit.ApplyCorrection(
            request.ContainerNumber,
            request.Size,
            request.TruckNumber,
            request.SealNo,
            request.Notes,
            ctx.UserId,
            resolvedUserName,
            now);

        if (targetStatus is not null)
        {
            if (string.Equals(targetStatus, VisitGateRulesHelper.GateStatusReviewed, StringComparison.OrdinalIgnoreCase))
            {
                visit.SetGateStatus(targetStatus, ctx.UserId, resolvedUserName, now);
            }
            else
            {
                visit.SetGateStatus(targetStatus, null, null, now);
            }

            foreach (var ev in visit.Events)
            {
                ev.SetGateStatus(visit.GateStatus);
            }
        }

        if (changes.Count > 0 || !string.IsNullOrWhiteSpace(request.Notes))
        {
            var changesJson = JsonSerializer.Serialize(changes);
            var audit = VisitAudit.Create(
                ctx.ClientId,
                ctx.SiteId,
                visit.Id,
                ctx.UserId,
                userName,
                "MANUAL_CORRECTION",
                request.Notes,
                changesJson,
                now,
                previousStatus: previousStatus,
                newStatus: visit.GateStatus,
                containerNumber: visit.ContainerNumber,
                clientUpdatedAt: request.UpdatedAt,
                clientUpdatedBy: request.UpdatedBy,
                source: "WEB");

            visits.AddAudit(audit);
        }

        await unitOfWork.SaveChangesAsync(ct);
        visits.InvalidateSiteCache(ctx.ClientId, ctx.SiteId);

        await CFS.Gate.Application.Common.Utils.GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto(
                ctx.ClientId,
                ctx.SiteId,
                "VISIT_CORRECTED",
                visit.VisitNumber,
                EventId: null,
                GatePassNumber: null,
                visit.ContainerNumber,
                DateTimeOffset.UtcNow),
            ct: CancellationToken.None);

        return await visits.GetDetailsAsync(ctx.ClientId, ctx.SiteId, visit.VisitNumber, ct)
            ?? throw new NotFoundException("Updated visit details unavailable.");
    }
}

public sealed class ApproveVisitCommandHandler(
    IVisitRepository visits,
    IUnitOfWork unitOfWork,
    IRequestContextAccessor requestContext,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<ApproveVisitCommand, VisitDetailsDto>
{
    public async Task<VisitDetailsDto> Handle(ApproveVisitCommand request, CancellationToken ct)
    {
        var ctx = requestContext.GetRequiredContext(GatePermissions.VisitsRead);
        var userName = requestContext.GetUserName();
        var resolvedUserName = !string.IsNullOrWhiteSpace(request.UpdatedBy)
            ? request.UpdatedBy.Trim()
            : userName;

        var visit = await visits.GetForUpdateAsync(ctx.ClientId, ctx.SiteId, request.VisitId, ct)
            ?? throw new NotFoundException($"Visit '{request.VisitId}' was not found.");

        var now = DateTimeOffset.UtcNow;
        var previousStatus = visit.GateStatus;
        var changeItems = new List<object>();

        if (!string.IsNullOrWhiteSpace(request.ContainerNumber)
            && !string.Equals(
                VisitGateRulesHelper.NormalizeIdentifier(visit.ContainerNumber),
                VisitGateRulesHelper.NormalizeIdentifier(request.ContainerNumber),
                StringComparison.OrdinalIgnoreCase))
        {
            changeItems.Add(new
            {
                field = "ContainerNumber",
                oldValue = visit.ContainerNumber,
                newValue = VisitGateRulesHelper.NormalizeIdentifier(request.ContainerNumber)
            });
            visit.CorrectContainerNumber(visit.ContainerNumber, request.ContainerNumber, now);
        }

        visit.Approve(ctx.UserId, resolvedUserName, request.Notes, now);
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var target = VisitGateRulesHelper.ResolveApprovalTargetStatus(request.Status);
            if (!string.Equals(visit.GateStatus, target, StringComparison.OrdinalIgnoreCase))
            {
                visit.SetGateStatus(target, ctx.UserId, resolvedUserName, now);
            }
        }

        foreach (var ev in visit.Events)
        {
            ev.SetGateStatus(visit.GateStatus);
        }

        changeItems.Add(new
        {
            field = "Status",
            oldValue = previousStatus,
            newValue = visit.GateStatus
        });

        var audit = VisitAudit.Create(
            ctx.ClientId,
            ctx.SiteId,
            visit.Id,
            ctx.UserId,
            userName,
            "MARK_ACTIVE",
            request.Notes,
            JsonSerializer.Serialize(changeItems),
            now,
            previousStatus: previousStatus,
            newStatus: visit.GateStatus,
            containerNumber: visit.ContainerNumber,
            clientUpdatedAt: request.UpdatedAt,
            clientUpdatedBy: request.UpdatedBy,
            source: "WEB");

        visits.AddAudit(audit);
        await unitOfWork.SaveChangesAsync(ct);
        visits.InvalidateSiteCache(ctx.ClientId, ctx.SiteId);

        await CFS.Gate.Application.Common.Utils.GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto(
                ctx.ClientId,
                ctx.SiteId,
                "VISIT_APPROVED",
                visit.VisitNumber,
                EventId: null,
                GatePassNumber: null,
                visit.ContainerNumber,
                DateTimeOffset.UtcNow),
            ct: CancellationToken.None);

        return await visits.GetDetailsAsync(ctx.ClientId, ctx.SiteId, visit.VisitNumber, ct)
            ?? throw new NotFoundException("Updated visit details unavailable.");
    }
}

public sealed class RejectVisitCommandHandler(
    IVisitRepository visits,
    IUnitOfWork unitOfWork,
    IRequestContextAccessor requestContext,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<RejectVisitCommand, VisitDetailsDto>
{
    public async Task<VisitDetailsDto> Handle(RejectVisitCommand request, CancellationToken ct)
    {
        var ctx = requestContext.GetRequiredContext(GatePermissions.VisitsRead);
        var userName = requestContext.GetUserName();
        var visit = await visits.GetForUpdateAsync(ctx.ClientId, ctx.SiteId, request.VisitId, ct)
            ?? throw new NotFoundException($"Visit '{request.VisitId}' was not found.");

        var now = DateTimeOffset.UtcNow;
        var previousStatus = visit.GateStatus;
        visit.Reject(ctx.UserId, userName, request.Reason, now);
        foreach (var ev in visit.Events)
        {
            ev.SetGateStatus(visit.GateStatus);
        }

        visits.AddAudit(VisitAudit.Create(
            ctx.ClientId,
            ctx.SiteId,
            visit.Id,
            ctx.UserId,
            userName,
            "REJECTED",
            request.Reason,
            JsonSerializer.Serialize(new[] { new { field = "Status", oldValue = previousStatus, newValue = visit.GateStatus } }),
            now,
            previousStatus: previousStatus,
            newStatus: visit.GateStatus,
            containerNumber: visit.ContainerNumber,
            source: "WEB"));

        await unitOfWork.SaveChangesAsync(ct);
        visits.InvalidateSiteCache(ctx.ClientId, ctx.SiteId);

        await CFS.Gate.Application.Common.Utils.GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto(
                ctx.ClientId,
                ctx.SiteId,
                "VISIT_REJECTED",
                visit.VisitNumber,
                EventId: null,
                GatePassNumber: null,
                visit.ContainerNumber,
                DateTimeOffset.UtcNow),
            ct: CancellationToken.None);

        return await visits.GetDetailsAsync(ctx.ClientId, ctx.SiteId, visit.VisitNumber, ct)
            ?? throw new NotFoundException("Updated visit details unavailable.");
    }
}

public sealed class FlagVisitCommandHandler(
    IVisitRepository visits,
    IUnitOfWork unitOfWork,
    IRequestContextAccessor requestContext,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<FlagVisitCommand, VisitDetailsDto>
{
    public async Task<VisitDetailsDto> Handle(FlagVisitCommand request, CancellationToken ct)
    {
        var ctx = requestContext.GetRequiredContext(GatePermissions.VisitsRead);
        var userName = requestContext.GetUserName();
        var visit = await visits.GetForUpdateAsync(ctx.ClientId, ctx.SiteId, request.VisitId, ct)
            ?? throw new NotFoundException($"Visit '{request.VisitId}' was not found.");

        var now = DateTimeOffset.UtcNow;
        var previousStatus = visit.GateStatus;
        visit.FlagForInspection(ctx.UserId, userName, request.Notes, now);
        foreach (var ev in visit.Events)
        {
            ev.SetGateStatus(visit.GateStatus);
        }

        visits.AddAudit(VisitAudit.Create(
            ctx.ClientId,
            ctx.SiteId,
            visit.Id,
            ctx.UserId,
            userName,
            "FLAGGED",
            request.Notes,
            JsonSerializer.Serialize(new[] { new { field = "Status", oldValue = previousStatus, newValue = visit.GateStatus } }),
            now,
            previousStatus: previousStatus,
            newStatus: visit.GateStatus,
            containerNumber: visit.ContainerNumber,
            source: "WEB"));

        await unitOfWork.SaveChangesAsync(ct);
        visits.InvalidateSiteCache(ctx.ClientId, ctx.SiteId);

        await CFS.Gate.Application.Common.Utils.GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto(
                ctx.ClientId,
                ctx.SiteId,
                "VISIT_FLAGGED",
                visit.VisitNumber,
                EventId: null,
                GatePassNumber: null,
                visit.ContainerNumber,
                DateTimeOffset.UtcNow),
            ct: CancellationToken.None);

        return await visits.GetDetailsAsync(ctx.ClientId, ctx.SiteId, visit.VisitNumber, ct)
            ?? throw new NotFoundException("Updated visit details unavailable.");
    }
}

public sealed class BulkApproveVisitsCommandHandler(
    IVisitRepository visits,
    IUnitOfWork unitOfWork,
    IRequestContextAccessor requestContext,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<BulkApproveVisitsCommand, BulkApproveVisitsResultDto>
{
    public async Task<BulkApproveVisitsResultDto> Handle(BulkApproveVisitsCommand request, CancellationToken ct)
    {
        var ctx = requestContext.GetRequiredContext(GatePermissions.VisitsRead);
        var userName = requestContext.GetUserName();
        var resolvedUserName = !string.IsNullOrWhiteSpace(request.UpdatedBy)
            ? request.UpdatedBy.Trim()
            : userName;
        var approved = new List<string>();
        var failed = new List<string>();
        var now = DateTimeOffset.UtcNow;

        foreach (var visitId in request.VisitIds)
        {
            var visit = await visits.GetForUpdateAsync(ctx.ClientId, ctx.SiteId, visitId, ct);
            if (visit is not null)
            {
                var previousStatus = visit.GateStatus;
                visit.Approve(ctx.UserId, resolvedUserName, request.Notes, now);
                if (!string.IsNullOrWhiteSpace(request.Status))
                {
                    var target = VisitGateRulesHelper.ResolveApprovalTargetStatus(request.Status);
                    if (!string.Equals(visit.GateStatus, target, StringComparison.OrdinalIgnoreCase))
                    {
                        visit.SetGateStatus(target, ctx.UserId, resolvedUserName, now);
                    }
                }

                foreach (var ev in visit.Events)
                {
                    ev.SetGateStatus(visit.GateStatus);
                }

                visits.AddAudit(VisitAudit.Create(
                    ctx.ClientId,
                    ctx.SiteId,
                    visit.Id,
                    ctx.UserId,
                    userName,
                    "MARK_ACTIVE",
                    request.Notes,
                    JsonSerializer.Serialize(new[] { new { field = "Status", oldValue = previousStatus, newValue = visit.GateStatus } }),
                    now,
                    previousStatus: previousStatus,
                    newStatus: visit.GateStatus,
                    containerNumber: visit.ContainerNumber,
                    clientUpdatedAt: request.UpdatedAt,
                    clientUpdatedBy: request.UpdatedBy,
                    source: "WEB"));

                approved.Add(visit.VisitNumber);
            }
            else
            {
                failed.Add(visitId);
            }
        }

        if (approved.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(ct);
            visits.InvalidateSiteCache(ctx.ClientId, ctx.SiteId);

            await CFS.Gate.Application.Common.Utils.GateEventNotificationHelper.SafeNotifyAsync(
                serviceProvider,
                new CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto(
                    ctx.ClientId,
                    ctx.SiteId,
                    "VISITS_BULK_APPROVED",
                    VisitId: null,
                    EventId: null,
                    GatePassNumber: null,
                    ContainerNumber: null,
                    DateTimeOffset.UtcNow),
                ct: CancellationToken.None);
        }

        return new BulkApproveVisitsResultDto(approved.Count, approved, failed);
    }
}

