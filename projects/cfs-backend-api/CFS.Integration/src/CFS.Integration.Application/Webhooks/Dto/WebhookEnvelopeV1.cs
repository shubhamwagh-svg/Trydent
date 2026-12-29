using System.Text.Json;

namespace CFS.Integration.Application.Webhooks.Dto;

public sealed record WebhookEnvelopeV1(
    string Sender,
    string Receiver,
    string EventId,
    string EventType,
    DateTimeOffset OccurredAt,
    Guid? SiteId,
    string? ContainerNumber,
    string? GatePassNumber,
    string? VisitId,
    JsonElement Data);
