namespace CFS.Gate.Domain.Entities;

public sealed class GateCommandInbox
{
    private GateCommandInbox() { }

    public string MessageId { get; private set; } = null!;
    public string? CorrelationId { get; private set; }
    public string? Subject { get; private set; }
    public DateTimeOffset ProcessedAt { get; private set; }

    public static GateCommandInbox Create(string messageId, string? correlationId, string? subject, DateTimeOffset processedAt)
    {
        if (string.IsNullOrWhiteSpace(messageId))
        {
            throw new ArgumentException("MessageId cannot be empty.", nameof(messageId));
        }

        return new GateCommandInbox
        {
            MessageId = messageId.Trim(),
            CorrelationId = correlationId?.Trim(),
            Subject = subject?.Trim(),
            ProcessedAt = processedAt
        };
    }

    public static GateCommandInbox Create(string messageId, string? subject, DateTimeOffset processedAt) =>
        Create(messageId, null, subject, processedAt);
}
