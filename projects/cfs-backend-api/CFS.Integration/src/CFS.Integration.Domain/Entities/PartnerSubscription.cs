namespace CFS.Integration.Domain.Entities;

public sealed class PartnerSubscription
{
    private PartnerSubscription() { }
    public Guid Id { get; private set; }
    public Guid PartnerId { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public bool Enabled { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static PartnerSubscription Create(Guid partnerId, string eventType, DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            PartnerId = partnerId,
            EventType = eventType.Trim().ToLowerInvariant(),
            Enabled = true,
            CreatedAt = now
        };
}
