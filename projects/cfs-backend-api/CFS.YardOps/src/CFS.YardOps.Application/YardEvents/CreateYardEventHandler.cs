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

public sealed class CreateYardEventHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor requestContext,
    IImageStorage imageStorage,
    IConfiguration? configuration = null,
    ILogger<CreateYardEventHandler>? logger = null,
    ITaskEventNotifier? taskNotifier = null,
    ITaskYardEventSyncService? syncService = null,
    IContainerSizeResolver? sizeResolver = null,
    IGateOutStatusReader? gateOutReader = null,
    IGateInventoryHoldReader? gateHoldReader = null,
    IYardEventImageQueue? imageQueue = null,
    IGateHighRiskClient? gateHighRiskClient = null) : IRequestHandler<CreateYardEventCommand, YardEventResult>
{
    public async Task<YardEventResult> Handle(CreateYardEventCommand request, CancellationToken ct)
    {
        var isTestingMode = configuration?.GetValue<bool>("YardEvents:HardwareTestingMode") ?? false;
        if (isTestingMode)
        {
            logger?.LogInformation("[HARDWARE TEST] Received CreateYardEventCommand: DeviceId={DeviceId}, VisitId={VisitId}, EventType={EventType}, Status={Status}, Container={Container}, Lat={Lat}, Lng={Lng}, Tier={Tier}",
                request.DeviceId, request.VisitId, request.EventType, request.Event?.EventStatus, request.Container?.ContainerNumber, request.Gps?.Latitude, request.Gps?.Longitude, request.Tier);
        }

        var ctx = requestContext.GetRequiredContext();
        var explicitTaskId = YardEventMetadataHelper.NormalizeOptional(request.TaskId)?.ToUpperInvariant();
        YardTask? explicitTask = null;
        if (explicitTaskId is not null)
        {
            explicitTask = await db.Tasks
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && !x.IsDeleted && x.Id.ToUpper() == explicitTaskId, ct)
                ?? throw new NotFoundException($"Task '{explicitTaskId}' was not found.");
        }

        var hasEventStatus = !string.IsNullOrWhiteSpace(request.Event?.EventStatus);
        var hasCreateTelemetry = !string.IsNullOrWhiteSpace(request.VisitId) &&
                                 !string.IsNullOrWhiteSpace(request.DeviceId) &&
                                 hasEventStatus &&
                                 !string.IsNullOrWhiteSpace(request.Container?.ContainerNumber);

        var sourceId = !string.IsNullOrWhiteSpace(request.SourceEventId)
            ? request.SourceEventId.Trim()
            : (hasCreateTelemetry ? BuildSourceId(request) : string.Empty);

        YardEvent? existing = null;
        if (request.Id.HasValue && request.Id.Value != Guid.Empty)
        {
            existing = await db.YardEvents
                .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && x.Id == request.Id.Value, ct);
        }
        else if (!string.IsNullOrWhiteSpace(sourceId))
        {
            existing = await db.YardEvents
                .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && x.SourceEventId == sourceId, ct);
        }

        if (existing is null && explicitTask is not null)
        {
            var byTaskQuery = db.YardEvents
                .Where(x => x.ClientId == ctx.ClientId
                         && x.SiteId == ctx.SiteId
                         && x.TaskId != null
                         && x.TaskId.ToUpper() == explicitTask.Id.ToUpper());

            if (hasEventStatus)
            {
                var requestedStatus = ParseStatus(request.Event!.EventStatus);
                byTaskQuery = byTaskQuery.Where(x => x.EventStatus == requestedStatus);
            }

            existing = await byTaskQuery
                .OrderByDescending(x => x.EventStatus == YardEventStatus.Drop ? 1 : 0)
                .ThenByDescending(x => x.EventTimestamp)
                .ThenByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (existing is null && !hasCreateTelemetry && !string.IsNullOrWhiteSpace(explicitTask.ContainerNo))
            {
                var taskContainer = Normalize(explicitTask.ContainerNo);
                var minTime = explicitTask.CreatedAt.AddMinutes(-5);
                var byContainerQuery = db.YardEvents
                    .Where(x => x.ClientId == ctx.ClientId
                             && x.SiteId == ctx.SiteId
                             && x.TaskId == null
                             && x.EventTimestamp >= minTime
                             && x.ContainerNumber != null
                             && x.ContainerNumber.ToUpper() == taskContainer);

                if (hasEventStatus)
                {
                    var requestedStatus = ParseStatus(request.Event!.EventStatus);
                    byContainerQuery = byContainerQuery.Where(x => x.EventStatus == requestedStatus);
                }

                existing = await byContainerQuery
                    .OrderByDescending(x => x.EventStatus == YardEventStatus.Drop ? 1 : 0)
                    .ThenByDescending(x => x.EventTimestamp)
                    .ThenByDescending(x => x.CreatedAt)
                    .FirstOrDefaultAsync(ct);

                if (existing is null)
                {
                    var matchVisitId = YardEventMetadataHelper.NormalizeOptional(request.VisitId);
                    var matchMachineId = YardEventMetadataHelper.NormalizeOptional(request.MachineId)
                        ?? YardEventMetadataHelper.NormalizeOptional(explicitTask.EquipmentId);

                    if (matchVisitId is not null || matchMachineId is not null)
                    {
                        var unknownQuery = db.YardEvents
                            .Where(x => x.ClientId == ctx.ClientId
                                     && x.SiteId == ctx.SiteId
                                     && x.TaskId == null
                                     && x.EventTimestamp >= minTime
                                     && (x.ContainerNumber == null || x.ContainerNumber.ToUpper() == "UNKNOWN"));

                        if (hasEventStatus)
                        {
                            var requestedStatus = ParseStatus(request.Event!.EventStatus);
                            unknownQuery = unknownQuery.Where(x => x.EventStatus == requestedStatus);
                        }

                        if (matchVisitId is not null)
                        {
                            unknownQuery = unknownQuery.Where(x => x.VisitId == matchVisitId);
                        }
                        else if (matchMachineId is not null)
                        {
                            var upperMachine = matchMachineId.ToUpperInvariant();
                            unknownQuery = unknownQuery.Where(x =>
                                (x.MachineId != null && x.MachineId.ToUpper() == upperMachine) ||
                                x.DeviceId.ToUpper() == upperMachine);
                        }

                        existing = await unknownQuery
                            .OrderByDescending(x => x.EventStatus == YardEventStatus.Pick ? 1 : 0)
                            .ThenByDescending(x => x.EventTimestamp)
                            .ThenByDescending(x => x.CreatedAt)
                            .FirstOrDefaultAsync(ct);
                    }
                }
            }
        }

        if (existing != null)
        {
            var (resolvedExistingMachine, assignedOpExisting) = await YardEventMetadataHelper.ResolveMachineInfoAsync(
                db,
                ctx.ClientId,
                ctx.SiteId,
                request.MachineId,
                !string.IsNullOrWhiteSpace(request.DeviceId) ? request.DeviceId : existing.DeviceId,
                ct);
            var existingActorUserId = YardEventMetadataHelper.ResolveUserId(ctx);
            var existingActorName = YardEventMetadataHelper.ResolveActorName(ctx, assignedOpExisting);

            var existingChanged = false;
            if (string.IsNullOrWhiteSpace(existing.MachineId) && resolvedExistingMachine is not null)
            {
                existing.MachineId = resolvedExistingMachine;
                existingChanged = true;
            }

            if (existingActorUserId.HasValue && existing.UpdatedByUserId != existingActorUserId)
            {
                existing.UpdatedByUserId = existingActorUserId;
                existingChanged = true;
            }

            if (existingActorName is not null && !string.Equals(existing.UpdatedBy, existingActorName, StringComparison.Ordinal))
            {
                existing.UpdatedBy = existingActorName;
                existingChanged = true;
            }

            var incomingContainer = Normalize(request.Container?.ContainerNumber);
            if (!string.IsNullOrWhiteSpace(incomingContainer) &&
                !string.Equals(incomingContainer, "UNKNOWN", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(existing.ContainerNumber, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
            {
                existing.ContainerNumber = incomingContainer;
                existingChanged = true;
            }

            if (explicitTask is not null && !string.Equals(existing.TaskId, explicitTask.Id, StringComparison.OrdinalIgnoreCase))
            {
                existing.TaskId = explicitTask.Id;
                existingChanged = true;
            }

            var prevTaskId = existing.TaskId;
            var prevContainer = existing.ContainerNumber;
            var prevMachine = existing.MachineId;
            var prevCompletedBy = existing.CompletedBy;

            IReadOnlyList<TaskStatusNotificationDto> retrySyncNotifications = [];
            if (explicitTask is not null || string.IsNullOrWhiteSpace(existing.TaskId))
            {
                var existingSyncService = syncService ?? new TaskYardEventSyncService(db);
                if (existing.EventStatus == YardEventStatus.Drop)
                {
                    var dropLoc = existing.ParkingSpotName ?? "UNKNOWN";
                    if (existing.PlacementId.HasValue)
                    {
                        dropLoc = await db.ContainerPlacements.AsNoTracking()
                            .Where(p => p.Id == existing.PlacementId.Value)
                            .Select(p => p.ParkingLocation)
                            .FirstOrDefaultAsync(ct) ?? dropLoc;
                    }
                    retrySyncNotifications = await existingSyncService.SyncOnDropEventAsync(existing, dropLoc, ct);
                }
                else if (existing.EventStatus == YardEventStatus.Pick)
                {
                    retrySyncNotifications = await existingSyncService.SyncOnPickEventAsync(existing, ct);
                }
                existingChanged = existingChanged
                    || retrySyncNotifications.Count > 0
                    || !string.Equals(existing.TaskId, prevTaskId, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(existing.ContainerNumber, prevContainer, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(existing.MachineId, prevMachine, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(existing.CompletedBy, prevCompletedBy, StringComparison.OrdinalIgnoreCase)
                    || (db as Microsoft.EntityFrameworkCore.DbContext)?.ChangeTracker.HasChanges() == true;
            }

            if (existingChanged)
            {
                existing.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(ct);
                YardOpsSiteReadCache.InvalidateSite(ctx.ClientId, ctx.SiteId);
            }

            foreach (var notification in retrySyncNotifications)
            {
                await TaskLifecycleHelper.SafeNotifyAsync(taskNotifier, notification, logger, ct);
            }

            var hasImageUpdates = request.Images is { Count: > 0 };
            if (hasImageUpdates)
            {
                await ScheduleOrAttachImagesAsync(
                    ctx.ClientId,
                    ctx.SiteId,
                    existingActorUserId,
                    existingActorName,
                    existing.Id,
                    existing.MachineId ?? resolvedExistingMachine ?? YardEventMetadataHelper.NormalizeOptional(request.MachineId),
                    request.Images!,
                    ct);
            }

            var statusLabel = (!hasCreateTelemetry && (existingChanged || hasImageUpdates))
                ? "Updated"
                : "AlreadyProcessed";

            return await BuildExisting(existing, statusLabel, ct);
        }

        if (!hasCreateTelemetry)
        {
            if (explicitTask is not null)
            {
                throw new NotFoundException($"No yard event found for task '{explicitTask.Id}'.");
            }

            throw new BadRequestException("VisitId, DeviceId, EventStatus, and ContainerNumber are required to create a yard event.");
        }

        var status = ParseStatus(request.Event!.EventStatus);
        var container = Normalize(request.Container!.ContainerNumber);

        if (gateHoldReader is not null && !string.IsNullOrWhiteSpace(container))
        {
            var gateHold = await gateHoldReader.GetFirstActiveHoldAsync(ctx.ClientId, ctx.SiteId, container, ct);
            if (gateHold is not null)
            {
                throw TaskApiException.GateHoldConflict(container, gateHold.Type, gateHold.Ref);
            }
        }

        var effectiveSizeResolver = sizeResolver ?? new ContainerSizeResolver(db);
        var resolvedSizeInfo = await effectiveSizeResolver.ResolveForYardEventAsync(
            ctx.ClientId, ctx.SiteId, container, request.Container.Size, null, ct);
        var size = resolvedSizeInfo.Size;

        if (resolvedSizeInfo.OverrodePayloadSize)
        {
            logger?.LogInformation(
                "Resolved authoritative container size {ResolvedSize} from {Source} for container {Container} (ignored payload size '{ReportedSize}').",
                size == ContainerSize.Ft40 ? "40FT" : "20FT",
                resolvedSizeInfo.Source,
                container,
                request.Container.Size);
        }

        if (request.Gps is null)
        {
            throw new BadRequestException("GPS coordinates are required to create a yard event.");
        }

        var point = new Point(request.Gps.Longitude, request.Gps.Latitude) { SRID = 4326 };
        var maxSnapDistanceMeters = ParkingSpotResolver.GetMaxSnapDistanceMeters(configuration);
        var spotResolution = await ParkingSpotResolver.ResolveAsync(
            db,
            ctx.ClientId,
            ctx.SiteId,
            point,
            status == YardEventStatus.Drop ? size : null,
            status == YardEventStatus.Drop ? ResolveTierLevel(request.Tier) : null,
            maxSnapDistanceMeters,
            logger,
            ct);

        var observed = spotResolution?.Spot;

        var allSensors = request.Sensors is { Count: > 0 }
            ? request.Sensors
            : (request.Sensor != null ? [request.Sensor] : (IReadOnlyList<SensorInput>)[]);

        var primarySensor = allSensors.FirstOrDefault(s => s.DropDetected.HasValue || s.PickupDetected.HasValue || s.DistanceMm.HasValue)
            ?? allSensors.FirstOrDefault()
            ?? request.Sensor;

        var (resolvedMachineId, assignedOperator) = await YardEventMetadataHelper.ResolveMachineInfoAsync(
            db, ctx.ClientId, ctx.SiteId, request.MachineId, request.DeviceId, ct);
        var actorUserId = YardEventMetadataHelper.ResolveUserId(ctx);
        var actorName = YardEventMetadataHelper.ResolveActorName(ctx, assignedOperator);

        var ev = new YardEvent
        {
            ClientId = ctx.ClientId,
            SiteId = ctx.SiteId,
            SourceEventId = sourceId,
            VisitId = request.VisitId!.Trim(),
            EventType = (request.EventType ?? (status == YardEventStatus.Pick ? "PICK" : "DROP")).Trim(),
            EventStatus = status,
            DeviceId = request.DeviceId!.Trim(),
            MachineId = resolvedMachineId,
            CreatedByUserId = actorUserId,
            CreatedBy = actorName,
            CapturedAt = request.CapturedAt ?? DateTimeOffset.UtcNow,
            EventTimestamp = request.Event!.EventTimestamp,
            ContainerNumber = container,
            ContainerConfidence = request.Container!.ContainerNumberConfidence,
            ContainerSize = size,
            GpsPoint = point,
            Altitude = request.Gps.Altitude,
            AccuracyMeters = request.Gps.AccuracyMeters,
            FixType = request.Gps.FixType,
            Satellites = request.Gps.Satellites,
            Hdop = request.Gps.Hdop,
            GpsTimestamp = request.Gps.Timestamp,
            SensorType = primarySensor?.SensorType,
            SensorId = primarySensor?.SensorId,
            DistanceMm = primarySensor?.DistanceMm,
            PickupDetected = primarySensor?.PickupDetected,
            DropDetected = primarySensor?.DropDetected,
            SensorTimestamp = primarySensor?.Timestamp,
            SensorsJson = allSensors.Count > 0 ? JsonSerializer.Serialize(allSensors) : null,
            ParkingSpotId = observed?.Id,
            ParkingSpotName = observed?.Name,
            Tier = NormalizeReceivedTier(request.Tier),
            TaskId = explicitTask?.Id
        };

        // Cross-DB gate-out check runs before the DB transaction; image uploads run in Stage 2 after commit
        // so single-POST requests commit event & task state in <1-2s without blocking on blob storage.
        ev.IsGateOut = await YardEventGateOutHelper.ResolveSingleEventGateOutAsync(
            gateOutReader,
            ctx.ClientId,
            ctx.SiteId,
            ev.ContainerNumber,
            ev.VisitId,
            ev.EventTimestamp,
            ev.CreatedAt,
            ct);

        var efDb = db as DbContext;
        var canUseTx = efDb is not null &&
                       efDb.Database.ProviderName is not null &&
                       !efDb.Database.ProviderName.Contains("InMemory", StringComparison.OrdinalIgnoreCase) &&
                       efDb.Database.CurrentTransaction is null;

        ContainerPlacement placement;
        IReadOnlyList<TaskStatusNotificationDto> pendingNotifications;

        await using (var tx = canUseTx ? await efDb!.Database.BeginTransactionAsync(ct) : null)
        {
            try
            {
            if (status == YardEventStatus.Drop)
            {
                var activeExisting = await db.ContainerPlacements
                    .Include(x => x.Cells)
                    .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && x.ContainerNumber == container && x.RemovedAt == null, ct);

                var needsPreFlush = false;
                if (activeExisting != null)
                {
                    logger?.LogInformation("Container {Container} already has an active placement at {Location}. Closing prior placement and releasing cells for incoming DROP {SourceId}.",
                        container, activeExisting.ParkingLocation, sourceId);
                    ReleasePlacement(activeExisting, request.Event.EventTimestamp, sourceId);
                    needsPreFlush = true;
                }

                List<ParkingSpot>? footprintSpots = null;
                ParkingAllocationService.Allocation? allocation = null;
                var overrodeExisting = false;

                if (observed is not null)
                {
                    (footprintSpots, allocation, overrodeExisting) = await AllocateDropAsync(
                        ctx.ClientId,
                        ctx.SiteId,
                        size,
                        observed,
                        request.Tier,
                        isTestingMode,
                        request.Event.EventTimestamp,
                        sourceId,
                        activeExisting?.Id,
                        ct);
                }

                if (needsPreFlush || overrodeExisting)
                {
                    await db.SaveChangesAsync(ct);
                }

                if (allocation is null || footprintSpots is null)
                {
                    // Accept out-of-polygon or unresolvable coordinates as UNKNOWN while preserving exact GPS and received tier
                    var unmappedTier = ResolveTierLevel(request.Tier);
                    placement = CreateUnmappedPlacement(
                        ctx.ClientId,
                        ctx.SiteId,
                        container,
                        size,
                        unmappedTier,
                        point,
                        request.Event.EventTimestamp);
                    db.ContainerPlacements.Add(placement);
                    ev.ParkingSpotId = null;
                    ev.ParkingSpotName = "UNKNOWN";
                    ev.PlacementId = placement.Id;
                }
                else
                {
                    var anchor = footprintSpots.OrderBy(x => x.StackNumber).First();

                    placement = new ContainerPlacement
                    {
                        ClientId = ctx.ClientId,
                        SiteId = ctx.SiteId,
                        ParkingSpotId = anchor.Id,
                        ParkingSpotName = allocation.ParkingLocation,
                        ContainerNumber = container,
                        Size = size,
                        Bay = observed!.Bay,
                        LogicalStackNumber = allocation.LogicalStackNumber,
                        RowCode = observed.RowCode,
                        Tier = allocation.Tier,
                        ParkingLocation = allocation.ParkingLocation,
                        Position = allocation.LogicalStackNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        PlacementPoint = point,
                        PlacedAt = request.Event.EventTimestamp
                    };

                    foreach (var spotId in allocation.PhysicalParkingSpotIds)
                    {
                        placement.Cells.Add(new PlacementCell
                        {
                            ParkingSpotId = spotId,
                            Tier = allocation.Tier,
                            OccupiedAt = request.Event.EventTimestamp
                        });
                    }

                    db.ContainerPlacements.Add(placement);
                    ev.ParkingSpotId = anchor.Id;
                    ev.ParkingSpotName = allocation.ParkingLocation;
                    ev.PlacementId = placement.Id;
                }
            }
            else
            {
                var foundPlacement = await db.ContainerPlacements
                    .Include(x => x.Cells)
                    .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId && x.SiteId == ctx.SiteId && x.ContainerNumber == container && x.RemovedAt == null, ct);

                if (foundPlacement is null)
                {
                    if (isTestingMode)
                    {
                        logger?.LogWarning("[HARDWARE TEST] No active placement found for container {Container}. Creating ad-hoc placement in Hardware Testing Mode.", container);
                        var pickTier = ResolveTierLevel(request.Tier);
                        placement = observed is null
                            ? CreateUnmappedPlacement(
                                ctx.ClientId,
                                ctx.SiteId,
                                container,
                                size,
                                pickTier,
                                point,
                                request.Event.EventTimestamp,
                                isClosed: true,
                                removedByEventId: sourceId)
                            : new ContainerPlacement
                            {
                                ClientId = ctx.ClientId,
                                SiteId = ctx.SiteId,
                                ParkingSpotId = observed.Id,
                                ParkingSpotName = observed.Name,
                                ContainerNumber = container,
                                Size = size,
                                Bay = observed.Bay,
                                LogicalStackNumber = observed.StackNumber,
                                RowCode = observed.RowCode,
                                Tier = pickTier,
                                ParkingLocation = observed.Name,
                                Position = observed.StackNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                PlacementPoint = point,
                                PlacedAt = request.Event.EventTimestamp,
                                RemovedAt = request.Event.EventTimestamp,
                                RemovedByEventId = sourceId
                            };
                        db.ContainerPlacements.Add(placement);
                        ev.ParkingSpotId = observed?.Id;
                        ev.ParkingSpotName = observed?.Name ?? "UNKNOWN";
                        ev.PlacementId = placement.Id;
                    }
                    else
                    {
                        throw new NotFoundException($"No active placement found for container {container}.");
                    }
                }
                else
                {
                    placement = foundPlacement;
                    var activeCells = placement.Cells.Where(x => x.ReleasedAt == null).ToList();
                    if (activeCells.Count == 0 && placement.ParkingSpotId != Guid.Empty && !isTestingMode)
                    {
                        throw new ConflictException($"Active placement for container {container} has no active physical occupancy cells.");
                    }

                    if (activeCells.Count > 0)
                    {
                        var footprintIds = activeCells.Select(x => x.ParkingSpotId).Distinct().ToList();
                        var occupiedRows = await db.PlacementCells
                            .Where(x => footprintIds.Contains(x.ParkingSpotId) && x.ReleasedAt == null)
                            .Select(x => new { x.ParkingSpotId, x.Tier })
                            .ToListAsync(ct);

                        var maxTier = await db.ParkingSpots
                            .Where(x => footprintIds.Contains(x.Id))
                            .MaxAsync(x => (int?)x.MaxTier, ct) ?? placement.Tier;

                        if (!isTestingMode)
                        {
                            ParkingAllocationService.EnsurePickAllowed(
                                placement.Tier,
                                footprintIds,
                                occupiedRows.Select(x => (x.ParkingSpotId, x.Tier)).ToHashSet(),
                                maxTier);
                        }

                        foreach (var cell in activeCells)
                        {
                            cell.ReleasedAt = request.Event.EventTimestamp;
                        }
                    }

                    placement.RemovedAt = request.Event.EventTimestamp;
                    placement.RemovedByEventId = sourceId;

                    ev.ParkingSpotId = placement.ParkingSpotId == Guid.Empty ? null : placement.ParkingSpotId;
                    ev.ParkingSpotName = placement.ParkingLocation;
                    ev.PlacementId = placement.Id;
                }
            }

            db.YardEvents.Add(ev);

            var effectiveSyncService = syncService ?? new TaskYardEventSyncService(db);
            pendingNotifications = [];
            if (status == YardEventStatus.Drop)
            {
                pendingNotifications = await effectiveSyncService.SyncOnDropEventAsync(ev, placement.ParkingLocation, ct);
            }
            else if (status == YardEventStatus.Pick)
            {
                pendingNotifications = await effectiveSyncService.SyncOnPickEventAsync(ev, ct);
            }

            var activePhysicalSpots = placement.Cells
                .Where(x => status == YardEventStatus.Drop || x.ReleasedAt == request.Event.EventTimestamp)
                .Select(x => x.ParkingSpotId)
                .Distinct()
                .ToList();

            var physicalStackNumbers = activePhysicalSpots.Count > 0
                ? await db.ParkingSpots
                    .Where(x => activePhysicalSpots.Contains(x.Id))
                    .OrderBy(x => x.StackNumber)
                    .Select(x => x.StackNumber)
                    .ToListAsync(ct)
                : new List<int>();

            var payload = JsonSerializer.Serialize(new
            {
                eventType = status == YardEventStatus.Drop ? "ContainerDropped" : "ContainerPicked",
                eventId = ev.Id,
                sourceEventId = sourceId,
                clientId = ctx.ClientId,
                siteId = ctx.SiteId,
                visitId = request.VisitId,
                containerNumber = container,
                containerSize = size == ContainerSize.Ft40 ? "40FT" : "20FT",
                sizeSource = resolvedSizeInfo.Source,
                sizeCorrected = resolvedSizeInfo.OverrodePayloadSize,
                reportedContainerSize = request.Container.Size,
                parkingSpot = placement.ParkingLocation,
                parkingLocation = placement.ParkingLocation,
                bay = placement.Bay,
                logicalStack = placement.LogicalStackNumber,
                row = placement.RowCode,
                tier = ev.Tier ?? ParkingTierRules.FormatTier(placement.Tier),
                tierLevel = placement.Tier,
                physicalStacks = physicalStackNumbers,
                position = placement.Position,
                latitude = request.Gps.Latitude,
                longitude = request.Gps.Longitude,
                timestamp = request.Event.EventTimestamp,
                machineId = ev.MachineId,
                createdBy = ev.CreatedBy,
                completedBy = ev.CompletedBy,
                taskId = ev.TaskId
            });

            db.OutboxMessages.Add(new OutboxMessage
            {
                Type = status == YardEventStatus.Drop ? "ContainerDropped" : "ContainerPicked",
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
                    throw new ConflictException($"Concurrent yard operation conflicted with this request. Retry safely. {ex.InnerException?.Message ?? ex.Message}");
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
                        // Best effort rollback only.
                    }
                }

                throw;
            }
        }

        foreach (var notification in pendingNotifications)
        {
            await TaskLifecycleHelper.SafeNotifyAsync(taskNotifier, notification, logger, ct);
        }

        YardOpsSiteReadCache.InvalidateSite(ev.ClientId, ev.SiteId);

        // Live screens (Yard Map, Yard Events) reload the moment the event is stored. Best effort: a failed push
        // must never fail the stacker's request, which is already committed.
        if (taskNotifier is not null)
        {
            try
            {
                await taskNotifier.NotifyYardEventCreatedAsync(
                    new YardEventCreatedNotificationDto(
                        ev.Id,
                        ev.ClientId,
                        ev.SiteId,
                        container,
                        status.ToString().ToUpperInvariant(),
                        placement.ParkingLocation,
                        ev.EventTimestamp,
                        DateTimeOffset.UtcNow),
                    ct);
            }
            catch (Exception notifyEx)
            {
                logger?.LogWarning(notifyEx, "Yard event {YardEventId} stored; live push to clients failed.", ev.Id);
            }
        }

        // Stage 2: Execute PUT-style image upload & upsert on this newly committed EventId
        // (queued to background worker in hosted API, or attached directly when no queue is registered).
        if (request.Images is { Count: > 0 })
        {
            await ScheduleOrAttachImagesAsync(
                ctx.ClientId,
                ctx.SiteId,
                actorUserId,
                actorName,
                ev.Id,
                ev.MachineId,
                request.Images,
                ct);
        }

        if (gateHighRiskClient is not null)
        {
            var hrAuth = requestContext.GetAuthorizationHeader();
            if (!string.IsNullOrWhiteSpace(container) &&
                !string.Equals(container, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
            {
                await gateHighRiskClient.NotifyActivitySafeAsync(
                    new HighRiskActivityPublishRequest(
                        ev.ClientId,
                        ev.SiteId,
                        container,
                        "YARD_MOVE",
                        $"Yard {status.ToString().ToUpperInvariant()} event recorded at {placement.ParkingLocation}.",
                        actorName ?? "Equipment Telemetry",
                        ev.EventTimestamp,
                        placement.ParkingLocation,
                        hrAuth),
                    CancellationToken.None);
            }

            foreach (var notification in pendingNotifications.Where(n => string.Equals(n.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase)))
            {
                await gateHighRiskClient.NotifyActivitySafeAsync(
                    new HighRiskActivityPublishRequest(
                        notification.ClientId,
                        notification.SiteId,
                        notification.ContainerNo,
                        "TASK_COMPLETED",
                        $"Task {notification.TaskId} ({notification.Type}) completed via yard event.",
                        notification.ChangedBy ?? actorName ?? "Equipment Telemetry",
                        notification.CompletedAt ?? DateTimeOffset.UtcNow,
                        notification.Destination,
                        hrAuth),
                    CancellationToken.None);
            }
        }

        return new(
            ev.Id,
            sourceId,
            container,
            status.ToString().ToUpperInvariant(),
            placement.ParkingLocation,
            ev.Tier ?? ParkingTierRules.FormatTier(placement.Tier),
            placement.Position,
            "Confirmed",
            DateTimeOffset.UtcNow,
            ev.MachineId,
            ev.CreatedByUserId,
            ev.CreatedBy,
            ev.UpdatedByUserId,
            ev.UpdatedBy,
            ev.CompletedBy,
            ev.TaskId);
    }

    private async Task ScheduleOrAttachImagesAsync(
        Guid clientId,
        Guid siteId,
        Guid? actorUserId,
        string? actorName,
        Guid eventId,
        string? machineId,
        IReadOnlyList<ImageInput> images,
        CancellationToken ct)
    {
        var workItem = new YardEventImageUploadWorkItem(
            clientId,
            siteId,
            actorUserId,
            actorName,
            eventId,
            machineId,
            images);

        if (imageQueue is not null)
        {
            await imageQueue.EnqueueAsync(workItem, ct);
            return;
        }

        var attachmentService = new YardEventImageAttachmentService(db, imageStorage, taskNotifier);
        await attachmentService.AttachImagesAsync(workItem, ct);
    }

    private static string? NormalizeReceivedTier(string? rawTier)
    {
        if (string.IsNullOrWhiteSpace(rawTier))
        {
            return null;
        }

        var trimmed = rawTier.Trim();
        return string.Equals(trimmed, ParkingTierRules.GroundCode, StringComparison.OrdinalIgnoreCase)
            ? ParkingTierRules.GroundCode
            : trimmed;
    }

    private static int ResolveTierLevel(string? rawTier)
    {
        if (string.IsNullOrWhiteSpace(rawTier))
        {
            return ParkingTierRules.GroundLevel;
        }

        var parsed = ParkingTierRules.ParseTier(rawTier);
        return parsed > 0 ? parsed : ParkingTierRules.GroundLevel;
    }

    private static void ReleasePlacement(ContainerPlacement target, DateTimeOffset releasedAt, string removedByEventId)
    {
        target.RemovedAt = releasedAt;
        target.RemovedByEventId = removedByEventId;
        foreach (var cell in target.Cells.Where(x => x.ReleasedAt == null))
        {
            cell.ReleasedAt = releasedAt;
        }
    }

    private async Task<bool> OverrideOccupiedCellsAsync(
        IReadOnlyCollection<Guid> spotIds,
        int tierLevel,
        DateTimeOffset timestamp,
        string sourceId,
        Guid? excludePlacementId,
        CancellationToken ct)
    {
        var conflictingCells = await db.PlacementCells
            .Where(x => spotIds.Contains(x.ParkingSpotId) && x.Tier == tierLevel && x.ReleasedAt == null)
            .ToListAsync(ct);

        if (conflictingCells.Count == 0)
        {
            return false;
        }

        var conflictingPlacementIds = conflictingCells
            .Select(x => x.PlacementId)
            .Where(id => !excludePlacementId.HasValue || id != excludePlacementId.Value)
            .Distinct()
            .ToList();

        if (conflictingPlacementIds.Count > 0)
        {
            var conflictingPlacements = await db.ContainerPlacements
                .Include(x => x.Cells)
                .Where(x => conflictingPlacementIds.Contains(x.Id))
                .ToListAsync(ct);

            foreach (var cp in conflictingPlacements)
            {
                ReleasePlacement(cp, timestamp, sourceId);
            }
        }

        foreach (var cell in conflictingCells.Where(c => c.ReleasedAt == null))
        {
            cell.ReleasedAt = timestamp;
        }

        return true;
    }

    private static ContainerPlacement CreateUnmappedPlacement(
        Guid clientId,
        Guid siteId,
        string container,
        ContainerSize size,
        int tierLevel,
        Point point,
        DateTimeOffset timestamp,
        bool isClosed = false,
        string? removedByEventId = null) => new()
    {
        ClientId = clientId,
        SiteId = siteId,
        ParkingSpotId = Guid.Empty,
        ParkingSpotName = "UNKNOWN",
        ContainerNumber = container,
        Size = size,
        Bay = "UNKNOWN",
        LogicalStackNumber = 0,
        RowCode = "UNKNOWN",
        Tier = tierLevel,
        ParkingLocation = "UNKNOWN",
        Position = "UNKNOWN",
        PlacementPoint = point,
        PlacedAt = timestamp,
        RemovedAt = isClosed ? timestamp : null,
        RemovedByEventId = isClosed ? removedByEventId : null
    };

    private async Task<(List<ParkingSpot>? Footprint, ParkingAllocationService.Allocation? Allocation, bool OverrodeExisting)> AllocateDropAsync(
        Guid clientId,
        Guid siteId,
        ContainerSize size,
        ParkingSpot observed,
        string? requestedTier,
        bool isTestingMode,
        DateTimeOffset eventTimestamp,
        string sourceId,
        Guid? excludePlacementId,
        CancellationToken ct)
    {
        // Use only the received tier (defaulting to Ground 'G' if omitted), without calculating/searching tiers
        var tierLevel = ResolveTierLevel(requestedTier);
        if (!string.IsNullOrWhiteSpace(requestedTier) && !ParkingTierRules.IsValidTierLevel(tierLevel) && !isTestingMode)
        {
            throw new BadRequestException("Tier must be 'G', '1', '2', or '3'.");
        }

        if (!ParkingStackRules.IsValidPhysical20FtStack(observed.StackNumber))
        {
            logger?.LogWarning("Parking spot {Spot} has non-odd physical stack {Stack}; falling back to UNKNOWN placement for event {SourceId}.",
                observed.Name, observed.StackNumber, sourceId);
            return (null, null, false);
        }

        if (size == ContainerSize.Ft20)
        {
            var overrode = await OverrideOccupiedCellsAsync([observed.Id], tierLevel, eventTimestamp, sourceId, excludePlacementId, ct);
            if (overrode)
            {
                logger?.LogInformation("Overrode existing placement on spot {Spot} tier {Tier} with incoming DROP event {SourceId}.",
                    observed.Name, ParkingTierRules.FormatTier(tierLevel), sourceId);
            }

            var location = ParkingLocationName.Create(observed.Bay, observed.StackNumber, observed.RowCode, tierLevel);
            var alloc = new ParkingAllocationService.Allocation(tierLevel, observed.StackNumber, location, [observed.Id]);
            return ([observed], alloc, overrode);
        }

        // 40FT container: Resolve adjacent physical pair (observed, observed + 2) or (observed - 2, observed)
        var candidateStackNumbers40 = new List<int> { observed.StackNumber, observed.StackNumber + 2 };
        if (observed.StackNumber > 2)
        {
            candidateStackNumbers40.Add(observed.StackNumber - 2);
        }

        var nearbySpots40 = await db.ParkingSpots
            .Where(x => x.ClientId == clientId &&
                        x.SiteId == siteId &&
                        x.IsActive &&
                        x.Bay == observed.Bay &&
                        x.RowCode == observed.RowCode &&
                        candidateStackNumbers40.Contains(x.StackNumber))
            .OrderBy(x => x.StackNumber)
            .ToListAsync(ct);

        var spotMap40 = nearbySpots40.ToDictionary(x => x.StackNumber);
        List<ParkingSpot>? selectedPair = null;

        // Forward candidate preferred: (s, s + 2)
        if (spotMap40.TryGetValue(observed.StackNumber, out var curr40) &&
            spotMap40.TryGetValue(observed.StackNumber + 2, out var next40))
        {
            selectedPair = [curr40, next40];
        }
        else if (observed.StackNumber > 2 &&
                 spotMap40.TryGetValue(observed.StackNumber - 2, out var prev40) &&
                 spotMap40.TryGetValue(observed.StackNumber, out var current40))
        {
            selectedPair = [prev40, current40];
        }

        if (selectedPair == null)
        {
            logger?.LogWarning("No adjacent active parking spot exists in bay {Bay} row {Row} for 40FT spot {Spot}; falling back to UNKNOWN placement for event {SourceId}.",
                observed.Bay, observed.RowCode, observed.Name, sourceId);
            return (null, null, false);
        }

        var physicalIds = selectedPair.Select(x => x.Id).ToList();
        var overrodePair = await OverrideOccupiedCellsAsync(physicalIds, tierLevel, eventTimestamp, sourceId, excludePlacementId, ct);
        if (overrodePair)
        {
            logger?.LogInformation("Overrode existing placement on 40FT footprint {Spots} tier {Tier} with incoming DROP event {SourceId}.",
                string.Join(", ", selectedPair.Select(x => x.Name)), ParkingTierRules.FormatTier(tierLevel), sourceId);
        }

        var logicalStack = (selectedPair[0].StackNumber + selectedPair[1].StackNumber) / 2;
        var location40 = ParkingLocationName.Create(observed.Bay, logicalStack, observed.RowCode, tierLevel);
        var alloc40 = new ParkingAllocationService.Allocation(tierLevel, logicalStack, location40, physicalIds);
        return (selectedPair, alloc40, overrodePair);
    }

    private async Task<YardEventResult> BuildExisting(YardEvent e, string statusLabel, CancellationToken ct)
    {
        var p = e.PlacementId is null
            ? null
            : await db.ContainerPlacements.AsNoTracking().FirstOrDefaultAsync(x => x.Id == e.PlacementId, ct);

        return new(
            e.Id,
            e.SourceEventId,
            e.ContainerNumber,
            e.EventStatus.ToString().ToUpperInvariant(),
            p?.ParkingLocation ?? e.ParkingSpotName,
            e.Tier ?? (p is not null ? ParkingTierRules.FormatTier(p.Tier) : null),
            p?.Position,
            statusLabel,
            e.CreatedAt,
            e.MachineId,
            e.CreatedByUserId,
            e.CreatedBy,
            e.UpdatedByUserId,
            e.UpdatedBy,
            e.CompletedBy,
            e.TaskId);
    }

    private static string Normalize(string? v) => v?.Trim().ToUpperInvariant() ?? string.Empty;

    private static YardEventStatus ParseStatus(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return YardEventStatus.Drop;
        if (v.Contains("PICK", StringComparison.OrdinalIgnoreCase)) return YardEventStatus.Pick;
        if (v.Contains("DROP", StringComparison.OrdinalIgnoreCase)) return YardEventStatus.Drop;
        throw new BadRequestException("eventStatus must be PICK or DROP.");
    }

    private static string BuildSourceId(CreateYardEventCommand r)
    {
        var raw = $"{r.DeviceId}|{r.VisitId}|{r.Event!.EventStatus}|{r.Event.EventTimestamp:O}|{r.Container!.ContainerNumber}".ToUpperInvariant();
        return "AUTO-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }
}
