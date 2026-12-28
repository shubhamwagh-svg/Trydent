namespace CFS.Gate.Application.Abstractions.Services;

public sealed record GateEventNotificationDto(
    Guid ClientId,
    Guid SiteId,
    string Kind,
    string? VisitId,
    Guid? EventId,
    string? GatePassNumber,
    string? ContainerNumber,
    DateTimeOffset OccurredAt);

public interface IGateEventNotifier
{
    Task NotifyGateEventChangedAsync(GateEventNotificationDto notification, CancellationToken ct = default);
}
