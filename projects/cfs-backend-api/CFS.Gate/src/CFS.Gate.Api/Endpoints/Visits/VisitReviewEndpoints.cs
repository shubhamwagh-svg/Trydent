using CFS.Gate.Api.Endpoints.Common;
using CFS.Gate.Application.Visits.Command;
using CFS.Gate.Application.Visits.Dto;
using FastEndpoints;
using MediatR;

namespace CFS.Gate.Api.Endpoints.Visits;

public sealed class CorrectVisitRequest : TenantScopedRequest
{
    public string VisitId { get; set; } = string.Empty;
    public string? ContainerNumber { get; set; }
    public string? Size { get; set; }
    public string? TruckNumber { get; set; }
    public string? SealNo { get; set; }
    public string? Notes { get; set; }
    public string? Status { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public IReadOnlyList<VisitChangeItemInput>? Changes { get; set; }
}

public sealed class CorrectVisitEndpoint(ISender sender) : Endpoint<CorrectVisitRequest, GetVisitResponse>
{
    public override void Configure()
    {
        Patch("gate/visits/{VisitId}");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Save manual correction on a Gate visit";
            s.Description = "Updates container number, truck number, size, seal number, and audit notes on an existing Gate visit.";
        });
    }

    public override async Task HandleAsync(CorrectVisitRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new CorrectVisitCommand(
            req.VisitId,
            req.ContainerNumber,
            req.Size,
            req.TruckNumber,
            req.SealNo,
            req.Notes,
            req.Status,
            req.UpdatedBy,
            req.UpdatedAt,
            req.Changes), ct);

        await Send.OkAsync(MapResponse(result), ct);
    }

    internal static GetVisitResponse MapResponse(VisitDetailsDto item)
    {
        var events = item.Events.Select(e => new GetVisitEventDto(
            e.Id,
            e.SourceEventId,
            e.EventType,
            e.DeviceId,
            e.CapturedAt,
            e.ReceivedAt,
            e.CreatedByUserId,
            e.DetectedContainerNumber,
            e.DetectedContainerConfidence,
            e.DetectedContainerSize,
            e.DetectedTruckNumber,
            e.DetectedTruckConfidence,
            e.Images.Select(i => new GetVisitImageDto(
                i.Id,
                i.ImageType,
                i.CameraId,
                i.CapturedAt,
                i.ImageUrl,
                i.SizeBytes,
                i.Width,
                i.Height)).ToArray(),
            e.GateStatus
        )).ToArray();

        var containers = item.Containers.Select(c => new GetVisitContainerDto(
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
            c.Notes
        )).ToArray();

        return new GetVisitResponse(
            item.Id,
            item.VisitId,
            item.ContainerNumber,
            item.ContainerConfidence,
            item.ContainerSize,
            item.TruckNumber,
            item.TruckConfidence,
            item.DriverName,
            item.DriverId,
            item.Status,
            item.ArrivedAt,
            item.DepartedAt,
            item.CreatedAt,
            item.UpdatedAt,
            events,
            containers,
            item.Source,
            item.BookingNo,
            item.DocsStatus,
            item.TaskId,
            item.GatePassNo,
            item.ReviewStatus,
            item.ReviewNotes,
            item.ReviewedByUserId,
            item.ReviewedAt,
            item.SealNo,
            item.Notes,
            item.Location,
            item.GateType,
            item.ContainerType,
            item.ImportType,
            item.IgmNumber,
            item.ItemNumber,
            item.Hazardous,
            item.OnHold,
            item.Buffer,
            item.Machine,
            item.TrailerNumber,
            item.DamageFlag,
            item.LastEditedByUserId,
            item.LastEditedByUserName,
            item.LastEditedAt,
            item.Audits,
            item.GateStatus,
            item.ReviewedByUserName,
            item.Exceptions,
            item.DriverMobile,
            item.Transporter,
            item.ExpectedContainerNumber,
            item.ExpectedTruckNumber);
    }
}

public sealed class CorrectVisitAlternativeEndpoint(ISender sender) : Endpoint<CorrectVisitRequest, GetVisitResponse>
{
    public override void Configure()
    {
        Post("gate/visits/{VisitId}/corrections");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Save manual correction on a Gate visit (POST alternative)";
            s.Description = "Alternative POST route for clients or proxies unable to send HTTP PATCH.";
        });
    }

    public override async Task HandleAsync(CorrectVisitRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new CorrectVisitCommand(
            req.VisitId,
            req.ContainerNumber,
            req.Size,
            req.TruckNumber,
            req.SealNo,
            req.Notes,
            req.Status,
            req.UpdatedBy,
            req.UpdatedAt,
            req.Changes), ct);

        await Send.OkAsync(CorrectVisitEndpoint.MapResponse(result), ct);
    }
}

public sealed class ApproveVisitRequest : TenantScopedRequest
{
    public string VisitId { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string? Status { get; set; }
    public string? PreviousStatus { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? ContainerNumber { get; set; }
}

public sealed class ApproveVisitEndpoint(ISender sender) : Endpoint<ApproveVisitRequest, GetVisitResponse>
{
    public override void Configure()
    {
        Post("gate/visits/{VisitId}/approve");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Approve Gate arrival / visit";
            s.Description = "Marks the visit review status as Approved with the reviewer's user ID and timestamp.";
        });
    }

    public override async Task HandleAsync(ApproveVisitRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new ApproveVisitCommand(
            req.VisitId,
            req.Notes,
            req.Status,
            req.PreviousStatus,
            req.UpdatedBy,
            req.UpdatedAt,
            req.ContainerNumber), ct);
        await Send.OkAsync(CorrectVisitEndpoint.MapResponse(result), ct);
    }
}

public sealed class RejectVisitRequest : TenantScopedRequest
{
    public string VisitId { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

public sealed class RejectVisitEndpoint(ISender sender) : Endpoint<RejectVisitRequest, GetVisitResponse>
{
    public override void Configure()
    {
        Post("gate/visits/{VisitId}/reject");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Reject Gate arrival / visit";
            s.Description = "Marks the visit review status as Rejected with the specified reason.";
        });
    }

    public override async Task HandleAsync(RejectVisitRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new RejectVisitCommand(req.VisitId, req.Reason), ct);
        await Send.OkAsync(CorrectVisitEndpoint.MapResponse(result), ct);
    }
}

public sealed class FlagVisitRequest : TenantScopedRequest
{
    public string VisitId { get; set; } = string.Empty;
    public string? Notes { get; set; }
}

public sealed class FlagVisitEndpoint(ISender sender) : Endpoint<FlagVisitRequest, GetVisitResponse>
{
    public override void Configure()
    {
        Post("gate/visits/{VisitId}/flag");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Flag Gate arrival / visit for inspection";
            s.Description = "Marks the visit review status as Flagged for further physical or documentary inspection.";
        });
    }

    public override async Task HandleAsync(FlagVisitRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new FlagVisitCommand(req.VisitId, req.Notes), ct);
        await Send.OkAsync(CorrectVisitEndpoint.MapResponse(result), ct);
    }
}

public sealed class BulkApproveVisitsRequest : TenantScopedRequest
{
    public IReadOnlyList<string> VisitIds { get; set; } = [];
    public string? Notes { get; set; }
    public string? Status { get; set; }
    public string? PreviousStatus { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public string? ContainerNumber { get; set; }
}

public sealed class BulkApproveVisitsEndpoint(ISender sender) : Endpoint<BulkApproveVisitsRequest, BulkApproveVisitsResultDto>
{
    public override void Configure()
    {
        Post("gate/visits/bulk-approve");
        AuthSchemes("Bearer");
        Policies("gate-events.manage|gate.events.create");
        Tags("Visits");
        Summary(s =>
        {
            s.Summary = "Bulk approve selected Gate visits";
            s.Description = "Approves a collection of Gate visits in a single transactional request.";
        });
    }

    public override async Task HandleAsync(BulkApproveVisitsRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new BulkApproveVisitsCommand(
            req.VisitIds,
            req.Notes,
            req.Status,
            req.PreviousStatus,
            req.UpdatedBy,
            req.UpdatedAt,
            req.ContainerNumber), ct);
        await Send.OkAsync(result, ct);
    }
}

