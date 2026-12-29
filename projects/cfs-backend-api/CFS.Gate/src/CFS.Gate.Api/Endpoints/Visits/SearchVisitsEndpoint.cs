using CFS.Gate.Application.Visits.Query;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed class SearchVisitsEndpoint(ISender sender) : Endpoint<SearchVisitsRequest, SearchVisitsResponse>
{
    public override void Configure()
    {
        Get("gate/visits");
        AuthSchemes("Bearer");
        Policies("gate-events.view|gate.visits.read");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Search Gate visits with Gate event and image metadata";
            s.Description = "Returns a paged collection for the authenticated site. When eventFrom or eventTo is supplied, filters, counts, sorts (newest capturedAt first), and pages by individual Gate events so cross-day Gate-Outs are included, while also returning visitCount. When only from/to are supplied, preserves visit-creation-date filtering and paging.";
        });
    }

    public override async Task HandleAsync(SearchVisitsRequest request, CancellationToken ct)
    {
        var createdByUserId = request.CreatedByUserId ?? request.UserId;
        var eventType = !string.IsNullOrWhiteSpace(request.EventType) ? request.EventType : request.Direction;
        var result = await sender.Send(
            new SearchVisitsQuery(
                request.VisitNumber,
                request.ContainerNumber,
                request.TruckNumber,
                request.Status,
                request.From,
                request.To,
                request.Page,
                request.PageSize,
                createdByUserId,
                eventType,
                request.IncludeImages ?? false,
                request.EventFrom,
                request.EventTo,
                request.Search,
                request.GateStatus,
                request.Size,
                request.MinConfidence,
                request.MaxConfidence,
                request.ExceptionType,
                request.Sort),
            ct);

        var items = result.Items
            .Select(v => new SearchVisitItemDto(
                v.VisitId,
                v.ContainerNumber,
                v.ContainerConfidence,
                v.ContainerSize,
                v.TruckNumber,
                v.TruckConfidence,
                v.DriverName,
                v.DriverId,
                v.Status,
                v.CreatedAt,
                v.Events.Select(e => new SearchVisitEventDto(
                    e.SourceEventId,
                    e.EventType,
                    e.DeviceId,
                    e.CapturedAt,
                    e.CreatedByUserId,
                    e.DetectedContainerNumber,
                    e.DetectedContainerConfidence,
                    e.DetectedContainerSize,
                    e.DetectedTruckNumber,
                    e.DetectedTruckConfidence,
                    e.Images.Select(i => new SearchVisitImageDto(
                        i.Id,
                        i.ImageType,
                        i.CameraId,
                        i.CapturedAt,
                        i.ImageUrl)).ToArray(),
                    e.GateStatus)).ToArray(),
                v.Containers.Select(c => new GetVisitContainerDto(
                    c.Id,
                    c.ContainerNumber,
                    c.ContainerNumberConfidence,
                    c.Size,
                    c.Position,
                    c.IsoCode,
                    c.Images.Select(i => new GetVisitImageDto(
                        i.Id,
                        i.ImageType,
                        i.CameraId,
                        i.CapturedAt,
                        i.ImageUrl,
                        i.SizeBytes,
                        i.Width,
                        i.Height)).ToArray(),
                    c.Location,
                    c.DamageFlag,
                    c.GateType,
                    c.ContainerType,
                    c.ImportType,
                    c.IgmNumber,
                    c.ItemNumber,
                    c.Hazardous,
                    c.OnHold,
                    c.Buffer,
                    c.Machine,
                    c.TrailerNumber,
                    c.SealNo,
                    c.Notes)).ToArray(),
                v.Source,
                v.BookingNo,
                v.DocsStatus,
                v.TaskId,
                v.GatePassNo,
                v.ReviewStatus,
                v.Location,
                v.GateType,
                v.DamageFlag,
                v.CreatedByUserId,
                v.GateStatus,
                v.ReviewedAt,
                v.ReviewedByUserName,
                v.Exceptions,
                v.DriverMobile,
                v.Transporter))
            .ToArray();

        await Send.OkAsync(new SearchVisitsResponse(items, result.Page, result.PageSize, result.TotalCount, result.VisitCount), ct);
    }
}

