namespace CFS.Integration.Domain.Entities;

public sealed class OutboundEvent
{
    private OutboundEvent() { }

    public Guid Id { get; private set; }
    public string EventId { get; private set; } = string.Empty;
    public string EventType { get; private set; } = string.Empty;
    public Guid? ClientId { get; private set; }
    public Guid? SiteId { get; private set; }
    public string PayloadJson { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }

    public static OutboundEvent Create(
        string eventId, string eventType, Guid? clientId, Guid? siteId,
        string payloadJson, DateTimeOffset occurredAt, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            EventId = eventId,
            EventType = eventType.Trim().ToLowerInvariant(),
            ClientId = clientId,
            SiteId = siteId,
            PayloadJson = payloadJson,
            OccurredAt = occurredAt,
            ReceivedAt = now
        };
}
