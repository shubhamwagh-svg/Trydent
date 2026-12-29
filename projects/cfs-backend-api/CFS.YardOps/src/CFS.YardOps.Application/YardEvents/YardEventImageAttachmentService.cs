using System.Text.Json;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CFS.YardOps.Application.YardEvents;

/// <summary>
/// Uploads images concurrently to blob storage and applies the PUT upsert/attachment logic
/// against an already-committed yard event without holding database locks during uploads.
/// </summary>
public sealed class YardEventImageAttachmentService(
    IYardOpsDbContext db,
    IImageStorage imageStorage,
    ITaskEventNotifier? taskNotifier = null,
    ILogger<YardEventImageAttachmentService>? logger = null) : IYardEventImageAttachmentService
{
    public async Task AttachImagesAsync(YardEventImageUploadWorkItem item, CancellationToken ct = default)
    {
        if (item.Images is null || item.Images.Count == 0)
        {
            return;
        }

        var ev = await db.YardEvents
            .Include(x => x.Images)
            .FirstOrDefaultAsync(x => x.Id == item.EventId
                                   && x.ClientId == item.ClientId
                                   && x.SiteId == item.SiteId, ct);

        if (ev is null)
        {
            logger?.LogWarning("Skipping deferred image upload: yard event {EventId} was not found.", item.EventId);
            return;
        }

        var uploadedImages = await YardEventImageUploadHelper.UploadImagesAsync(
            imageStorage,
            item.Images,
            item.ClientId,
            item.SiteId,
            ev.VisitId,
            ev.Id,
            ev.ContainerNumber,
            ct);

        var uploadedKeys = uploadedImages.Select(x => x.Stored.StorageKey).ToList();
        List<string> replacedKeys;

        var efDb = db as DbContext;
        var canUseTx = efDb is not null &&
                       efDb.Database.ProviderName is not null &&
                       !efDb.Database.ProviderName.Contains("InMemory", StringComparison.OrdinalIgnoreCase) &&
                       efDb.Database.CurrentTransaction is null;

        await using (var tx = canUseTx ? await efDb!.Database.BeginTransactionAsync(ct) : null)
        {
            try
            {
                replacedKeys = YardEventImageUploadHelper.ApplyUploadedImages(db, ev, uploadedImages);
                ev.UpdatedByUserId = item.ActorUserId ?? ev.UpdatedByUserId;
                ev.UpdatedBy = YardEventMetadataHelper.NormalizeOptional(item.ActorName) ?? ev.UpdatedBy ?? ev.CreatedBy;
                ev.UpdatedAt = DateTimeOffset.UtcNow;

                if (string.IsNullOrWhiteSpace(ev.MachineId) && !string.IsNullOrWhiteSpace(item.MachineId))
                {
                    ev.MachineId = item.MachineId;
                }

                db.OutboxMessages.Add(new OutboxMessage
                {
                    Type = "YardEventImagesAttached",
                    Payload = JsonSerializer.Serialize(new
                    {
                        eventType = "YardEventImagesAttached",
                        eventId = ev.Id,
                        sourceEventId = ev.SourceEventId,
                        clientId = ev.ClientId,
                        siteId = ev.SiteId,
                        taskId = ev.TaskId,
                        machineId = ev.MachineId,
                        imageCount = ev.Images.Count,
                        updatedAt = ev.UpdatedAt
                    }),
                    OccurredAt = DateTimeOffset.UtcNow
                });

                await db.SaveChangesAsync(ct);
                if (tx is not null)
                {
                    await tx.CommitAsync(ct);
                }
            }
            catch
            {
                if (tx is not null)
                {
                    try
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                    }
                    catch
                    {
                        // Best-effort rollback only.
                    }
                }

                await YardEventImageUploadHelper.DeleteStorageKeysBestEffortAsync(imageStorage, uploadedKeys);
                throw;
            }
        }

        if (replacedKeys.Count > 0)
        {
            var keysStillInUse = ev.Images
                .Select(img => img.StorageKey)
                .ToHashSet(StringComparer.Ordinal);
            var obsoleteKeys = replacedKeys
                .Where(k => !keysStillInUse.Contains(k))
                .Distinct(StringComparer.Ordinal);
            await YardEventImageUploadHelper.DeleteStorageKeysBestEffortAsync(imageStorage, obsoleteKeys);
        }

        if (taskNotifier is not null)
        {
            YardOpsSiteReadCache.InvalidateSite(ev.ClientId, ev.SiteId);
            try
            {
                await taskNotifier.NotifyYardEventCreatedAsync(
                    new YardEventCreatedNotificationDto(
                        ev.Id,
                        ev.ClientId,
                        ev.SiteId,
                        ev.ContainerNumber,
                        ev.EventStatus.ToString().ToUpperInvariant(),
                        ev.ParkingSpotName ?? "UNKNOWN",
                        ev.EventTimestamp,
                        DateTimeOffset.UtcNow),
                    ct);
            }
            catch (Exception notifyEx)
            {
                logger?.LogWarning(notifyEx, "Images attached for yard event {YardEventId}, but live UI notification failed.", ev.Id);
            }
        }
    }
}
