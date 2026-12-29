using CFS.Integration.Domain.Enums;

namespace CFS.Integration.Domain.Entities;

public sealed class WebhookDelivery
{
    private WebhookDelivery() { }

    public Guid Id { get; private set; }
    public Guid OutboundEventId { get; private set; }
    public Guid PartnerId { get; private set; }
    public string EventId { get; private set; } = string.Empty;
    public string EventType { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public WebhookDeliveryStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? LastAttemptAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    public int? LastHttpStatus { get; private set; }
    public string? LastError { get; private set; }

    public static WebhookDelivery Create(
        Guid outboundEventId, Guid partnerId, string eventId, string eventType,
        string payloadJson, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            OutboundEventId = outboundEventId,
            PartnerId = partnerId,
            EventId = eventId,
            EventType = eventType.Trim().ToLowerInvariant(),
            PayloadJson = payloadJson,
            Status = WebhookDeliveryStatus.Pending,
            CreatedAt = now,
            NextAttemptAt = now
        };

    public void MarkProcessing(DateTimeOffset now)
    {
        Status = WebhookDeliveryStatus.Processing;
        LastAttemptAt = now;
    }

    public void MarkDelivered(int httpStatus, DateTimeOffset now)
    {
        AttemptCount++;
        Status = WebhookDeliveryStatus.Delivered;
        LastHttpStatus = httpStatus;
        LastError = null;
        LastAttemptAt = now;
        DeliveredAt = now;
    }

    public void ScheduleRetry(int? httpStatus, string error, DateTimeOffset now, DateTimeOffset nextAttemptAt)
    {
        AttemptCount++;
        Status = WebhookDeliveryStatus.RetryScheduled;
        LastHttpStatus = httpStatus;
        LastError = error;
        LastAttemptAt = now;
        NextAttemptAt = nextAttemptAt;
    }

    public void MarkPermanentFailure(int? httpStatus, string error, DateTimeOffset now)
    {
        AttemptCount++;
        Status = WebhookDeliveryStatus.FailedPermanent;
        LastHttpStatus = httpStatus;
        LastError = error;
        LastAttemptAt = now;
    }

    public void Requeue(DateTimeOffset now)
    {
        Status = WebhookDeliveryStatus.Pending;
        NextAttemptAt = now;
        LastError = null;
    }
}
