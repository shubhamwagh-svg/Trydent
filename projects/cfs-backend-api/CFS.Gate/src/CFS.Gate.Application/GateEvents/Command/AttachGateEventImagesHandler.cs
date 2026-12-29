using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Domain.Exceptions;
using MediatR;

namespace CFS.Gate.Application.GateEvents.Command;

public sealed class AttachGateEventImagesHandler(
    IVisitRepository visits,
    IUnitOfWork unitOfWork,
    IImageStorage imageStorage,
    IRequestContextAccessor context,
    IServiceProvider? serviceProvider = null) : IRequestHandler<AttachGateEventImagesCommand, AttachGateEventImagesResult>
{
    private const int MaxSaveAttempts = 3;

    public async Task<AttachGateEventImagesResult> Handle(
        AttachGateEventImagesCommand command,
        CancellationToken ct)
    {
        var ctx = context.GetRequiredContext(GatePermissions.GateEventsCreate);

        // 1. Initial validation and metadata resolution
        var initialVisit = await visits.GetVisitByEventIdAsync(ctx.ClientId, ctx.SiteId, command.EventId, ct);
        if (initialVisit is null)
            throw new NotFoundException($"Gate event '{command.EventId}' was not found.");

        var initialGateEvent = initialVisit.Events.FirstOrDefault(e => e.Id == command.EventId);
        if (initialGateEvent is null)
            throw new NotFoundException($"Gate event '{command.EventId}' was not found.");

        var visitNumber = initialVisit.VisitNumber;
        var eventId = initialGateEvent.Id;
        var eventTypeString = initialGateEvent.EventType == GateEventType.GateIn ? "GATE_IN" : "GATE_OUT";

        // Record pre-existing blob keys so they are NEVER deleted on rollback
        var preExistingStorageKeys = initialGateEvent.Images
            .Select(i => i.StorageKey)
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Build list of upload work items and container work items
        var containerWorkItems = new List<ContainerWorkItem>();
        var uploadWorkItems = new List<UploadWorkItem>();
        foreach (var containerInput in command.Containers)
        {
            var normalizedNumber = NormalizeIdentifier(containerInput.ContainerNumber);
            var eventContainer = initialGateEvent.Containers.FirstOrDefault(c =>
                string.Equals(c.DetectedContainerNumber, normalizedNumber, StringComparison.OrdinalIgnoreCase) ||
                (c.RawOcrContainerNumber != null && string.Equals(c.RawOcrContainerNumber, normalizedNumber, StringComparison.OrdinalIgnoreCase)));

            if (eventContainer is null && !string.IsNullOrWhiteSpace(containerInput.Position))
            {
                var normalizedPos = containerInput.Position.Trim().ToUpperInvariant();
                eventContainer = initialGateEvent.Containers.FirstOrDefault(c =>
                    string.Equals(c.Position, normalizedPos, StringComparison.OrdinalIgnoreCase));
            }

            if (eventContainer is null)
            {
                if (initialGateEvent.Containers.Count == 1)
                {
                    eventContainer = initialGateEvent.Containers[0];
                }
                else
                {
                    throw new NotFoundException(
                        $"Container '{containerInput.ContainerNumber}' was not found in Gate event '{command.EventId}'.");
                }
            }

            containerWorkItems.Add(new ContainerWorkItem(
                eventContainer.Id,
                eventContainer.DetectedContainerNumber,
                containerInput));

            foreach (var input in containerInput.Images)
            {
                var parsedImageType = Enum.Parse<ImageType>(input.ImageType, true);
                var isOverwrite = initialGateEvent.Images.Any(i =>
                    i.GateEventContainerId == eventContainer.Id &&
                    i.ImageType == parsedImageType &&
                    string.Equals(i.CameraId, input.CameraId, StringComparison.OrdinalIgnoreCase));

                uploadWorkItems.Add(new UploadWorkItem(
                    eventContainer.Id,
                    !string.IsNullOrWhiteSpace(normalizedNumber) ? normalizedNumber : eventContainer.DetectedContainerNumber,
                    normalizedNumber,
                    parsedImageType,
                    isOverwrite,
                    input));
            }
        }

        // Clear tracking immediately so EF Core is NOT holding onto tracked entities
        // while network uploads to Azure Blob Storage take place.
        unitOfWork.ClearTracking();

        if (uploadWorkItems.Count == 0)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var cWork in containerWorkItems)
            {
                var ec = initialGateEvent.Containers.FirstOrDefault(c => c.Id == cWork.ContainerId);
                if (ec is not null)
                {
                    initialGateEvent.UpdateContainerDetails(
                        ec,
                        cWork.Input.ContainerNumber,
                        cWork.Input.ContainerNumberConfidence,
                        cWork.Input.Size);

                    initialVisit.UpdateContainerDetails(
                        cWork.OriginalContainerNumber,
                        cWork.Input.ContainerNumber,
                        cWork.Input.ContainerNumberConfidence,
                        cWork.Input.Size,
                        now);
                }
            }

            await unitOfWork.SaveChangesAsync(ct);

            return await BuildAttachResultAsync(initialGateEvent, visitNumber, 0, ctx, ct);
        }

        // 2. Parallel Blob Uploads to Azure Blob Storage
        var uploadTasks = uploadWorkItems.Select(async item =>
        {
            var upload = await imageStorage.UploadAsync(
                new ImageUploadRequest(
                    item.Input.Image,
                    ctx.ClientId,
                    ctx.SiteId,
                    visitNumber,
                    eventId,
                    item.ContainerId,
                    item.ContainerNumber,
                    eventTypeString,
                    item.Input.ImageType,
                    item.Input.CameraId,
                    item.Input.CapturedAt,
                    SourceTag: "PUT"),
                ct);

            return (Item: item, Upload: upload);
        }).ToList();

        (UploadWorkItem Item, StoredImageUpload Upload)[] uploadedItems;
        try
        {
            uploadedItems = await Task.WhenAll(uploadTasks);
        }
        catch (Exception)
        {
            // Clean up any successfully uploaded blobs if the parallel upload failed
            foreach (var task in uploadTasks)
            {
                if (task.IsCompletedSuccessfully)
                {
                    var item = task.Result.Item;
                    var key = task.Result.Upload.StorageKey;
                    if (!item.IsOverwrite && !preExistingStorageKeys.Contains(key))
                    {
                        try { await imageStorage.DeleteAsync(key, CancellationToken.None); } catch { }
                    }
                }
            }
            throw;
        }

        // Determine which uploaded keys are brand-new (not pre-existing before this request)
        var newKeysToDeleteOnFailure = uploadedItems
            .Where(u => !u.Item.IsOverwrite && !preExistingStorageKeys.Contains(u.Upload.StorageKey))
            .Select(u => u.Upload.StorageKey)
            .ToList();

        // 3. Atomic Database Merge & Save with Optimistic Concurrency Retry Loop
        try
        {
            var oldKeysToDelete = new List<string>();

            for (var attempt = 1; attempt <= MaxSaveAttempts; attempt++)
            {
                try
                {
                    unitOfWork.ClearTracking();
                    oldKeysToDelete.Clear();

                    var visit = await visits.GetVisitByEventIdAsync(ctx.ClientId, ctx.SiteId, command.EventId, ct);
                    if (visit is null)
                        throw new NotFoundException($"Gate event '{command.EventId}' was not found.");

                    var gateEvent = visit.Events.FirstOrDefault(e => e.Id == command.EventId);
                    if (gateEvent is null)
                        throw new NotFoundException($"Gate event '{command.EventId}' was not found.");

                    var now = DateTimeOffset.UtcNow;
                    foreach (var cWork in containerWorkItems)
                    {
                        var eventContainer = gateEvent.Containers.FirstOrDefault(c => c.Id == cWork.ContainerId)
                            ?? gateEvent.Containers.FirstOrDefault(c =>
                                string.Equals(c.DetectedContainerNumber, NormalizeIdentifier(cWork.Input.ContainerNumber), StringComparison.OrdinalIgnoreCase) ||
                                (c.RawOcrContainerNumber != null && string.Equals(c.RawOcrContainerNumber, NormalizeIdentifier(cWork.Input.ContainerNumber), StringComparison.OrdinalIgnoreCase)))
                            ?? (gateEvent.Containers.Count == 1 ? gateEvent.Containers[0] : null);

                        if (eventContainer is not null)
                        {
                            gateEvent.UpdateContainerDetails(
                                eventContainer,
                                cWork.Input.ContainerNumber,
                                cWork.Input.ContainerNumberConfidence,
                                cWork.Input.Size);

                            visit.UpdateContainerDetails(
                                cWork.OriginalContainerNumber,
                                cWork.Input.ContainerNumber,
                                cWork.Input.ContainerNumberConfidence,
                                cWork.Input.Size,
                                now);
                        }
                    }

                    foreach (var (item, uploaded) in uploadedItems)
                    {
                        var eventContainer = gateEvent.Containers.FirstOrDefault(c => c.Id == item.ContainerId)
                            ?? gateEvent.Containers.FirstOrDefault(c =>
                                string.Equals(c.DetectedContainerNumber, item.NormalizedContainerNumber, StringComparison.OrdinalIgnoreCase) ||
                                (c.RawOcrContainerNumber != null && string.Equals(c.RawOcrContainerNumber, item.NormalizedContainerNumber, StringComparison.OrdinalIgnoreCase)))
                            ?? (gateEvent.Containers.Count == 1 ? gateEvent.Containers[0] : null);

                        if (eventContainer is null)
                        {
                            throw new NotFoundException(
                                $"Container '{item.ContainerNumber}' was not found in Gate event '{command.EventId}'.");
                        }

                        // Overwrite check: If an image for this container already exists with the same ImageType AND CameraId, replace/overwrite it
                        var existingImage = gateEvent.Images.FirstOrDefault(i =>
                            i.GateEventContainerId == eventContainer.Id &&
                            i.ImageType == item.ParsedImageType &&
                            string.Equals(i.CameraId, item.Input.CameraId, StringComparison.OrdinalIgnoreCase));

                        if (existingImage is not null)
                        {
                            if (!string.IsNullOrWhiteSpace(existingImage.StorageKey)
                                && !string.Equals(existingImage.StorageKey, uploaded.StorageKey, StringComparison.OrdinalIgnoreCase))
                            {
                                oldKeysToDelete.Add(existingImage.StorageKey);
                            }

                            existingImage.Update(
                                item.ParsedImageType,
                                item.Input.CameraId,
                                item.Input.CapturedAt,
                                uploaded.StorageKey,
                                uploaded.ImageUrl,
                                uploaded.ContentType,
                                uploaded.SizeBytes,
                                uploaded.Width,
                                uploaded.Height,
                                uploaded.Sha256);
                        }
                        else
                        {
                            // If ImageType and CameraId are not both the same, add as a separate new image
                            gateEvent.AddImage(
                                eventContainer,
                                item.ParsedImageType,
                                item.Input.CameraId,
                                item.Input.CapturedAt,
                                uploaded.StorageKey,
                                uploaded.ImageUrl,
                                uploaded.ContentType,
                                uploaded.SizeBytes,
                                uploaded.Width,
                                uploaded.Height,
                                uploaded.Sha256);
                        }
                    }

                    await unitOfWork.SaveChangesAsync(ct);

                    // Clean up replaced old blobs now that DB has committed successfully
                    foreach (var oldKey in oldKeysToDelete)
                    {
                        try { await imageStorage.DeleteAsync(oldKey, CancellationToken.None); } catch { }
                    }

                    return await BuildAttachResultAsync(gateEvent, visit.VisitNumber, uploadedItems.Length, ctx, ct);
                }
                catch (DomainRuleException ex)
                {
                    throw new ConflictException(ex.Message, ex);
                }
                catch (PersistenceConflictException ex)
                {
                    unitOfWork.ClearTracking();

                    // If the conflict was caused by a deterministic database constraint violation,
                    // retrying will never succeed. Immediately surface the constraint error.
                    if (ex.IsDeterministic)
                    {
                        throw new ConflictException(ex.Message, ex);
                    }

                    if (attempt == MaxSaveAttempts)
                    {
                        throw new ConflictException("A concurrent Gate event update conflicted with this request. Retry the request.", ex);
                    }
                    await Task.Delay(Random.Shared.Next(40, 100), ct);
                }
            }

            throw new ConflictException("A concurrent Gate event update conflicted with this request. Retry the request.");
        }
        catch (Exception)
        {
            // Only clean up brand new blobs created in this request; never delete pre-existing blobs!
            foreach (var key in newKeysToDeleteOnFailure)
            {
                try { await imageStorage.DeleteAsync(key, CancellationToken.None); } catch { }
            }

            throw;
        }
    }

    private async Task<AttachGateEventImagesResult> BuildAttachResultAsync(
        GateEvent gateEvent,
        string visitNumber,
        int uploadedCount,
        RequestContext ctx,
        CancellationToken ct)
    {
        var taskBatch = gateEvent.EventType == GateEventType.GateIn
            ? await GateInAutoTaskHelper.ProcessGateInContainersAsync(
                serviceProvider,
                context,
                ctx.ClientId,
                ctx.SiteId,
                visitNumber,
                gateEvent.CapturedAt,
                gateEvent.SourceEventId,
                gateEvent.Containers
                    .Select(c => new GateInAutoTaskContainerInput(
                        c.DetectedContainerNumber,
                        c.DetectedContainerSize,
                        ContainerType: null,
                        Machine: null,
                        Notes: null))
                    .ToArray(),
                skipIfOpenTaskExists: true,
                ct)
            : GateInAutoTaskBatchResult.None;

        await CFS.Gate.Application.Common.Utils.GateEventNotificationHelper.SafeNotifyAsync(
            serviceProvider,
            new CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto(
                ctx.ClientId,
                ctx.SiteId,
                "GATE_EVENT_IMAGES_ATTACHED",
                visitNumber,
                gateEvent.Id,
                GatePassNumber: null,
                gateEvent.Containers.FirstOrDefault()?.DetectedContainerNumber,
                DateTimeOffset.UtcNow),
            serviceProvider?.GetService(typeof(Microsoft.Extensions.Logging.ILogger<AttachGateEventImagesHandler>)) as Microsoft.Extensions.Logging.ILogger<AttachGateEventImagesHandler>,
            CancellationToken.None);

        var imageSummaries = gateEvent.Images
            .Select(MapSummary)
            .ToList();

        return new AttachGateEventImagesResult(
            gateEvent.Id,
            visitNumber,
            uploadedCount,
            imageSummaries,
            taskBatch.IsTaskCreated,
            taskBatch.TaskCreationError,
            taskBatch.TaskStatuses);
    }

    private static ImageSummaryDto MapSummary(GateEventImage i) =>
        new(i.Id,
            i.ImageType.ToString().ToUpperInvariant(),
            i.CameraId,
            i.CapturedAt,
            i.ImageUrl,
            i.SizeBytes,
            i.Width,
            i.Height);

    private static string NormalizeIdentifier(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private sealed record UploadWorkItem(
        Guid ContainerId,
        string ContainerNumber,
        string NormalizedContainerNumber,
        ImageType ParsedImageType,
        bool IsOverwrite,
        ImageInput Input);

    private sealed record ContainerWorkItem(
        Guid ContainerId,
        string OriginalContainerNumber,
        ContainerImagesInput Input);
}
