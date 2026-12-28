namespace CFS.Integration.Domain.Entities;

public sealed class WebhookAttempt
{
    private WebhookAttempt() { }

    public Guid Id { get; private set; }
    public Guid DeliveryId { get; private set; }
    public int AttemptNumber { get; private set; }
    public DateTimeOffset AttemptedAt { get; private set; }
    public int? HttpStatus { get; private set; }
    public long DurationMs { get; private set; }
    public bool Success { get; private set; }
    public string? Error { get; private set; }

    public static WebhookAttempt Create(
        Guid deliveryId, int attemptNumber, DateTimeOffset attemptedAt,
        int? httpStatus, long durationMs, bool success, string? error) =>
        new()
        {
            Id = Guid.NewGuid(),
            DeliveryId = deliveryId,
            AttemptNumber = attemptNumber,
            AttemptedAt = attemptedAt,
            HttpStatus = httpStatus,
            DurationMs = durationMs,
            Success = success,
            Error = error
        };
}
