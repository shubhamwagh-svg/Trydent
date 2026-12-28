namespace CFS.Integration.Infrastructure.Webhooks;
public sealed record WebhookSendResult(int? StatusCode, long DurationMs, string? Error);
