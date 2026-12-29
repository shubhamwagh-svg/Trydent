using System.Text;
using System.Text.Json;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Domain.Exceptions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CFS.Gate.Application.Inventory.HighRisk;

public sealed record ListHighRiskContainersQuery(
    string? Q,
    string? Category,
    DateTimeOffset? From,
    DateTimeOffset? To,
    bool IncludeInactive,
    int Page,
    int PageSize) : IRequest<HighRiskListResponseDto>;

public sealed record GetHighRiskContainerQuery(
    string ContainerNo,
    bool IncludeInactive = false) : IRequest<HighRiskContainerDto>;

public sealed record GetHighRiskLookupQuery() : IRequest<HighRiskLookupResponseDto>;

public sealed record AddHighRiskContainerCommand(
    string ContainerNo,
    string Category,
    string? Subject,
    IReadOnlyList<string> Emails,
    string? Notes) : IRequest<HighRiskContainerDto>;

public sealed record UpdateHighRiskContainerCommand(
    string ContainerNo,
    string Category,
    string? Subject,
    IReadOnlyList<string> Emails,
    string? Notes) : IRequest<HighRiskContainerDto>;

public sealed record RemoveHighRiskContainerCommand(
    string ContainerNo) : IRequest<Unit>;

public sealed record GetHighRiskContainerLogsQuery(
    string ContainerNo,
    int Page,
    int PageSize) : IRequest<HighRiskLogsResponseDto>;

public sealed record GetHighRiskAlertDeliveriesQuery(
    string? ContainerNo,
    string? Status,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int Page,
    int PageSize) : IRequest<HighRiskAlertDeliveriesResponseDto>;

public sealed class HighRiskQueryAndCommandHandlers(
    IHighRiskContainerRepository repo,
    IRequestContextAccessor ctx) :
    IRequestHandler<ListHighRiskContainersQuery, HighRiskListResponseDto>,
    IRequestHandler<GetHighRiskContainerQuery, HighRiskContainerDto>,
    IRequestHandler<GetHighRiskLookupQuery, HighRiskLookupResponseDto>,
    IRequestHandler<AddHighRiskContainerCommand, HighRiskContainerDto>,
    IRequestHandler<UpdateHighRiskContainerCommand, HighRiskContainerDto>,
    IRequestHandler<RemoveHighRiskContainerCommand, Unit>,
    IRequestHandler<GetHighRiskContainerLogsQuery, HighRiskLogsResponseDto>,
    IRequestHandler<GetHighRiskAlertDeliveriesQuery, HighRiskAlertDeliveriesResponseDto>
{
    public Task<HighRiskListResponseDto> Handle(ListHighRiskContainersQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.ListAsync(
            c.SiteId,
            request.Q,
            request.Category,
            request.From,
            request.To,
            request.IncludeInactive,
            request.Page,
            request.PageSize,
            ct);
    }

    public async Task<HighRiskContainerDto> Handle(GetHighRiskContainerQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        var dto = await repo.GetByContainerNoAsync(c.SiteId, request.ContainerNo, request.IncludeInactive, ct);
        return dto ?? throw new NotFoundException($"Container '{HighRiskConstants.NormalizeContainerNo(request.ContainerNo)}' is not flagged as High Risk.");
    }

    public Task<HighRiskLookupResponseDto> Handle(GetHighRiskLookupQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetLookupAsync(c.SiteId, ct);
    }

    public async Task<HighRiskContainerDto> Handle(AddHighRiskContainerCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        try
        {
            return await repo.AddAsync(
                c.ClientId,
                c.SiteId,
                request.ContainerNo,
                request.Category,
                request.Subject,
                request.Emails,
                request.Notes,
                ctx.GetUserName(),
                ct);
        }
        catch (DomainRuleException ex)
        {
            throw new BadRequestException(ex.Message);
        }
    }

    public async Task<HighRiskContainerDto> Handle(UpdateHighRiskContainerCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        try
        {
            return await repo.UpdateAsync(
                c.ClientId,
                c.SiteId,
                request.ContainerNo,
                request.Category,
                request.Subject,
                request.Emails,
                request.Notes,
                ctx.GetUserName(),
                ct);
        }
        catch (DomainRuleException ex)
        {
            throw new BadRequestException(ex.Message);
        }
    }

    public async Task<Unit> Handle(RemoveHighRiskContainerCommand request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryWrite);
        await repo.RemoveAsync(c.SiteId, request.ContainerNo, ctx.GetUserName(), ct);
        return Unit.Value;
    }

    public Task<HighRiskLogsResponseDto> Handle(GetHighRiskContainerLogsQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetContainerLogsAsync(c.SiteId, request.ContainerNo, request.Page, request.PageSize, ct);
    }

    public Task<HighRiskAlertDeliveriesResponseDto> Handle(GetHighRiskAlertDeliveriesQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext(GatePermissions.InventoryRead);
        return repo.GetAlertDeliveriesAsync(
            c.SiteId,
            request.ContainerNo,
            request.Status,
            request.From,
            request.To,
            request.Page,
            request.PageSize,
            ct);
    }
}

public sealed class HighRiskActivityTriggerService(
    IHighRiskContainerRepository repo,
    IAlertsInternalClient alertsClient,
    ILogger<HighRiskActivityTriggerService>? logger = null) : IHighRiskActivityTriggerService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task NotifyIfHighRiskAsync(HighRiskActivityEventNotification notification, CancellationToken ct = default)
    {
        if (notification.SiteId == Guid.Empty || string.IsNullOrWhiteSpace(notification.ContainerNo))
        {
            return;
        }

        var normalizedContainer = HighRiskConstants.NormalizeContainerNo(notification.ContainerNo);
        if (string.IsNullOrWhiteSpace(normalizedContainer))
        {
            return;
        }

        try
        {
            var active = await repo.GetActiveEntityAsync(notification.SiteId, normalizedContainer, ct);
            if (active is null)
            {
                return;
            }

            IReadOnlyList<string> emails;
            try
            {
                emails = JsonSerializer.Deserialize<List<string>>(active.EmailsJson, JsonOptions) ?? [];
            }
            catch (JsonException)
            {
                emails = [];
            }

            var effectiveClientId = notification.ClientId != Guid.Empty
                ? notification.ClientId
                : (active.ClientId ?? Guid.Empty);
            var eventType = string.IsNullOrWhiteSpace(notification.EventType)
                ? "EVENT"
                : notification.EventType.Trim().ToUpperInvariant();
            var occurredAt = notification.OccurredAt == default
                ? DateTimeOffset.UtcNow
                : notification.OccurredAt.ToUniversalTime();

            var alertTitle = $"High Risk Container {eventType}: {normalizedContainer}";
            var description = BuildAlertDescription(active, notification, eventType, occurredAt);

            AlertsInternalRaiseResult raiseResult;
            try
            {
                raiseResult = await alertsClient.RaiseAlertAsync(
                    new AlertsInternalRaiseRequest(
                        effectiveClientId,
                        notification.SiteId,
                        Code: "HIGH_RISK_CONTAINER_ACTIVITY",
                        Title: alertTitle,
                        Description: description,
                        LevelOverride: "HIGH",
                        ContainerNo: normalizedContainer,
                        Location: notification.Location,
                        OccurredAt: occurredAt,
                        SourceService: "CFS.Gate",
                        AuthorizationHeader: notification.AuthorizationHeader),
                    ct);
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to raise CFS.Alerts record for high risk container {ContainerNo}.", normalizedContainer);
                raiseResult = new AlertsInternalRaiseResult(false, ErrorMessage: ex.Message);
            }

            var subjectLine = $"[HIGH RISK CONTAINER] {normalizedContainer} - {eventType} ({active.Category})";
            var appBase = (alertsClient.AppBaseUrl ?? "https://smartyard.prosperinfotech.com").TrimEnd('/');
            var detailUrl = $"{appBase}/inventory/containers/{Uri.EscapeDataString(normalizedContainer)}";
            var body = BuildEmailHtml(active, notification, eventType, occurredAt, detailUrl);

            IReadOnlyList<HighRiskRecipientOutcomeDto> recipientOutcomes;
            string? topError = raiseResult.Succeeded ? null : raiseResult.ErrorMessage;

            if (emails.Count == 0)
            {
                recipientOutcomes = [];
                topError ??= "No alert recipient emails configured.";
            }
            else
            {
                try
                {
                    var emailResult = await alertsClient.SendEmailsAsync(
                        new AlertsInternalEmailRequest(
                            effectiveClientId,
                            notification.SiteId,
                            raiseResult.AlertId,
                            raiseResult.AlertNumber,
                            subjectLine,
                            body,
                            emails,
                            notification.AuthorizationHeader),
                        ct);

                    recipientOutcomes = emailResult.Recipients.Count > 0
                        ? emailResult.Recipients
                        : emails.Select(e => new HighRiskRecipientOutcomeDto(
                            e,
                            emailResult.Succeeded ? HighRiskConstants.DeliverySent : HighRiskConstants.DeliveryFailed,
                            emailResult.Succeeded ? DateTimeOffset.UtcNow : null,
                            emailResult.ErrorMessage)).ToList();

                    if (!string.IsNullOrWhiteSpace(emailResult.ErrorMessage))
                    {
                        topError = emailResult.ErrorMessage;
                    }
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Failed to dispatch high risk alert email for {ContainerNo}.", normalizedContainer);
                    recipientOutcomes = emails
                        .Select(e => new HighRiskRecipientOutcomeDto(e, HighRiskConstants.DeliveryFailed, null, ex.Message))
                        .ToList();
                    topError = ex.Message;
                }
            }

            var sentCount = recipientOutcomes.Count(r => string.Equals(r.Status, HighRiskConstants.DeliverySent, StringComparison.OrdinalIgnoreCase));
            var failedCount = recipientOutcomes.Count - sentCount;

            string deliveryStatus;
            if (recipientOutcomes.Count == 0 || (sentCount == 0 && failedCount > 0))
            {
                deliveryStatus = HighRiskConstants.DeliveryFailed;
            }
            else if (failedCount > 0)
            {
                deliveryStatus = HighRiskConstants.DeliveryPartial;
            }
            else
            {
                deliveryStatus = HighRiskConstants.DeliverySent;
            }

            var mailSent = sentCount > 0;
            var sentEmailsText = sentCount > 0
                ? $"Email sent to {string.Join(", ", recipientOutcomes.Where(r => r.Status == HighRiskConstants.DeliverySent).Select(r => r.Email))}"
                : $"Email delivery failed{(string.IsNullOrWhiteSpace(topError) ? string.Empty : $" ({topError})")}";

            var logDetails = $"{notification.Details} · {sentEmailsText}";

            await repo.RecordTriggerOutcomeAsync(
                active.Id,
                notification.SiteId,
                normalizedContainer,
                eventType,
                occurredAt,
                deliveryStatus,
                recipientOutcomes,
                topError,
                logDetails,
                mailSent,
                ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Non-fatal error processing High Risk trigger for {ContainerNo}.", normalizedContainer);
        }
    }

    public static async Task SafeTriggerAsync(
        IServiceProvider? serviceProvider,
        HighRiskActivityEventNotification notification,
        CancellationToken ct = default)
    {
        if (serviceProvider is null)
        {
            return;
        }

        var trigger = serviceProvider.GetService<IHighRiskActivityTriggerService>();
        if (trigger is null)
        {
            return;
        }

        await trigger.NotifyIfHighRiskAsync(notification, ct);
    }

    private static string BuildAlertDescription(
        HighRiskContainer hr,
        HighRiskActivityEventNotification n,
        string eventType,
        DateTimeOffset occurredAt)
    {
        var subjectPart = string.IsNullOrWhiteSpace(hr.Subject) ? string.Empty : $" ({hr.Subject})";
        var locPart = string.IsNullOrWhiteSpace(n.Location) ? string.Empty : $" at {n.Location}";
        return $"High Risk ({hr.Category}{subjectPart}): {eventType}{locPart} — {n.Details} [By: {n.Actor} at {occurredAt:O}]";
    }

    private static string BuildEmailHtml(
        HighRiskContainer hr,
        HighRiskActivityEventNotification n,
        string eventType,
        DateTimeOffset occurredAt,
        string detailUrl)
    {
        var sb = new StringBuilder();
        sb.Append("<div style=\"font-family:Segoe UI,Arial,sans-serif;max-width:600px;color:#1f2937;\">");
        sb.Append($"<h2 style=\"color:#b91c1c;margin-bottom:8px;\">High Risk Container Alert: {System.Net.WebUtility.HtmlEncode(hr.ContainerNo)}</h2>");
        sb.Append("<table style=\"border-collapse:collapse;width:100%;margin-top:12px;\">");
        AppendRow(sb, "Container No", hr.ContainerNo);
        AppendRow(sb, "Category", hr.Category);
        if (!string.IsNullOrWhiteSpace(hr.Subject))
            AppendRow(sb, "Subject / Customer", hr.Subject);
        AppendRow(sb, "Event Type", eventType);
        AppendRow(sb, "Timestamp (UTC)", occurredAt.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"));
        if (!string.IsNullOrWhiteSpace(n.Location))
            AppendRow(sb, "Location", n.Location);
        AppendRow(sb, "Actor", n.Actor);
        AppendRow(sb, "Details", n.Details);
        sb.Append("</table>");
        sb.Append($"<p style=\"margin-top:16px;\"><a href=\"{detailUrl}\" style=\"display:inline-block;padding:10px 16px;background:#1d4ed8;color:#ffffff;text-decoration:none;border-radius:6px;\">View Container Details</a></p>");
        sb.Append("</div>");
        return sb.ToString();

        static void AppendRow(StringBuilder b, string label, string value)
        {
            b.Append("<tr>");
            b.Append($"<td style=\"padding:6px 10px;border:1px solid #e5e7eb;font-weight:600;background:#f9fafb;width:160px;\">{System.Net.WebUtility.HtmlEncode(label)}</td>");
            b.Append($"<td style=\"padding:6px 10px;border:1px solid #e5e7eb;\">{System.Net.WebUtility.HtmlEncode(value)}</td>");
            b.Append("</tr>");
        }
    }
}
