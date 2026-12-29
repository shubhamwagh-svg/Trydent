using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Visits;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Domain.Exceptions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CFS.Gate.Application.GateEvents.Command;

public sealed class CreateGateEventHandler(
    IVisitRepository visits,
    IGateDeviceRepository devices,
    IGatePassRepository gatePasses,
    IUnitOfWork unitOfWork,
    IImageStorage imageStorage,
    IRequestContextAccessor requestContext,
    IServiceProvider? serviceProvider = null)
    : IRequestHandler<CreateGateEventCommand, GateEventResponse>
{
    public async Task<GateEventResponse> Handle(CreateGateEventCommand request, CancellationToken ct)
    {
        var tokenContexts = requestContext.GetRequiredTokenContexts(GatePermissions.GateEventsCreate);
        var clientId = tokenContexts[0].ClientId;
        var authorizedSiteIds = tokenContexts.Select(x => x.SiteId).Distinct().ToArray();

        var isManual = string.Equals(request.DeviceId, "MANUAL", StringComparison.OrdinalIgnoreCase);
        RequestContext ctx;

        if (isManual)
        {
            ctx = tokenContexts.FirstOrDefault(x => x.SiteId != Guid.Empty) ?? tokenContexts[0];

            // Ensure virtual 'MANUAL' device exists in gate_devices so fk_event_device constraint is satisfied
            var manualDevice = await devices.GetAsync(ctx.ClientId, ctx.SiteId, "MANUAL", ct);
            if (manualDevice is null)
            {
                try
                {
                    manualDevice = GateDevice.Create(ctx.ClientId, ctx.SiteId, "MANUAL", "Manual Gate Entry", DateTimeOffset.UtcNow);
                    devices.Add(manualDevice);
                    await unitOfWork.SaveChangesAsync(ct);
                }
                catch
                {
                    // Ignore concurrency if another request inserted it simultaneously
                }
            }
        }
        else
        {
            var matchingDevices = await devices.FindByDeviceIdAsync(clientId, authorizedSiteIds, request.DeviceId, ct);
            if (matchingDevices.Count == 0)
                throw new ForbiddenException("The supplied Gate device is not registered within a site authorized by the token.");
            if (matchingDevices.Count > 1)
                throw new ConflictException("DeviceId resolves to multiple authorized sites. Device identifiers must be unambiguous within the authenticated client scope.");

            var device = matchingDevices[0];
            if (!device.IsActive)
                throw new ForbiddenException("The supplied Gate device is not active.");

            ctx = tokenContexts.FirstOrDefault(x => x.SiteId == device.SiteId) ?? tokenContexts[0];
        }

        // Validate timestamp: cannot be in the future
        if (request.CapturedAt > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            throw new BadRequestException("CapturedAt timestamp cannot be in the future.");
        }

        var isGateIn = request.EventType.Equals("GATE_IN", StringComparison.OrdinalIgnoreCase)
            || request.EventType.Equals("IN", StringComparison.OrdinalIgnoreCase)
            || request.EventType.Equals("ARRIVAL", StringComparison.OrdinalIgnoreCase);
        var eventType = isGateIn ? GateEventType.GateIn : GateEventType.GateOut;

        var primaryContainer = request.Containers[0];
        var primaryContainerNumber = NormalizeIdentifier(primaryContainer.ContainerNumber);

        if (string.IsNullOrWhiteSpace(primaryContainerNumber) || primaryContainerNumber.Length < 4)
        {
            throw new BadRequestException($"Container number '{primaryContainer.ContainerNumber}' is invalid.");
        }

        // Check duplicate gate-in: container already in yard
        if (eventType == GateEventType.GateIn)
        {
            var alreadyInYard = await visits.IsContainerInYardAsync(ctx.ClientId, ctx.SiteId, primaryContainerNumber, ct);
            if (alreadyInYard)
            {
                throw new ConflictException($"Container '{primaryContainer.ContainerNumber}' is already in the yard.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        Visit? visit = null;

        // On Gate-Out: block departure if any container has an active hold
        var inventory = serviceProvider?.GetService<IInventoryRepository>();
        if (eventType == GateEventType.GateOut && inventory is not null)
        {
            foreach (var gateOutItem in request.Containers)
            {
                var checkNo = NormalizeIdentifier(gateOutItem.ContainerNumber);
                if (string.IsNullOrWhiteSpace(checkNo)) continue;
                var activeHold = await inventory.GetFirstActiveHoldAsync(ctx.ClientId, ctx.SiteId, checkNo, ct);
                if (activeHold is not null)
                {
                    throw InventoryApiException.Conflict($"{checkNo} is on {activeHold.Value.Type} ({activeHold.Value.Ref}).");
                }
            }
        }

        // On Gate-Out: try finding active open visit for container in yard to close
        if (eventType == GateEventType.GateOut)
        {
            var openVisit = await visits.FindOpenVisitByContainerAsync(ctx.ClientId, ctx.SiteId, primaryContainerNumber, ct);
            if (openVisit is not null)
            {
                visit = openVisit;
            }
            else if (isManual)
            {
                throw new ConflictException($"No active open visit found in yard for container '{primaryContainer.ContainerNumber}' to gate out.");
            }
        }

        if (visit is null && !string.IsNullOrWhiteSpace(request.VisitId))
        {
            visit = await visits.GetForUpdateAsync(ctx.ClientId, ctx.SiteId, request.VisitId, ct);
        }

        var resolvedVisitId = visit?.VisitNumber
            ?? (!string.IsNullOrWhiteSpace(request.VisitId)
                ? request.VisitId
                : $"VIS-{DateTime.UtcNow:yyyyMMddHHmmss}-{primaryContainerNumber.Substring(Math.Max(0, primaryContainerNumber.Length - 4))}");

        var sourceEventId = BuildSourceEventId(request.DeviceId, resolvedVisitId, request.EventType);
        var existingBySource = await visits.GetEventBySourceIdAsync(ctx.ClientId, ctx.SiteId, sourceEventId, ct);
        if (existingBySource is not null)
            return Map(existingBySource, resolvedVisitId);

        var isNewVisit = visit is null;
        var prevStatusBeforeEvent = visit?.GateStatus;
        var wasHumanActive = visit is not null && VisitGateRulesHelper.IsHumanSetActive(visit);
        var expectedContainerNumber = !isNewVisit && eventType == GateEventType.GateOut ? visit!.ContainerNumber : null;
        var expectedTruckNumber = !isNewVisit && eventType == GateEventType.GateOut ? visit!.TruckNumber : null;

        if (visit is null)
        {
            visit = Visit.Create(
                ctx.ClientId,
                ctx.SiteId,
                resolvedVisitId,
                primaryContainer.ContainerNumber,
                primaryContainer.ContainerNumberConfidence,
                primaryContainer.Size,
                request.Truck.TruckNumber,
                request.Truck.TruckConfidence,
                request.Driver?.DriverName,
                request.Driver?.DriverId,
                now);

            if (isManual)
            {
                visit.SetSource("MANUAL");
            }

            if (!string.IsNullOrWhiteSpace(request.Driver?.DriverMobile))
            {
                visit.SetDriverMobile(request.Driver.DriverMobile);
            }

            if (!string.IsNullOrWhiteSpace(request.Driver?.Transporter))
            {
                visit.SetTransporter(request.Driver.Transporter);
            }

            if (!string.IsNullOrWhiteSpace(primaryContainer.IgmNumber))
            {
                visit.SetBookingNo(primaryContainer.IgmNumber);
            }

            if (!string.IsNullOrWhiteSpace(primaryContainer.SealNo))
            {
                visit.SetSealNo(primaryContainer.SealNo);
            }

            if (!string.IsNullOrWhiteSpace(primaryContainer.Notes))
            {
                visit.SetNotes(primaryContainer.Notes);
            }

            foreach (var container in request.Containers)
            {
                visit.AddContainer(
                    container.ContainerNumber,
                    container.ContainerNumberConfidence,
                    container.Size,
                    container.Position,
                    now,
                    container.Location,
                    container.DamageFlag,
                    container.GateType,
                    container.ContainerType,
                    container.ImportType,
                    container.IgmNumber,
                    container.ItemNumber,
                    container.Hazardous,
                    container.OnHold,
                    container.Buffer,
                    container.Machine,
                    container.TrailerNumber,
                    container.SealNo,
                    container.Notes);
            }

            visits.Add(visit);
        }
        else
        {
            var existing = visit.Events.FirstOrDefault(x => x.EventType == eventType);
            if (existing is not null)
                return Map(existing, visit.VisitNumber);

            if (visit.Containers.Count == 0)
            {
                // Existing visits created before multi-container support are normalized once.
                visit.AddContainer(
                    visit.ContainerNumber,
                    visit.ContainerNumberConfidence,
                    visit.ContainerSize,
                    null,
                    visit.CreatedAt);
            }

            foreach (var container in request.Containers)
            {
                if (!visit.Containers.Any(x =>
                        string.Equals(x.ContainerNumber, NormalizeIdentifier(container.ContainerNumber), StringComparison.OrdinalIgnoreCase)))
                {
                    visit.AddContainer(
                        container.ContainerNumber,
                        container.ContainerNumberConfidence,
                        container.Size,
                        container.Position,
                        now,
                        container.Location,
                        container.DamageFlag,
                        container.GateType,
                        container.ContainerType,
                        container.ImportType,
                        container.IgmNumber,
                        container.ItemNumber,
                        container.Hazardous,
                        container.OnHold,
                        container.Buffer,
                        container.Machine,
                        container.TrailerNumber,
                        container.SealNo,
                        container.Notes);
                }
            }
        }

        // Optional inventory sync for holds and locations
        if (inventory is not null && isManual)
        {
            if (primaryContainer.OnHold)
            {
                try
                {
                    await inventory.CreateHoldAsync(ctx.ClientId, ctx.SiteId, primaryContainerNumber,
                        new CreateHoldRequestDto("Manual", "Marked on hold during manual gate entry", primaryContainer.Notes),
                        ctx.UserId.ToString(), ct);
                }
                catch { }
            }

            if (!string.IsNullOrWhiteSpace(primaryContainer.Location))
            {
                try
                {
                    var parts = primaryContainer.Location.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    var block = parts.Length > 0 ? parts[0] : "A";
                    var row = parts.Length > 1 ? parts[1] : "01";
                    var bay = parts.Length > 2 ? parts[2] : "01";
                    var tier = parts.Length > 3 ? parts[3] : "1";
                    await inventory.MoveContainerAsync(ctx.ClientId, ctx.SiteId, primaryContainerNumber,
                        new MoveContainerRequestDto(block, row, bay, tier, "Initial yard placement at manual gate-in"),
                        ctx.UserId.ToString(), ct);
                }
                catch { }
            }
        }

        try
        {
            var anyDamage = request.Containers.Any(c => c.DamageFlag);
            var eventGateStatus = VisitGateRulesHelper.ComputeGateStatusOnEvent(
                isManualEntry: isManual,
                detectedContainerNumber: primaryContainer.ContainerNumber,
                containerConfidence: primaryContainer.ContainerNumberConfidence,
                detectedTruckNumber: request.Truck.TruckNumber,
                truckConfidence: request.Truck.TruckConfidence,
                damageFlag: anyDamage,
                visitContainerNumber: isNewVisit ? null : visit.ContainerNumber,
                visitTruckNumber: isNewVisit ? null : visit.TruckNumber,
                isGateOut: eventType == GateEventType.GateOut,
                expectedContainerNumber: expectedContainerNumber,
                expectedTruckNumber: expectedTruckNumber,
                alreadyHumanActive: false);

            if (isNewVisit)
            {
                visit.SetGateStatus(eventGateStatus, now: now);
            }
            else if (isManual)
            {
                // Mixed visit (e.g. camera in, manual out): keep Pending if already Pending so it stays in Review,
                // otherwise promote visit status to Manual while recording GateOut event status as Manual.
                if (!string.Equals(visit.GateStatus, VisitGateRulesHelper.GateStatusPending, StringComparison.OrdinalIgnoreCase))
                {
                    visit.SetGateStatus(VisitGateRulesHelper.GateStatusManual, now: now);
                }
            }
            else if (!wasHumanActive && eventGateStatus == VisitGateRulesHelper.GateStatusPending)
            {
                visit.SetGateStatus(VisitGateRulesHelper.GateStatusPending, now: now);
            }

            var gateEvent = visit.AddEvent(
                eventType,
                sourceEventId,
                request.DeviceId,
                request.CapturedAt,
                ctx.UserId,
                primaryContainer.ContainerNumber,
                primaryContainer.ContainerNumberConfidence,
                primaryContainer.Size,
                request.Truck.TruckNumber,
                request.Truck.TruckConfidence,
                now,
                eventGateStatus);

            var eventTypeString = eventType == GateEventType.GateIn ? "GATE_IN" : "GATE_OUT";
            var containerStatuses = new List<ContainerVerificationStatusDto>(request.Containers.Count);
            var uploadedKeys = new List<string>();
            var pendingUploads = new List<(GateEventContainer EventContainer, ImageInput Input, ImageType ParsedImageType)>();
            IReadOnlyList<GatePass>? activePassesForSite = null;
            var matchedPassesByContainer = new Dictionary<string, GatePass>(StringComparer.OrdinalIgnoreCase);

            try
            {
                foreach (var containerInput in request.Containers)
                {
                    var activePass = await gatePasses.FindActiveByContainerAsync(
                        ctx.ClientId,
                        ctx.SiteId,
                        containerInput.ContainerNumber,
                        eventTypeString,
                        ct);

                    bool isContainerPassCreated;
                    string? matchedPassNumber = null;
                    ContainerFuzzySuggestionDto? fuzzySuggestion = null;

                    if (activePass is not null)
                    {
                        matchedPassesByContainer[NormalizeIdentifier(containerInput.ContainerNumber)] = activePass;
                        activePass.MarkAsConsumed(now);
                        isContainerPassCreated = true;
                        matchedPassNumber = activePass.GatePassNumber;

                        if (string.IsNullOrWhiteSpace(visit.GatePassNo) && !string.IsNullOrWhiteSpace(activePass.GatePassNumber))
                        {
                            visit.SetGatePassNo(activePass.GatePassNumber);
                        }

                        if (string.IsNullOrWhiteSpace(visit.Transporter))
                        {
                            var passTransporter = !string.IsNullOrWhiteSpace(activePass.Sender)
                                ? activePass.Sender
                                : activePass.PartnerCode;
                            if (!string.IsNullOrWhiteSpace(passTransporter))
                            {
                                visit.SetTransporter(passTransporter);
                            }
                        }
                    }
                    else
                    {
                        isContainerPassCreated = false;

                        // Tier 2: Check for fuzzy candidate (edit distance <= 1) among active passes for this site
                        activePassesForSite ??= await gatePasses.GetActivePassesForSiteAsync(
                            ctx.ClientId,
                            ctx.SiteId,
                            eventTypeString,
                            ct);

                        var normalizedOcr = NormalizeIdentifier(containerInput.ContainerNumber);
                        var bestCandidate = activePassesForSite
                            .Select(p => new
                            {
                                Pass = p,
                                Distance = ContainerFuzzyMatcher.ComputeDistance(normalizedOcr, p.ContainerNumber)
                            })
                            .Where(x => x.Distance <= 1)
                            .OrderBy(x => x.Distance)
                            .ThenByDescending(x => x.Pass.CreatedAt)
                            .FirstOrDefault();

                        if (bestCandidate is not null)
                        {
                            var similarity = ContainerFuzzyMatcher.ComputeSimilarity(
                                normalizedOcr,
                                bestCandidate.Pass.ContainerNumber,
                                bestCandidate.Distance);

                            fuzzySuggestion = new ContainerFuzzySuggestionDto(
                                OriginalOcrNumber: containerInput.ContainerNumber,
                                SuggestedContainerNumber: bestCandidate.Pass.ContainerNumber,
                                GatePassNumber: bestCandidate.Pass.GatePassNumber,
                                GatePassId: bestCandidate.Pass.Id,
                                EditDistance: bestCandidate.Distance,
                                SimilarityPercentage: similarity);
                        }
                    }

                    containerStatuses.Add(new ContainerVerificationStatusDto(
                        containerInput.ContainerNumber,
                        isContainerPassCreated,
                        matchedPassNumber,
                        fuzzySuggestion));

                    var eventContainer = gateEvent.AddContainer(
                        containerInput.ContainerNumber,
                        containerInput.ContainerNumberConfidence,
                        containerInput.Size,
                        containerInput.Position,
                        now,
                        isContainerPassCreated);

                    foreach (var input in containerInput.Images)
                    {
                        var parsedType = Enum.Parse<ImageType>(input.ImageType, true);
                        pendingUploads.Add((eventContainer, input, parsedType));
                    }
                }

                if (pendingUploads.Count > 0)
                {
                    var uploadTasks = pendingUploads.Select(async item =>
                    {
                        var uploaded = await imageStorage.UploadAsync(
                            new ImageUploadRequest(
                                item.Input.Image,
                                ctx.ClientId,
                                ctx.SiteId,
                                visit.VisitNumber,
                                gateEvent.Id,
                                item.EventContainer.Id,
                                item.EventContainer.DetectedContainerNumber,
                                eventTypeString,
                                item.Input.ImageType,
                                item.Input.CameraId,
                                item.Input.CapturedAt),
                            ct);

                        return (Item: item, Upload: uploaded);
                    }).ToArray();

                    ((GateEventContainer EventContainer, ImageInput Input, ImageType ParsedImageType) Item, StoredImageUpload Upload)[] uploadedResults;
                    try
                    {
                        uploadedResults = await Task.WhenAll(uploadTasks);
                    }
                    catch
                    {
                        foreach (var task in uploadTasks)
                        {
                            if (task.IsCompletedSuccessfully && !string.IsNullOrWhiteSpace(task.Result.Upload.StorageKey))
                            {
                                uploadedKeys.Add(task.Result.Upload.StorageKey);
                            }
                        }
                        throw;
                    }

                    foreach (var (item, uploaded) in uploadedResults)
                    {
                        uploadedKeys.Add(uploaded.StorageKey);

                        gateEvent.AddImage(
                            item.EventContainer,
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

                var allPassesCreated = containerStatuses.Count > 0 && containerStatuses.All(x => x.IsGatePassCreated);
                gateEvent.SetGatePassStatus(allPassesCreated);

                if (isNewVisit)
                {
                    var auditSource = isManual ? "MANUAL_ENTRY" : "CAMERA";
                    string actorName;
                    try
                    {
                        actorName = requestContext.GetUserName();
                    }
                    catch
                    {
                        actorName = ctx.UserId.ToString();
                    }

                    visits.AddAudit(VisitAudit.Create(
                        ctx.ClientId,
                        ctx.SiteId,
                        visit.Id,
                        ctx.UserId,
                        actorName,
                        "CREATED",
                        primaryContainer.Notes,
                        JsonSerializer.Serialize(new[]
                        {
                            new { field = "Status", oldValue = (string?)null, newValue = visit.GateStatus }
                        }),
                        now,
                        previousStatus: null,
                        newStatus: visit.GateStatus,
                        containerNumber: visit.ContainerNumber,
                        source: auditSource));
                }
                else if (!string.Equals(prevStatusBeforeEvent, visit.GateStatus, StringComparison.OrdinalIgnoreCase))
                {
                    var auditSource = isManual ? "MANUAL_ENTRY" : "CAMERA";
                    string actorName;
                    try
                    {
                        actorName = requestContext.GetUserName();
                    }
                    catch
                    {
                        actorName = ctx.UserId.ToString();
                    }

                    visits.AddAudit(VisitAudit.Create(
                        ctx.ClientId,
                        ctx.SiteId,
                        visit.Id,
                        ctx.UserId,
                        actorName,
                        "STATUS_CHANGED",
                        null,
                        JsonSerializer.Serialize(new[]
                        {
                            new { field = "Status", oldValue = prevStatusBeforeEvent, newValue = visit.GateStatus }
                        }),
                        now,
                        previousStatus: prevStatusBeforeEvent,
                        newStatus: visit.GateStatus,
                        containerNumber: visit.ContainerNumber,
                        source: auditSource));
                }

                await unitOfWork.SaveChangesAsync(ct);
                visits.InvalidateSiteCache(ctx.ClientId, ctx.SiteId);
                inventory?.InvalidateDwellCache(ctx.ClientId, ctx.SiteId);

                if (inventory is not null)
                {
                    var affectedContainers = request.Containers
                        .Select(x => NormalizeIdentifier(x.ContainerNumber))
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray();

                    if (affectedContainers.Length > 0)
                    {
                        try
                        {
                            await inventory.RefreshContainerCurrentAsync(ctx.ClientId, ctx.SiteId, affectedContainers, ct);
                        }
                        catch
                        {
                            // Best-effort read-model refresh; next read will self-heal.
                        }
                    }
                }

                if (eventType == GateEventType.GateOut)
                {
                    var gateOutContainers = request.Containers
                        .Select(x => NormalizeIdentifier(x.ContainerNumber))
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Distinct()
                        .ToArray();

                    if (inventory is not null && gateOutContainers.Length > 0)
                    {
                        try
                        {
                            string actorName;
                            try
                            {
                                actorName = requestContext.GetUserName();
                            }
                            catch
                            {
                                actorName = ctx.UserId.ToString();
                            }

                            await inventory.MarkContainersGatedOutAsync(
                                ctx.ClientId,
                                ctx.SiteId,
                                gateOutContainers,
                                request.CapturedAt,
                                sourceEventId,
                                actorName,
                                ct);
                        }
                        catch (Exception ex)
                        {
                            serviceProvider?.GetService<ILogger<CreateGateEventHandler>>()?.LogWarning(
                                ex,
                                "Failed to mark inventory containers as Gate Out for event {SourceEventId}.",
                                sourceEventId);
                        }
                    }

                    var yardTaskReader = serviceProvider?.GetService<IYardTaskLocationReader>();
                    if (yardTaskReader is not null)
                    {
                        if (gateOutContainers.Length > 0 || !string.IsNullOrWhiteSpace(visit.VisitNumber))
                        {
                            try
                            {
                                await yardTaskReader.ReleasePlacementsOnGateOutAsync(
                                    ctx.ClientId,
                                    ctx.SiteId,
                                    gateOutContainers,
                                    request.CapturedAt,
                                    sourceEventId,
                                    ct,
                                    visit.VisitNumber);
                            }
                            catch (Exception ex)
                            {
                                serviceProvider?.GetService<ILogger<CreateGateEventHandler>>()?.LogWarning(
                                    ex,
                                    "Failed to release YardOps placements on Gate-Out event {SourceEventId}.",
                                    sourceEventId);
                            }
                        }
                    }
                }

                var taskBatch = eventType == GateEventType.GateIn
                    ? await GateInAutoTaskHelper.ProcessGateInContainersAsync(
                        serviceProvider,
                        requestContext,
                        ctx.ClientId,
                        ctx.SiteId,
                        request.VisitId,
                        request.CapturedAt,
                        sourceEventId,
                        request.Containers
                            .Select(c =>
                            {
                                matchedPassesByContainer.TryGetValue(NormalizeIdentifier(c.ContainerNumber), out var matchedPass);
                                var effectiveSize = !string.IsNullOrWhiteSpace(c.Size) ? c.Size : matchedPass?.ContainerSize;
                                var effectiveType = !string.IsNullOrWhiteSpace(c.ContainerType) ? c.ContainerType : matchedPass?.ContainerType;
                                var effectiveCargoStatus = matchedPass?.CargoStatus ?? (c.Hazardous ? "HAZARDOUS" : null);
                                var effectiveMovementCategory = matchedPass?.MovementCategory ?? c.ImportType;
                                var effectiveSpecialHandling = matchedPass?.SpecialHandling ?? (c.Hazardous ? "HAZMAT" : null);

                                return new GateInAutoTaskContainerInput(
                                    c.ContainerNumber,
                                    effectiveSize,
                                    effectiveType,
                                    c.Machine,
                                    c.Notes,
                                    matchedPass?.CycleType,
                                    effectiveCargoStatus,
                                    effectiveMovementCategory,
                                    effectiveSpecialHandling);
                            })
                            .ToArray(),
                        skipIfOpenTaskExists: false,
                        ct)
                    : GateInAutoTaskBatchResult.None;
                var taskStatuses = taskBatch.TaskStatuses;
                var isTaskCreated = taskBatch.IsTaskCreated;
                var taskCreationError = taskBatch.TaskCreationError;

                var createdTaskId = taskStatuses?
                    .Select(t => t.TaskId)
                    .FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));
                if (!string.IsNullOrWhiteSpace(createdTaskId) && string.IsNullOrWhiteSpace(visit.TaskId))
                {
                    visit.SetTaskId(createdTaskId);
                    await unitOfWork.SaveChangesAsync(ct);
                }

                string? alertStatus = null;
                string? alertMessage = null;
                var suggestions = containerStatuses
                    .Where(x => x.Suggestion is not null)
                    .Select(x => x.Suggestion!)
                    .ToList();

                if (!allPassesCreated)
                {
                    if (suggestions.Count > 0)
                    {
                        alertStatus = "ALERT_FUZZY_MATCH_FOUND";
                        var details = suggestions.Select(s =>
                            $"OCR read '{s.OriginalOcrNumber}', but active Gate Pass '{s.GatePassNumber}' exists for '{s.SuggestedContainerNumber}' ({s.SimilarityPercentage:0.#}% match)");
                        alertMessage = $"Alert: Fuzzy match found! {string.Join("; ", details)}.";
                    }
                    else
                    {
                        alertStatus = "ALERT_NO_GATE_PASS";
                        var missingContainers = containerStatuses.Where(x => !x.IsGatePassCreated).Select(x => x.ContainerNumber).ToList();
                        alertMessage = $"Alert: No matching active gate pass found for container(s): {string.Join(", ", missingContainers)}.";
                    }
                }

                await CFS.Gate.Application.Common.Utils.GateEventNotificationHelper.SafeNotifyAsync(
                    serviceProvider,
                    new CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto(
                        ctx.ClientId,
                        ctx.SiteId,
                        eventType == GateEventType.GateIn ? "GATE_IN_CREATED" : "GATE_OUT_CREATED",
                        visit.VisitNumber,
                        gateEvent.Id,
                        GatePassNumber: null,
                        primaryContainer.ContainerNumber,
                        DateTimeOffset.UtcNow),
                    serviceProvider?.GetService<ILogger<CreateGateEventHandler>>(),
                    CancellationToken.None);

                var highRiskAuth = requestContext.GetAuthorizationHeader();
                var highRiskActor = requestContext.GetUserName();
                var hrEventType = eventType == GateEventType.GateIn ? "GATE_IN" : "GATE_OUT";
                var triggeredContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var cItem in request.Containers)
                {
                    if (!string.IsNullOrWhiteSpace(cItem.ContainerNumber) && triggeredContainers.Add(cItem.ContainerNumber.Trim()))
                    {
                        await CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityTriggerService.SafeTriggerAsync(
                            serviceProvider,
                            new CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityEventNotification(
                                ctx.ClientId,
                                ctx.SiteId,
                                cItem.ContainerNumber,
                                hrEventType,
                                $"{hrEventType.Replace('_', ' ')} recorded for visit {visit.VisitNumber}.",
                                highRiskActor,
                                gateEvent.CapturedAt,
                                cItem.Location,
                                highRiskAuth),
                            CancellationToken.None);
                    }

                    if (cItem.DamageFlag && !string.IsNullOrWhiteSpace(cItem.ContainerNumber))
                    {
                        await CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityTriggerService.SafeTriggerAsync(
                            serviceProvider,
                            new CFS.Gate.Application.Inventory.HighRisk.HighRiskActivityEventNotification(
                                ctx.ClientId,
                                ctx.SiteId,
                                cItem.ContainerNumber,
                                "DAMAGE_OR_EXCEPTION",
                                $"Damage flagged during {hrEventType.Replace('_', ' ')} for visit {visit.VisitNumber}.",
                                highRiskActor,
                                gateEvent.CapturedAt,
                                cItem.Location,
                                highRiskAuth),
                            CancellationToken.None);
                    }
                }

                return Map(
                    gateEvent,
                    visit.VisitNumber,
                    allPassesCreated,
                    alertStatus,
                    alertMessage,
                    containerStatuses,
                    suggestions,
                    isTaskCreated,
                    taskCreationError,
                    taskStatuses);
            }
            catch
            {
                foreach (var storageKey in uploadedKeys)
                    await imageStorage.DeleteAsync(storageKey, CancellationToken.None);

                throw;
            }
        }
        catch (DomainRuleException ex)
        {
            throw new ConflictException(ex.Message);
        }
        catch (PersistenceConflictException)
        {
            unitOfWork.ClearTracking();

            var duplicate = await visits.GetEventBySourceIdAsync(
                                ctx.ClientId,
                                ctx.SiteId,
                                sourceEventId,
                                ct)
                            ?? await visits.GetEventAsync(
                                ctx.ClientId,
                                ctx.SiteId,
                                request.VisitId,
                                eventType,
                                ct);

            if (duplicate is not null)
                return Map(duplicate, request.VisitId);

            throw new ConflictException("A concurrent Gate event conflicted with this request. Retry the request.");
        }
    }

    private static string BuildSourceEventId(string deviceId, string visitId, string eventType)
    {
        var raw = $"{deviceId}|{visitId}|{eventType}".ToUpperInvariant();
        return $"AUTO-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))}";
    }

    private static string NormalizeIdentifier(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static GateEventResponse Map(
        GateEvent gateEvent,
        string visitId,
        bool? isGatePassCreated = null,
        string? alertStatus = null,
        string? alertMessage = null,
        IReadOnlyList<ContainerVerificationStatusDto>? containerStatuses = null,
        IReadOnlyList<ContainerFuzzySuggestionDto>? suggestions = null,
        bool? isTaskCreated = null,
        string? taskCreationError = null,
        IReadOnlyList<GateInTaskStatusDto>? taskStatuses = null)
    {
        var effectiveIsCreated = isGatePassCreated ?? gateEvent.IsGatePassCreated ?? false;
        var effectiveAlertStatus = alertStatus ?? (effectiveIsCreated ? null : "ALERT_NO_GATE_PASS");
        var effectiveAlertMessage = alertMessage ?? (effectiveIsCreated ? null : "Alert: No matching active gate pass found for container(s).");

        var effectiveContainerStatuses = containerStatuses ?? gateEvent.Containers
            .Select(c => new ContainerVerificationStatusDto(
                c.DetectedContainerNumber,
                c.IsGatePassCreated ?? effectiveIsCreated))
            .ToArray();

        var effectiveSuggestions = suggestions ?? effectiveContainerStatuses
            .Where(x => x.Suggestion is not null)
            .Select(x => x.Suggestion!)
            .ToArray();

        return new GateEventResponse(
            gateEvent.VisitId,
            visitId,
            gateEvent.Id,
            gateEvent.SourceEventId,
            gateEvent.EventType == GateEventType.GateIn ? "GATE_IN" : "GATE_OUT",
            gateEvent.CapturedAt,
            gateEvent.Images
                .OrderBy(image => image.CapturedAt)
                .Select(image => new ImageSummaryDto(
                    image.Id,
                    image.ImageType.ToString().ToUpperInvariant(),
                    image.CameraId,
                    image.CapturedAt,
                    image.ImageUrl,
                    image.SizeBytes,
                    image.Width,
                    image.Height))
                .ToArray(),
            effectiveIsCreated,
            effectiveAlertStatus,
            effectiveAlertMessage,
            effectiveContainerStatuses,
            effectiveSuggestions,
            isTaskCreated,
            taskCreationError,
            taskStatuses);
    }
}
