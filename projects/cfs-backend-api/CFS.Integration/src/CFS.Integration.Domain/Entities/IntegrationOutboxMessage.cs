namespace CFS.Integration.Domain.Entities;

public sealed class IntegrationOutboxMessage
{
    private IntegrationOutboxMessage() { }

    public Guid Id { get; private set; }
    public string Destination { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string MessageId { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public string CorrelationId { get; private set; } = string.Empty;
    public int AttemptCount { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public string? LastError { get; private set; }

    public static IntegrationOutboxMessage Create(
        string destination, string subject, string messageId,
        string payloadJson, string correlationId, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            Destination = destination,
            Subject = subject,
            MessageId = messageId,
            PayloadJson = payloadJson,
            CorrelationId = correlationId,
            CreatedAt = now,
            NextAttemptAt = now
        };

    public void MarkPublished(DateTimeOffset now) { PublishedAt = now; NextAttemptAt = null; LastError = null; }
    public void MarkFailed(string error, DateTimeOffset nextAttemptAt)
    {
        AttemptCount++;
        LastError = error;
        NextAttemptAt = nextAttemptAt;
    }
}
