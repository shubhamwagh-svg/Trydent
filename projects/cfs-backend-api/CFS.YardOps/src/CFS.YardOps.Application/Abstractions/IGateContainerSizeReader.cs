namespace CFS.YardOps.Application.Abstractions;

public sealed record GateContainerSizeResult(string RawSize, string Source);

/// <summary>
/// Read-only lookup against CFS.Gate (gate_passes / visit_containers / visits) for authoritative container size.
/// </summary>
public interface IGateContainerSizeReader
{
    Task<GateContainerSizeResult?> GetAuthoritativeSizeAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        CancellationToken ct = default);
}

public sealed class NullGateContainerSizeReader : IGateContainerSizeReader
{
    public static readonly NullGateContainerSizeReader Instance = new();

    public Task<GateContainerSizeResult?> GetAuthoritativeSizeAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        CancellationToken ct = default)
        => Task.FromResult<GateContainerSizeResult?>(null);
}
