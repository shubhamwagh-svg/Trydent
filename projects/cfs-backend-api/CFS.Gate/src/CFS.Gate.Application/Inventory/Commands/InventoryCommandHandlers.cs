using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.Inventory.Models;
using MediatR;

namespace CFS.Gate.Application.Inventory.Commands;

public sealed class MoveContainerHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<MoveContainerCommand, ContainerMoveResultDto>
{
    public async Task<ContainerMoveResultDto> Handle(MoveContainerCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        var actor = ctx.GetUserName();
        var result = await repo.MoveContainerAsync(c.ClientId, c.SiteId, request.ContainerNo, request.Request, actor, ct);
        await GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new GateEventNotificationDto(c.ClientId, c.SiteId, "INVENTORY_MOVED", null, null, null, request.ContainerNo, DateTimeOffset.UtcNow),
            ct: CancellationToken.None);
        await CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityTriggerService.SafeTriggerAsync(
            serviceProvider,
            new CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityEventNotification(
                c.ClientId,
                c.SiteId,
                request.ContainerNo,
                "YARD_MOVE",
                $"Container moved from {result.FromSlot ?? "UNKNOWN"} to {result.ToSlot}.",
                actor,
                result.At,
                result.ToSlot,
                ctx.GetAuthorizationHeader()),
            CancellationToken.None);
        return result;
    }
}

public sealed class CreateContainerHoldHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<CreateContainerHoldCommand, ContainerHoldDto>
{
    public async Task<ContainerHoldDto> Handle(CreateContainerHoldCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.CustomsHoldCreate);
        var actor = ctx.GetUserName();
        var result = await repo.CreateHoldWithContextAsync(
            c.ClientId,
            c.SiteId,
            request.ContainerNo,
            request.Request,
            actor,
            c.UserId,
            strictValidation: true,
            ct);
        await GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new GateEventNotificationDto(c.ClientId, c.SiteId, "INVENTORY_HOLD_CREATED", null, null, null, request.ContainerNo, DateTimeOffset.UtcNow),
            ct: CancellationToken.None);
        await CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityTriggerService.SafeTriggerAsync(
            serviceProvider,
            new CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityEventNotification(
                c.ClientId,
                c.SiteId,
                request.ContainerNo,
                "HOLD_PLACED",
                $"Hold {result.Ref} ({result.Type}) placed: {result.Reason}.",
                actor,
                result.CreatedAt,
                null,
                ctx.GetAuthorizationHeader()),
            CancellationToken.None);
        return result;
    }
}

public sealed class ReleaseContainerHoldHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<ReleaseContainerHoldCommand, ContainerHoldDto>
{
    public async Task<ContainerHoldDto> Handle(ReleaseContainerHoldCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.CustomsHoldRelease);
        var actor = ctx.GetUserName();
        var result = await repo.ReleaseHoldAsync(
            c.ClientId,
            c.SiteId,
            request.HoldIdOrRef,
            request.Request,
            actor,
            c.UserId,
            ct);
        await GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new GateEventNotificationDto(c.ClientId, c.SiteId, "INVENTORY_HOLD_RELEASED", null, null, null, result.ContainerNo, DateTimeOffset.UtcNow),
            ct: CancellationToken.None);
        await CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityTriggerService.SafeTriggerAsync(
            serviceProvider,
            new CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityEventNotification(
                c.ClientId,
                c.SiteId,
                result.ContainerNo,
                "HOLD_RELEASED",
                $"Hold {result.Ref} ({result.Type}) released.",
                actor,
                result.ReleasedAt ?? DateTimeOffset.UtcNow,
                null,
                ctx.GetAuthorizationHeader()),
            CancellationToken.None);
        return result;
    }
}

public sealed class UploadContainerDocumentHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<UploadContainerDocumentCommand, ContainerDocumentDto>
{
    public Task<ContainerDocumentDto> Handle(UploadContainerDocumentCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        var actor = ctx.GetUserName();
        return repo.UploadDocumentAsync(
            c.ClientId,
            c.SiteId,
            request.ContainerNo,
            request.Type,
            request.FileName,
            request.ContentType,
            request.SizeBytes,
            request.FileBytes,
            actor,
            ct);
    }
}

public sealed class DeleteContainerDocumentHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<DeleteContainerDocumentCommand, bool>
{
    public async Task<bool> Handle(DeleteContainerDocumentCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        var actor = ctx.GetUserName();
        var deleted = await repo.DeleteDocumentAsync(c.ClientId, c.SiteId, request.DocumentId, actor, ct);
        if (!deleted)
            throw new NotFoundException($"Document '{request.DocumentId}' was not found.");
        return true;
    }
}

public sealed class AddContainerHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<AddContainerCommand, InventoryContainerDto>
{
    public async Task<InventoryContainerDto> Handle(AddContainerCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        var actor = ctx.GetUserName();
        var result = await repo.AddContainerAsync(c.ClientId, c.SiteId, request.Request, actor, ct);
        await GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new GateEventNotificationDto(c.ClientId, c.SiteId, "INVENTORY_ADDED", null, null, null, result.ContainerNo, DateTimeOffset.UtcNow),
            ct: CancellationToken.None);
        return result;
    }
}

public sealed class BulkAddContainersHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<BulkAddContainersCommand, BulkAddContainersResponseDto>
{
    public async Task<BulkAddContainersResponseDto> Handle(BulkAddContainersCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        var actor = ctx.GetUserName();
        var result = await repo.BulkAddContainersAsync(c.ClientId, c.SiteId, request.Request, actor, ct);
        await GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new GateEventNotificationDto(c.ClientId, c.SiteId, "INVENTORY_BULK_ADDED", null, null, null, null, DateTimeOffset.UtcNow),
            ct: CancellationToken.None);
        return result;
    }
}

public sealed class EditContainerHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<EditContainerCommand, InventoryContainerDto>
{
    public async Task<InventoryContainerDto> Handle(EditContainerCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        var actor = ctx.GetUserName();
        var result = await repo.EditContainerAsync(c.ClientId, c.SiteId, request.CurrentContainerNo, request.Request, actor, ct);
        await GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new GateEventNotificationDto(c.ClientId, c.SiteId, "INVENTORY_UPDATED", null, null, null, result.ContainerNo, DateTimeOffset.UtcNow),
            ct: CancellationToken.None);
        return result;
    }
}

public sealed class StarContainerHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<StarContainerCommand, bool>
{
    public Task<bool> Handle(StarContainerCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.SetContainerStarAsync(c.ClientId, c.SiteId, c.UserId, request.ContainerNo, request.Starred, ct);
    }
}

public sealed class CreateSavedFilterHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<CreateSavedFilterCommand, SavedFilterDto>
{
    public Task<SavedFilterDto> Handle(CreateSavedFilterCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.CreateSavedFilterAsync(c.ClientId, c.SiteId, c.UserId, request.Request, ct);
    }
}

public sealed class DeleteSavedFilterHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<DeleteSavedFilterCommand, bool>
{
    public async Task<bool> Handle(DeleteSavedFilterCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        var deleted = await repo.DeleteSavedFilterAsync(c.ClientId, c.SiteId, c.UserId, request.FilterId, ct);
        if (!deleted)
            throw new NotFoundException($"Saved filter '{request.FilterId}' was not found.");
        return true;
    }
}

public sealed class UpsertContainerCustomsHandler(
    IInventoryRepository repo,
    IRequestContextAccessor ctx)
    : IRequestHandler<UpsertContainerCustomsCommand, ContainerCustomsDto>
{
    public Task<ContainerCustomsDto> Handle(UpsertContainerCustomsCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        var actor = ctx.GetUserName();
        return repo.UpsertCustomsAsync(c.ClientId, c.SiteId, request.ContainerNo, request.Request, actor, ct);
    }
}

