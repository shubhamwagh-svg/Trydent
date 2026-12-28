namespace CFS.YardOps.Application.Abstractions;

public interface IGateHighRiskClient
{
    Task NotifyActivitySafeAsync(
        HighRiskActivityPublishRequest request,
        CancellationToken ct = default);
}

public sealed record HighRiskActivityPublishRequest(
    Guid ClientId,
    Guid SiteId,
    string ContainerNo,
    string EventType,
    string Details,
    string Actor,
    DateTimeOffset? OccurredAt = null,
    string? Location = null,
    string? AuthorizationHeader = null);

public sealed class NullGateHighRiskClient : IGateHighRiskClient
{
    public static readonly NullGateHighRiskClient Instance = new();

    private NullGateHighRiskClient()
    {
    }

    public Task NotifyActivitySafeAsync(HighRiskActivityPublishRequest request, CancellationToken ct = default)
        => Task.CompletedTask;
}
