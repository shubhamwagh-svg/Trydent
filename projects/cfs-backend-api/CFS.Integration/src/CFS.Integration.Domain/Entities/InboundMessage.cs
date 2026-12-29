using CFS.Integration.Domain.Enums;

namespace CFS.Integration.Domain.Entities;

public sealed class InboundMessage
{
    private InboundMessage() { }

    public Guid Id { get; private set; }
    public Guid PartnerId { get; private set; }
    public string ExternalMessageId { get; private set; } = string.Empty;
    public string MessageType { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public string PayloadSha256 { get; private set; } = string.Empty;
    public string CorrelationId { get; private set; } = string.Empty;
    public InboundMessageStatus Status { get; private set; }
    public string? Error { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }

    public static InboundMessage Create(
        Guid partnerId, string externalMessageId, string messageType,
        string payloadJson, string payloadSha256, string correlationId, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            PartnerId = partnerId,
            ExternalMessageId = externalMessageId,
            MessageType = messageType,
            PayloadJson = payloadJson,
            PayloadSha256 = payloadSha256,
            CorrelationId = correlationId,
            Status = InboundMessageStatus.Received,
            ReceivedAt = now
        };

    public void MarkAccepted(DateTimeOffset now) { Status = InboundMessageStatus.Accepted; ProcessedAt = now; Error = null; }
    public void MarkRejected(string error, DateTimeOffset now) { Status = InboundMessageStatus.Rejected; Error = error; ProcessedAt = now; }
}
