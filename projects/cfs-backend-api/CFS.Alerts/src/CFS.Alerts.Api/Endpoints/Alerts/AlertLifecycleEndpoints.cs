using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Application.Evaluation;
using CFS.Alerts.Domain.Enums;
using FastEndpoints;
using MediatR;

namespace CFS.Alerts.Api.Endpoints.Alerts;

// ---------------- POST /api/alerts/{id}/acknowledge ----------------
public sealed class AcknowledgeAlertRequest
{
    public string Id { get; set; } = string.Empty;
    public string? Note { get; set; }
}

public sealed class AcknowledgeAlertEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<AcknowledgeAlertRequest, AlertDto>
{
    public override void Configure()
    {
        Post("api/alerts/{id}/acknowledge");
        Policies("alerts.manage|alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Acknowledge an alert";
            s.Description = "Marks the alert as ACKNOWLEDGED and records responsibility.";
        });
    }

    public override async Task HandleAsync(AcknowledgeAlertRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new AcknowledgeAlertCommand(
            c.ClientId, c.SiteId, r.Id, c.UserId, c.UserName, r.Note), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- POST /api/alerts/{id}/assign ----------------
public sealed class AssignAlertRequest
{
    public string Id { get; set; } = string.Empty;
    public string Assignee { get; set; } = string.Empty;
    public string? Note { get; set; }
}

public sealed class AssignAlertEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<AssignAlertRequest, AlertDto>
{
    public override void Configure()
    {
        Post("api/alerts/{id}/assign");
        Policies("alerts.manage");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Assign an alert to a user";
            s.Description = "Assigns ownership and logs an immutable history entry.";
        });
    }

    public override async Task HandleAsync(AssignAlertRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new AssignAlertCommand(
            c.ClientId, c.SiteId, r.Id, r.Assignee, c.UserId, c.UserName, r.Note), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- POST /api/alerts/{id}/notes ----------------
public sealed class AddAlertNoteRequest
{
    public string Id { get; set; } = string.Empty;
    public string? Text { get; set; }
    public IReadOnlyList<string>? Images { get; set; }
    public IReadOnlyList<string>? Documents { get; set; }
}

public sealed class AddAlertNoteEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<AddAlertNoteRequest, AlertDetailDto>
{
    public override void Configure()
    {
        Post("api/alerts/{id}/notes");
        Policies("alerts.manage|alerts.view");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Add investigation note, image URLs, or document URLs";
            s.Description = "Moves alert to IN_PROGRESS and attaches evidence.";
        });
    }

    public override async Task HandleAsync(AddAlertNoteRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new AddAlertNoteCommand(
            c.ClientId, c.SiteId, r.Id, r.Text, r.Images, r.Documents, c.UserId, c.UserName), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- POST /api/alerts/{id}/resolve ----------------
public sealed class ResolveAlertRequest
{
    public string Id { get; set; } = string.Empty;
    public string ActionTaken { get; set; } = string.Empty;
    public string? ClosureReason { get; set; }
    public IReadOnlyList<string>? Images { get; set; }
    public IReadOnlyList<string>? Documents { get; set; }
}

public sealed class ResolveAlertEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<ResolveAlertRequest, AlertDto>
{
    public override void Configure()
    {
        Post("api/alerts/{id}/resolve");
        Policies("alerts.resolve|alerts.manage");
        Tags("Alerts");
        Summary(s =>
        {
            s.Summary = "Resolve and close an alert";
            s.Description = "ActionTaken is mandatory. Closing an alert NEVER releases any associated Regulatory or System Security Hold.";
        });
    }

    public override async Task HandleAsync(ResolveAlertRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new ResolveAlertCommand(
            c.ClientId, c.SiteId, r.Id, r.ActionTaken, r.ClosureReason, r.Images, r.Documents, c.UserId, c.UserName), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- POST /api/alerts/internal/raise ----------------
public sealed class RaiseAlertInternalRequest
{
    public string Code { get; set; } = string.Empty;
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? LevelOverride { get; set; }
    public string? ContainerNo { get; set; }
    public string? TaskId { get; set; }
    public string? YardEventId { get; set; }
    public string? VisitId { get; set; }
    public string? HoldId { get; set; }
    public string? ExpectedValue { get; set; }
    public string? ActualValue { get; set; }
    public string? Location { get; set; }
    public string? Gps { get; set; }
    public DateTimeOffset? OccurredAt { get; set; }
    public string? OperatorId { get; set; }
    public string? EquipmentId { get; set; }
    public string? DeviceId { get; set; }
    public string? UserId { get; set; }
    public string? CustomerName { get; set; }
    public IReadOnlyList<string>? Images { get; set; }
    public IReadOnlyList<string>? Documents { get; set; }
    public string? VerificationSummary { get; set; }
    public string? SourceService { get; set; }
}

public sealed class RaiseAlertInternalEndpoint(ISender sender, IRequestContextAccessor ctx)
    : Endpoint<RaiseAlertInternalRequest, RaiseAlertResult>
{
    public override void Configure()
    {
        Post("api/alerts/internal/raise");
        Policies("alerts.manage|gate-events.manage|gate.events.create|yard-inventory.manage|inventory.write|tasks.manage|yard-events.manage");
        Tags("Alerts Internal");
        Summary(s =>
        {
            s.Summary = "Backend service-to-service endpoint to raise a verified alert";
            s.Description = "Used by CFS.Gate, CFS.YardOps, CFS.Admin, and future modules (Seal/Exam, EIR, LCL, Export, Transit). Not for portal user creation.";
        });
    }

    public override async Task HandleAsync(RaiseAlertInternalRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        AlertLevel? levelOverride = Enum.TryParse<AlertLevel>(r.LevelOverride, true, out var lvl) ? lvl : null;

        var result = await sender.Send(new RaiseAlertCommand(
            c.ClientId, c.SiteId, r.Code, r.Title, r.Description, levelOverride,
            r.ContainerNo, r.TaskId, r.YardEventId, r.VisitId, r.HoldId,
            r.ExpectedValue, r.ActualValue, r.Location, r.Gps, r.OccurredAt,
            r.OperatorId, r.EquipmentId, r.DeviceId, r.UserId, r.CustomerName,
            r.Images, r.Documents, r.VerificationSummary, r.SourceService ?? c.UserName), ct);

        await Send.OkAsync(result, ct);
    }
}

// ---------------- POST /api/alerts/evaluate ----------------
public sealed class EvaluateSiteAlertsEndpoint(ISender sender, IRequestContextAccessor ctx)
    : EndpointWithoutRequest<EvaluationReportDto>
{
    public override void Configure()
    {
        Post("api/alerts/evaluate");
        Policies("alerts.manage");
        Tags("Alerts Internal");
        Summary(s =>
        {
            s.Summary = "Run verified cross-service alert evaluation immediately";
            s.Description = "Evaluates CFS.Gate, CFS.YardOps, CFS.Admin, and Device telemetry for the active client/site and raises/updates verified alerts.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await sender.Send(new EvaluateSiteAlertsCommand(c.ClientId, c.SiteId), ct);
        await Send.OkAsync(result, ct);
    }
}

// ---------------- POST /api/alerts/internal/emails/send ----------------
public sealed class SendInternalEmailsRequest
{
    public Guid? AlertId { get; set; }
    public string? AlertNumber { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public IReadOnlyList<string> Recipients { get; set; } = [];
}

public sealed record InternalEmailRecipientOutcomeDto(
    string Email,
    string Status,
    DateTimeOffset? SentAt,
    string? ErrorMessage);

public sealed record SendInternalEmailsResponse(
    IReadOnlyList<InternalEmailRecipientOutcomeDto> Recipients);

public sealed class SendInternalEmailsEndpoint(
    INotificationSender notificationSender,
    IRequestContextAccessor ctx)
    : Endpoint<SendInternalEmailsRequest, SendInternalEmailsResponse>
{
    public override void Configure()
    {
        Post("api/alerts/internal/emails/send");
        Policies("alerts.manage|gate-events.manage|gate.events.create|yard-inventory.manage|inventory.write|tasks.manage|yard-events.manage");
        Tags("Alerts Internal");
        Summary(s =>
        {
            s.Summary = "Backend service-to-service endpoint to send alert emails";
            s.Description = "Dispatches alert emails via configured SMTP provider and returns per-recipient delivery status.";
        });
    }

    public override async Task HandleAsync(SendInternalEmailsRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var alertId = r.AlertId ?? Guid.NewGuid();
        var alertNumber = string.IsNullOrWhiteSpace(r.AlertNumber) ? "HIGH-RISK" : r.AlertNumber.Trim();
        var subject = (r.Subject ?? string.Empty).Trim();
        var body = r.Body ?? string.Empty;

        var outcomes = new List<InternalEmailRecipientOutcomeDto>();
        var distinctRecipients = (r.Recipients ?? [])
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var email in distinctRecipients)
        {
            var result = await notificationSender.SendAsync(
                new NotificationRequest(alertId, alertNumber, c.ClientId, c.SiteId, "email", email, subject, body),
                ct);

            var delivered = result.Succeeded && string.Equals(result.Status, "SENT", StringComparison.OrdinalIgnoreCase);
            outcomes.Add(new InternalEmailRecipientOutcomeDto(
                email,
                delivered ? "SENT" : "FAILED",
                delivered ? DateTimeOffset.UtcNow : null,
                delivered ? null : (result.ErrorMessage ?? $"Email delivery {result.Status.ToLowerInvariant()}")));
        }

        await Send.OkAsync(new SendInternalEmailsResponse(outcomes), ct);
    }
}
