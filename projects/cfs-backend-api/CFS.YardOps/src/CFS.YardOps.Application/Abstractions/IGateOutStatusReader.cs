namespace CFS.YardOps.Application.Abstractions;

public sealed record GateOutStatusResult(
    IReadOnlySet<string> DepartedVisitIds,
    IReadOnlyDictionary<string, DateTimeOffset> LatestGateOutByContainer)
{
    public static readonly GateOutStatusResult Empty = new(
        new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase));
}

/// <summary>
/// Read-only lookup against CFS.Gate (visits / visit_containers / gate_events) to determine
/// which containers or visits have already completed Gate-Out.
/// </summary>
public interface IGateOutStatusReader
{
    Task<GateOutStatusResult> GetGateOutStatusAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> containerNumbers,
        IReadOnlyCollection<string> visitIds,
        CancellationToken ct = default);
}

public sealed class NullGateOutStatusReader : IGateOutStatusReader
{
    public static readonly NullGateOutStatusReader Instance = new();

    public Task<GateOutStatusResult> GetGateOutStatusAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> containerNumbers,
        IReadOnlyCollection<string> visitIds,
        CancellationToken ct = default)
        => Task.FromResult(GateOutStatusResult.Empty);
}
