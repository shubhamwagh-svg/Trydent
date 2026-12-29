using CFS.Gate.Application.Inventory.HighRisk;

namespace CFS.Gate.Application.Abstractions.Services;

public sealed record AlertsInternalRaiseRequest(
    Guid ClientId,
    Guid SiteId,
    string Code,
    string Title,
    string Description,
    string LevelOverride,
    string ContainerNo,
    string? Location = null,
    DateTimeOffset? OccurredAt = null,
    string SourceService = "CFS.Gate",
    string? AuthorizationHeader = null);

public sealed record AlertsInternalRaiseResult(
    bool Succeeded,
    Guid? AlertId = null,
    string? AlertNumber = null,
    string? ErrorMessage = null);

public sealed record AlertsInternalEmailRequest(
    Guid ClientId,
    Guid SiteId,
    Guid? AlertId,
    string? AlertNumber,
    string Subject,
    string Body,
    IReadOnlyList<string> Recipients,
    string? AuthorizationHeader = null);

public sealed record AlertsInternalEmailResult(
    bool Succeeded,
    IReadOnlyList<HighRiskRecipientOutcomeDto> Recipients,
    string? ErrorMessage = null);

public interface IAlertsInternalClient
{
    string AppBaseUrl => "https://smartyard.prosperinfotech.com";
    Task<AlertsInternalRaiseResult> RaiseAlertAsync(AlertsInternalRaiseRequest request, CancellationToken ct);
    Task<AlertsInternalEmailResult> SendEmailsAsync(AlertsInternalEmailRequest request, CancellationToken ct);
}

public interface IHighRiskActivityTriggerService
{
    Task NotifyIfHighRiskAsync(HighRiskActivityEventNotification notification, CancellationToken ct = default);
}
