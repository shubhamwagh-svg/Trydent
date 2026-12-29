using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;

namespace CFS.YardOps.Application.YardEvents;

public sealed class UpdateYardEventHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor requestContext,
    IImageStorage imageStorage,
    IConfiguration? configuration = null,
    ILogger<UpdateYardEventHandler>? logger = null,
    ITaskEventNotifier? taskNotifier = null,
    ITaskYardEventSyncService? syncService = null,
    IContainerSizeResolver? sizeResolver = null,
    IGateOutStatusReader? gateOutReader = null) : IRequestHandler<UpdateYardEventCommand, YardEventResult>
{
    public async Task<YardEventResult> Handle(UpdateYardEventCommand request, CancellationToken ct)
    {
        var isTestingMode = configuration?.GetValue<bool>("YardEvents:HardwareTestingMode") ?? false;
        if (isTestingMode)
        {
            logger?.LogInformation("[HARDWARE TEST] Received UpdateYardEventCommand for Event ID {Id}, Device {DeviceId}, Container {ContainerNumber}",
                request.Id, request.DeviceId, request.Container?.ContainerNumber);
        }

        var ctx = requestContext.GetRequiredContext();
        YardEvent? ev = null;

        var explicitTaskId = YardEventMetadataHelper.NormalizeOptional(request.TaskId)?.ToUpperInvariant();

        if (request.Id.HasValue && request.Id.Value != Guid.Empty)
        {
            ev = await db.YardEvents
                .Include(x => x.Images)
                .FirstOrDefaultAsync(x => x.Id == request.Id.Value && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct);
        }
        else if (!string.IsNullOrWhiteSpace(request.SourceEventId))
        {
            var normalizedSourceId = request.SourceEventId.Trim();
            ev = await db.YardEvents
                .Include(x => x.Images)
                .FirstOrDefaultAsync(x => x.SourceEventId == normalizedSourceId && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct);
        }
        else if (explicitTaskId is not null)
        {
            var taskEventsQuery = db.YardEvents
                .Include(x => x.Images)
                .Where(x => x.ClientId == ctx.ClientId
                         && x.SiteId == ctx.SiteId
                         && x.TaskId != null
                         && x.TaskId.ToUpper() == explicitTaskId);

            if (request.Event is not null && !string.IsNullOrWhiteSpace(request.Event.EventStatus))
            {
                var targetStatus = ParseStatus(request.Event.EventStatus);
                taskEventsQuery = taskEventsQuery.Where(x => x.EventStatus == targetStatus);
            }

            ev = await taskEventsQuery
                .OrderByDescending(x => x.EventStatus == YardEventStatus.Drop ? 1 : 0)
                .ThenByDescending(x => x.EventTimestamp)
                .ThenByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(ct);
        }
        else if (!string.IsNullOrWhiteSpace(request.DeviceId) &&
                 !string.IsNullOrWhiteSpace(request.VisitId) &&
                 request.Event is not null && !string.IsNullOrWhiteSpace(request.Event.EventStatus) &&
                 request.Container is not null && !string.IsNullOrWhiteSpace(request.Container.ContainerNumber))
        {
            var raw = $"{request.DeviceId}|{request.VisitId}|{request.Event.EventStatus}|{request.Event.EventTimestamp:O}|{request.Container.ContainerNumber}".ToUpperInvariant();
            var computedSourceId = "AUTO-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

            ev = await db.YardEvents
                .Include(x => x.Images)
                .FirstOrDefaultAsync(x => x.SourceEventId == computedSourceId && x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId, ct);
        }

        if (ev is null)
        {
            throw new NotFoundException("Yard event not found.");
        }

        if (explicitTaskId is not null && !string.Equals(ev.TaskId, explicitTaskId, StringComparison.OrdinalIgnoreCase))
        {
            var explicitTask = await db.Tasks
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && !x.IsDeleted && x.Id.ToUpper() == explicitTaskId, ct)
                ?? throw new NotFoundException($"Task '{explicitTaskId}' was not found.");

            ev.TaskId = explicitTask.Id;
        }

        var (resolvedMachineId, assignedOperator) = await YardEventMetadataHelper.ResolveMachineInfoAsync(
            db,
            ctx.ClientId,
            ctx.SiteId,
            request.MachineId,
            !string.IsNullOrWhiteSpace(request.DeviceId) ? request.DeviceId : ev.DeviceId,
            ct);
        var actorUserId = YardEventMetadataHelper.ResolveUserId(ctx);
        var actorName = YardEventMetadataHelper.ResolveActorName(ctx, assignedOperator);

        var targetVisitId = !string.IsNullOrWhiteSpace(request.VisitId) ? request.VisitId.Trim() : ev.VisitId;
        var targetContainer = request.Container is not null && !string.IsNullOrWhiteSpace(request.Container.ContainerNumber)
            ? request.Container.ContainerNumber.Trim().ToUpperInvariant()
            : ev.ContainerNumber;
        var targetTimestamp = request.Event is not null && request.Event.EventTimestamp != default
            ? request.Event.EventTimestamp
            : ev.EventTimestamp;
        var shouldCheckGateOut = gateOutReader is not null &&
            (!string.IsNullOrWhiteSpace(request.VisitId) ||
             !string.IsNullOrWhiteSpace(request.Container?.ContainerNumber) ||
             (request.Event is not null && request.Event.EventTimestamp != default));

        // Execute external blob uploads + cross-DB gate-out check concurrently before starting the DB transaction.
        var uploadTask = YardEventImageUploadHelper.UploadImagesAsync(
            imageStorage,
            request.Images,
            ctx.ClientId,
            ctx.SiteId,
            targetVisitId,
            ev.Id,
            targetContainer,
            ct);
        var gateOutTask = shouldCheckGateOut
            ? YardEventGateOutHelper.ResolveSingleEventGateOutAsync(
                gateOutReader,
                ctx.ClientId,
                ctx.SiteId,
                targetContainer,
                targetVisitId,
                targetTimestamp,
                ev.CreatedAt,
                ct)
            : Task.FromResult(ev.IsGateOut);

        IReadOnlyList<UploadedYardEventImage> uploadedImages;
        bool resolvedGateOut;
        try
        {
            await Task.WhenAll(uploadTask, gateOutTask);
            uploadedImages = uploadTask.Result;
            resolvedGateOut = gateOutTask.Result;
        }
        catch
        {
            if (uploadTask.IsCompletedSuccessfully)
            {
                await YardEventImageUploadHelper.DeleteStorageKeysBestEffortAsync(
                    imageStorage,
                    uploadTask.Result.Select(x => x.Stored.StorageKey));
            }
            throw;
        }

        var uploadedKeys = uploadedImages.Select(x => x.Stored.StorageKey).ToList();
        var replacedStorageKeys = new List<string>();

        var efDb = db as DbContext;
        var canUseTx = efDb is not null &&
                       efDb.Database.ProviderName is not null &&
                       !efDb.Database.ProviderName.Contains("InMemory", StringComparison.OrdinalIgnoreCase) &&
                       efDb.Database.CurrentTransaction is null;
        await using var tx = canUseTx
            ? await efDb!.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            ev.MachineId = resolvedMachineId ?? ev.MachineId ?? YardEventMetadataHelper.NormalizeOptional(ev.DeviceId);
            ev.UpdatedByUserId = actorUserId ?? ev.UpdatedByUserId;
            ev.UpdatedBy = actorName ?? ev.UpdatedBy ?? ev.CreatedBy;
            ev.UpdatedAt = DateTimeOffset.UtcNow;

            if (!string.IsNullOrWhiteSpace(request.VisitId))
            {
                ev.VisitId = request.VisitId.Trim();
            }

            if (!string.IsNullOrWhiteSpace(request.EventType))
            {
                ev.EventType = request.EventType.Trim();
            }

            if (!string.IsNullOrWhiteSpace(request.DeviceId))
            {
                ev.DeviceId = request.DeviceId.Trim();
            }

            if (request.CapturedAt.HasValue)
            {
                ev.CapturedAt = request.CapturedAt.Value;
            }

            ContainerPlacement? placement = null;
            if (ev.PlacementId.HasValue)
            {
                placement = await db.ContainerPlacements
                    .Include(x => x.Cells)
                    .FirstOrDefaultAsync(x => x.Id == ev.PlacementId.Value, ct);
            }

            if (request.Container is not null)
            {
                if (!string.IsNullOrWhiteSpace(request.Container.ContainerNumber))
                {
                    var newContainer = request.Container.ContainerNumber.Trim().ToUpperInvariant();
                    if (!string.Equals(ev.ContainerNumber, newContainer, StringComparison.OrdinalIgnoreCase))
                    {
                        if (placement is not null && placement.RemovedAt is null)
                        {
                            var conflictPlacement = await db.ContainerPlacements
                                .Include(x => x.Cells)
                                .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId &&
                                                          x.SiteId == ctx.SiteId &&
                                                          x.ContainerNumber == newContainer &&
                                                          x.RemovedAt == null &&
                                                          x.Id != placement.Id, ct);
                            if (conflictPlacement is not null)
                            {
                                if (isTestingMode || string.Equals(newContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
                                {
                                    logger?.LogWarning("[HARDWARE TEST] Container {Container} already has an active placement. Closing prior placement and releasing cells.", newContainer);
                                    conflictPlacement.RemovedAt = ev.EventTimestamp;
                                    conflictPlacement.RemovedByEventId = ev.SourceEventId;
                                    foreach (var cell in conflictPlacement.Cells.Where(x => x.ReleasedAt == null))
                                    {
                                        cell.ReleasedAt = ev.EventTimestamp;
                                    }
                                    await db.SaveChangesAsync(ct);
                                }
                                else
                                {
                                    throw new ConflictException($"Container {newContainer} already has an active placement.");
                                }
                            }

                            placement.ContainerNumber = newContainer;
                        }

                        ev.ContainerNumber = newContainer;
                    }
                }

            if (request.Container.ContainerNumberConfidence > 0)
            {
                ev.ContainerConfidence = request.Container.ContainerNumberConfidence;
            }

            var effectiveSizeResolver = sizeResolver ?? new ContainerSizeResolver(db);
            var resolvedSizeInfo = await effectiveSizeResolver.ResolveForYardEventAsync(
                ctx.ClientId, ctx.SiteId, ev.ContainerNumber, request.Container.Size, placement?.Id, ct);

            if (resolvedSizeInfo.Source is not ("EVENT_PAYLOAD" or "DEFAULT"))
            {
                ev.ContainerSize = resolvedSizeInfo.Size;
                if (placement is not null)
                {
                    placement.Size = resolvedSizeInfo.Size;
                }

                if (resolvedSizeInfo.OverrodePayloadSize)
                {
                    logger?.LogInformation(
                        "Resolved authoritative container size {ResolvedSize} from {Source} for updated yard event container {Container} (ignored payload size '{ReportedSize}').",
                        resolvedSizeInfo.Size == ContainerSize.Ft40 ? "40FT" : "20FT",
                        resolvedSizeInfo.Source,
                        ev.ContainerNumber,
                        request.Container.Size);
                }
            }
            else if (!string.IsNullOrWhiteSpace(request.Container.Size))
            {
                var newSize = ParseSize(request.Container.Size);
                ev.ContainerSize = newSize;
                if (placement is not null)
                {
                    placement.Size = newSize;
                }
            }
        }

        if (request.Event is not null)
        {
            if (!string.IsNullOrWhiteSpace(request.Event.EventStatus))
            {
                ev.EventStatus = ParseStatus(request.Event.EventStatus);
            }

            if (request.Event.EventTimestamp != default)
            {
                ev.EventTimestamp = request.Event.EventTimestamp;
                if (placement is not null)
                {
                    if (ev.EventStatus == YardEventStatus.Drop)
                    {
                        placement.PlacedAt = request.Event.EventTimestamp;
                    }
                    else if (ev.EventStatus == YardEventStatus.Pick)
                    {
                        placement.RemovedAt = request.Event.EventTimestamp;
                    }
                }
            }
        }

        if (request.Gps is not null)
        {
            if (request.Gps.Latitude != 0 || request.Gps.Longitude != 0)
            {
                var point = new Point(request.Gps.Longitude, request.Gps.Latitude) { SRID = 4326 };
                ev.GpsPoint = point;

                var maxSnapDistanceMeters = ParkingSpotResolver.GetMaxSnapDistanceMeters(configuration);
                var parsedTier = ParkingTierRules.ParseTier(request.Tier ?? ev.Tier);
                var effectiveTier = parsedTier > 0 ? parsedTier : ParkingTierRules.GroundLevel;
                var spotResolution = await ParkingSpotResolver.ResolveAsync(
                    db,
                    ctx.ClientId,
                    ctx.SiteId,
                    point,
                    ev.EventStatus == YardEventStatus.Drop ? ev.ContainerSize : null,
                    ev.EventStatus == YardEventStatus.Drop ? effectiveTier : null,
                    maxSnapDistanceMeters,
                    logger,
                    ct);

                if (spotResolution is not null)
                {
                    ev.ParkingSpotId = spotResolution.Spot.Id;
                    ev.ParkingSpotName = spotResolution.Spot.Name;
                }
                else
                {
                    ev.ParkingSpotId = null;
                    ev.ParkingSpotName = "UNKNOWN";

                    if (placement is not null && ev.EventStatus == YardEventStatus.Drop && placement.RemovedAt is null)
                    {
                        foreach (var cell in placement.Cells.Where(x => x.ReleasedAt == null))
                        {
                            cell.ReleasedAt = ev.EventTimestamp;
                        }
                        placement.ParkingSpotId = Guid.Empty;
                        placement.ParkingSpotName = "UNKNOWN";
                        placement.ParkingLocation = "UNKNOWN";
                        placement.Bay = "UNKNOWN";
                        placement.RowCode = "UNKNOWN";
                        placement.LogicalStackNumber = 0;
                        placement.Position = "UNKNOWN";
                    }
                }

                if (placement is not null && ev.EventStatus == YardEventStatus.Drop)
                {
                    placement.PlacementPoint = point;
                }
            }

            if (request.Gps.Altitude.HasValue)
            {
                ev.Altitude = request.Gps.Altitude;
            }

            if (request.Gps.AccuracyMeters.HasValue)
            {
                ev.AccuracyMeters = request.Gps.AccuracyMeters;
            }

            if (!string.IsNullOrWhiteSpace(request.Gps.FixType))
            {
                ev.FixType = request.Gps.FixType;
            }

            if (request.Gps.Satellites.HasValue)
            {
                ev.Satellites = request.Gps.Satellites;
            }

            if (request.Gps.Hdop.HasValue)
            {
                ev.Hdop = request.Gps.Hdop;
            }

            if (request.Gps.Timestamp.HasValue)
            {
                ev.GpsTimestamp = request.Gps.Timestamp;
            }
        }

        if (request.Sensors is { Count: > 0 })
        {
            ev.SensorsJson = JsonSerializer.Serialize(request.Sensors);
            var primary = request.Sensors.FirstOrDefault(s => s.DropDetected.HasValue || s.PickupDetected.HasValue || s.DistanceMm.HasValue)
                ?? request.Sensors.FirstOrDefault();

            if (primary is not null)
            {
                if (primary.SensorType is not null) ev.SensorType = primary.SensorType;
                if (primary.SensorId is not null) ev.SensorId = primary.SensorId;
                if (primary.DistanceMm.HasValue) ev.DistanceMm = primary.DistanceMm;
                if (primary.PickupDetected.HasValue) ev.PickupDetected = primary.PickupDetected;
                if (primary.DropDetected.HasValue) ev.DropDetected = primary.DropDetected;
                if (primary.Timestamp.HasValue) ev.SensorTimestamp = primary.Timestamp;
            }
        }
        else if (request.Sensor is not null)
        {
            if (request.Sensor.SensorType is not null)
            {
                ev.SensorType = request.Sensor.SensorType;
            }

            if (request.Sensor.SensorId is not null)
            {
                ev.SensorId = request.Sensor.SensorId;
            }

            if (request.Sensor.DistanceMm.HasValue)
            {
                ev.DistanceMm = request.Sensor.DistanceMm;
            }

            if (request.Sensor.PickupDetected.HasValue)
            {
                ev.PickupDetected = request.Sensor.PickupDetected;
            }

            if (request.Sensor.DropDetected.HasValue)
            {
                ev.DropDetected = request.Sensor.DropDetected;
            }

            if (request.Sensor.Timestamp.HasValue)
            {
                ev.SensorTimestamp = request.Sensor.Timestamp;
            }

            ev.SensorsJson = JsonSerializer.Serialize(new[] { request.Sensor });
        }

        if (!string.IsNullOrWhiteSpace(request.Tier))
        {
            var trimmedTier = request.Tier.Trim();
            ev.Tier = string.Equals(trimmedTier, ParkingTierRules.GroundCode, StringComparison.OrdinalIgnoreCase)
                ? ParkingTierRules.GroundCode
                : trimmedTier;
            var newTier = ParkingTierRules.ParseTier(request.Tier);
            if (!ParkingTierRules.IsValidTierLevel(newTier))
            {
                if (isTestingMode)
                {
                    if (newTier <= 0) newTier = ParkingTierRules.GroundLevel;
                }
                else
                {
                    throw new BadRequestException("Tier must be 'G', '1', '2', or '3'.");
                }
            }

            if (placement is not null && placement.RemovedAt is null)
            {
                if (placement.ParkingSpotId == Guid.Empty)
                {
                    placement.Tier = newTier;
                    placement.ParkingLocation = "UNKNOWN";
                    ev.ParkingSpotName = "UNKNOWN";
                }
                else
                {
                    var activeCells = placement.Cells.Where(x => x.ReleasedAt == null).ToList();
                    var spotIds = activeCells.Select(x => x.ParkingSpotId).Distinct().ToList();

                    var conflictingCells = await db.PlacementCells
                        .Where(x => spotIds.Contains(x.ParkingSpotId) &&
                                    x.Tier == newTier &&
                                    x.ReleasedAt == null &&
                                    x.PlacementId != placement.Id)
                        .ToListAsync(ct);

                    if (conflictingCells.Count > 0)
                    {
                        var conflictingPlacementIds = conflictingCells
                            .Select(x => x.PlacementId)
                            .Distinct()
                            .ToList();

                        var conflictingPlacements = await db.ContainerPlacements
                            .Include(x => x.Cells)
                            .Where(x => conflictingPlacementIds.Contains(x.Id))
                            .ToListAsync(ct);

                        foreach (var cp in conflictingPlacements)
                        {
                            cp.RemovedAt = ev.EventTimestamp;
                            cp.RemovedByEventId = ev.SourceEventId;
                            foreach (var cell in cp.Cells.Where(x => x.ReleasedAt == null))
                            {
                                cell.ReleasedAt = ev.EventTimestamp;
                            }
                        }

                        foreach (var cell in conflictingCells.Where(x => x.ReleasedAt == null))
                        {
                            cell.ReleasedAt = ev.EventTimestamp;
                        }

                        await db.SaveChangesAsync(ct);
                    }

                    placement.Tier = newTier;
                    placement.ParkingLocation = ParkingLocationName.Create(placement.Bay, placement.LogicalStackNumber, placement.RowCode, newTier);

                    foreach (var cell in activeCells)
                    {
                        cell.Tier = newTier;
                    }

                    ev.ParkingSpotName = placement.ParkingLocation;
                }
            }
        }

        replacedStorageKeys.AddRange(YardEventImageUploadHelper.ApplyUploadedImages(db, ev, uploadedImages));

        if (shouldCheckGateOut)
        {
            ev.IsGateOut = resolvedGateOut;
        }

        var effectiveSyncService = syncService ?? new TaskYardEventSyncService(db);
        var gpsUpdated = request.Gps is not null && (request.Gps.Latitude != 0 || request.Gps.Longitude != 0);
        var resolvedDropLocation = (!string.IsNullOrWhiteSpace(request.Tier)
            ? placement?.ParkingLocation
            : (gpsUpdated ? ev.ParkingSpotName : placement?.ParkingLocation))
            ?? ev.ParkingSpotName
            ?? "UNKNOWN";

        if (gpsUpdated && string.IsNullOrWhiteSpace(request.Tier) &&
            !string.Equals(resolvedDropLocation, "UNKNOWN", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(ev.Tier) &&
            resolvedDropLocation.Split('-').Length == 3)
        {
            resolvedDropLocation = $"{resolvedDropLocation}-{ev.Tier.Trim().ToUpperInvariant()}";
        }

        IReadOnlyList<TaskStatusNotificationDto> pendingNotifications = [];
        if (ev.EventStatus == YardEventStatus.Drop)
        {
            pendingNotifications = await effectiveSyncService.SyncOnDropEventAsync(ev, resolvedDropLocation, ct);
        }
        else if (ev.EventStatus == YardEventStatus.Pick)
        {
            pendingNotifications = await effectiveSyncService.SyncOnPickEventAsync(ev, ct);
        }

        var payload = JsonSerializer.Serialize(new
        {
            eventType = "YardEventUpdated",
            eventId = ev.Id,
            sourceEventId = ev.SourceEventId,
            clientId = ctx.ClientId,
            siteId = ctx.SiteId,
            visitId = ev.VisitId,
            containerNumber = ev.ContainerNumber,
            containerSize = ev.ContainerSize == ContainerSize.Ft20 ? "20FT" : "40FT",
            parkingSpot = placement?.ParkingLocation ?? ev.ParkingSpotName,
            parkingLocation = placement?.ParkingLocation ?? ev.ParkingSpotName,
            bay = placement?.Bay,
            logicalStack = placement?.LogicalStackNumber,
            row = placement?.RowCode,
            tier = ev.Tier ?? (placement is not null ? ParkingTierRules.FormatTier(placement.Tier) : null),
            tierLevel = placement?.Tier,
            position = placement?.Position,
            latitude = ev.GpsPoint?.Y ?? 0,
            longitude = ev.GpsPoint?.X ?? 0,
            timestamp = ev.EventTimestamp,
            updatedAt = DateTimeOffset.UtcNow,
            machineId = ev.MachineId,
            updatedBy = ev.UpdatedBy,
            completedBy = ev.CompletedBy,
            taskId = ev.TaskId
        });

        db.OutboxMessages.Add(new OutboxMessage
        {
            Type = "YardEventUpdated",
            Payload = payload,
            OccurredAt = DateTimeOffset.UtcNow
        });

        try
        {
            await db.SaveChangesAsync(ct);
            if (tx is not null)
            {
                await tx.CommitAsync(ct);
            }
        }
        catch (DbUpdateException ex)
        {
            throw new ConflictException($"Concurrent yard operation conflicted with this update. Retry safely. {ex.InnerException?.Message ?? ex.Message}");
        }

        if (replacedStorageKeys.Count > 0)
        {
            var keysStillInUse = ev.Images
                .Select(img => img.StorageKey)
                .ToHashSet(StringComparer.Ordinal);
            var keysToDelete = replacedStorageKeys
                .Where(k => !keysStillInUse.Contains(k))
                .Distinct(StringComparer.Ordinal);
            await YardEventImageUploadHelper.DeleteStorageKeysBestEffortAsync(imageStorage, keysToDelete);
        }

        foreach (var notification in pendingNotifications)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(taskNotifier, notification, logger, ct);
        }

        YardOpsSiteReadCache.InvalidateSite(ev.ClientId, ev.SiteId);

        if (taskNotifier is not null && (placement is not null || ev.EventStatus == YardEventStatus.Drop || ev.EventStatus == YardEventStatus.Pick))
        {
            try
            {
                await taskNotifier.NotifyYardEventCreatedAsync(
                    new YardEventCreatedNotificationDto(
                        ev.Id,
                        ev.ClientId,
                        ev.SiteId,
                        ev.ContainerNumber,
                        ev.EventStatus.ToString().ToUpperInvariant(),
                        placement?.ParkingLocation ?? ev.ParkingSpotName ?? "UNKNOWN",
                        ev.EventTimestamp,
                        DateTimeOffset.UtcNow),
                    ct);
            }
            catch (Exception notifyEx)
            {
                logger?.LogWarning(notifyEx, "Yard event {YardEventId} updated; live push to clients failed.", ev.Id);
            }
        }

        return new YardEventResult(
            ev.Id,
            ev.SourceEventId,
            ev.ContainerNumber,
            ev.EventStatus.ToString().ToUpperInvariant(),
            placement?.ParkingLocation ?? ev.ParkingSpotName,
            ev.Tier ?? (placement is not null ? ParkingTierRules.FormatTier(placement.Tier) : null),
            placement?.Position,
            "Updated",
            DateTimeOffset.UtcNow,
            ev.MachineId,
            ev.CreatedByUserId,
            ev.CreatedBy,
            ev.UpdatedByUserId,
            ev.UpdatedBy,
            ev.CompletedBy,
            ev.TaskId);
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
                    // Best effort rollback only.
                }
            }

            await YardEventImageUploadHelper.DeleteStorageKeysBestEffortAsync(imageStorage, uploadedKeys);

            throw;
        }
    }

    private static YardEventStatus ParseStatus(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return YardEventStatus.Drop;
        if (v.Contains("PICK", StringComparison.OrdinalIgnoreCase)) return YardEventStatus.Pick;
        if (v.Contains("DROP", StringComparison.OrdinalIgnoreCase)) return YardEventStatus.Drop;
        throw new BadRequestException("eventStatus must be PICK or DROP.");
    }

    private static ContainerSize ParseSize(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return ContainerSize.Ft20;
        if (ContainerSizeResolver.TryParseSize(v, out var parsed)) return parsed;
        throw new BadRequestException("Container size must be 20FT or 40FT.");
    }
}
