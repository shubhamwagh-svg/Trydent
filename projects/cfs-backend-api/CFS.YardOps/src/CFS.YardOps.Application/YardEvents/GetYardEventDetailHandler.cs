using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.YardEvents;

public sealed class GetYardEventDetailHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor requestContext) : IRequestHandler<GetYardEventDetailQuery, YardEventDetailDto>
{
    public async Task<YardEventDetailDto> Handle(GetYardEventDetailQuery request, CancellationToken ct)
    {
        var identifier = YardEventMetadataHelper.NormalizeOptional(request.Identifier)
            ?? throw new BadRequestException("Event or task identifier is required.");

        var ctx = requestContext.GetRequiredContext();
        var normalizedUpper = identifier.ToUpperInvariant();

        string matchedBy;
        YardEvent? primaryEvent = null;
        YardTask? linkedTask = null;
        List<YardEvent> relatedEvents = [];

        if (Guid.TryParse(identifier, out var eventId))
        {
            primaryEvent = await db.YardEvents
                .AsNoTracking()
                .Include(x => x.Images)
                .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId
                                       && x.SiteId == ctx.SiteId
                                       && x.Id == eventId, ct);

            if (primaryEvent is null)
            {
                throw new NotFoundException($"No yard event found for identifier '{identifier}'.");
            }

            matchedBy = "EVENT_ID";
            if (!string.IsNullOrWhiteSpace(primaryEvent.TaskId))
            {
                var taskIdUpper = primaryEvent.TaskId.Trim().ToUpperInvariant();
                linkedTask = await LoadTaskAsync(ctx.ClientId, ctx.SiteId, taskIdUpper, ct);
                relatedEvents = await LoadTaskEventsAsync(ctx.ClientId, ctx.SiteId, taskIdUpper, ct);
            }

            if (relatedEvents.Count == 0)
            {
                relatedEvents = [primaryEvent];
            }
        }
        else
        {
            linkedTask = await LoadTaskAsync(ctx.ClientId, ctx.SiteId, normalizedUpper, ct);
            var taskEvents = await LoadTaskEventsAsync(ctx.ClientId, ctx.SiteId, normalizedUpper, ct);

            if (linkedTask is not null || taskEvents.Count > 0)
            {
                matchedBy = "TASK_ID";
                relatedEvents = taskEvents;
                primaryEvent = SelectPrimaryEvent(taskEvents);
            }
            else
            {
                primaryEvent = await db.YardEvents
                    .AsNoTracking()
                    .Include(x => x.Images)
                    .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId
                                           && x.SiteId == ctx.SiteId
                                           && x.SourceEventId.ToUpper() == normalizedUpper, ct);

                if (primaryEvent is null)
                {
                    throw new NotFoundException($"No yard event or task found for identifier '{identifier}'.");
                }

                matchedBy = "SOURCE_EVENT_ID";
                if (!string.IsNullOrWhiteSpace(primaryEvent.TaskId))
                {
                    var taskIdUpper = primaryEvent.TaskId.Trim().ToUpperInvariant();
                    linkedTask = await LoadTaskAsync(ctx.ClientId, ctx.SiteId, taskIdUpper, ct);
                    relatedEvents = await LoadTaskEventsAsync(ctx.ClientId, ctx.SiteId, taskIdUpper, ct);
                }

                if (relatedEvents.Count == 0)
                {
                    relatedEvents = [primaryEvent];
                }
            }
        }

        ContainerPlacement? placement = null;
        var placementId = primaryEvent?.PlacementId
            ?? relatedEvents.LastOrDefault(x => x.PlacementId.HasValue)?.PlacementId;
        if (placementId.HasValue)
        {
            placement = await db.ContainerPlacements
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ClientId == ctx.ClientId
                                       && x.SiteId == ctx.SiteId
                                       && x.Id == placementId.Value, ct);
        }

        var eventDtos = relatedEvents
            .Select(YardEventDtoMapper.MapToDto)
            .ToList();

        var primaryEventDto = primaryEvent is null
            ? null
            : eventDtos.FirstOrDefault(x => x.Id == primaryEvent.Id) ?? YardEventDtoMapper.MapToDto(primaryEvent);

        var flattenedImages = eventDtos
            .SelectMany(ev => ev.Images.Select(img => new YardEventDetailImageDto(
                img.Id,
                ev.Id,
                ev.EventStatus,
                img.ImageType,
                img.CameraId,
                img.CapturedAt,
                img.Url,
                img.ContentType,
                img.SizeBytes)))
            .ToList();

        var taskSummary = linkedTask is null
            ? null
            : new YardEventTaskSummaryDto(
                linkedTask.Id,
                linkedTask.Type.ToString(),
                linkedTask.Priority.ToString(),
                linkedTask.Status.ToString(),
                linkedTask.ContainerNo,
                linkedTask.ContainerSize,
                linkedTask.ContainerType,
                linkedTask.IsoCode,
                linkedTask.Cycle,
                linkedTask.Source,
                linkedTask.Destination,
                linkedTask.EquipmentId,
                linkedTask.OperatorId,
                linkedTask.OperatorName,
                linkedTask.CreatedAt,
                linkedTask.CreatedBy,
                linkedTask.UpdatedAt,
                linkedTask.CompletedAt,
                linkedTask.Due,
                linkedTask.GroupId,
                linkedTask.AiScore,
                linkedTask.Notes);

        var placementSummary = placement is null
            ? null
            : new YardEventPlacementSummaryDto(
                placement.Id,
                placement.ContainerNumber,
                placement.Size == ContainerSize.Ft20 ? "20FT" : "40FT",
                placement.ParkingSpotId,
                placement.ParkingLocation,
                placement.Bay,
                placement.LogicalStackNumber,
                placement.RowCode,
                placement.Tier,
                placement.Position,
                placement.PlacedAt,
                placement.RemovedAt,
                placement.RemovedByEventId,
                placement.IsActive);

        return new YardEventDetailDto(
            identifier,
            matchedBy,
            primaryEventDto,
            taskSummary,
            placementSummary,
            eventDtos,
            flattenedImages);
    }

    private Task<YardTask?> LoadTaskAsync(Guid clientId, Guid siteId, string normalizedTaskIdUpper, CancellationToken ct)
        => db.Tasks
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.ClientId == clientId
                                   && x.SiteId == siteId
                                   && !x.IsDeleted
                                   && x.Id.ToUpper() == normalizedTaskIdUpper, ct);

    private Task<List<YardEvent>> LoadTaskEventsAsync(Guid clientId, Guid siteId, string normalizedTaskIdUpper, CancellationToken ct)
        => db.YardEvents
            .AsNoTracking()
            .Include(x => x.Images)
            .Where(x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && x.TaskId != null
                     && x.TaskId.ToUpper() == normalizedTaskIdUpper)
            .OrderBy(x => x.EventTimestamp)
            .ThenBy(x => x.CreatedAt)
            .ToListAsync(ct);

    private static YardEvent? SelectPrimaryEvent(IReadOnlyList<YardEvent> events)
        => events.LastOrDefault(x => x.EventStatus == YardEventStatus.Drop)
            ?? events.LastOrDefault();
}
