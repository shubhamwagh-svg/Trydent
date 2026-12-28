namespace CFS.YardOps.Application.Abstractions;

/// <summary>
/// Reads open operator alert count for the logged-in stacker operator from CFS.Alerts.
/// </summary>
public interface IOperatorAlertCountReader
{
    Task<int> GetOpenOperatorAlertCountAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> operatorAliases,
        CancellationToken ct = default);
}

public sealed class NullOperatorAlertCountReader : IOperatorAlertCountReader
{
    public static readonly NullOperatorAlertCountReader Instance = new();

    public Task<int> GetOpenOperatorAlertCountAsync(
        Guid clientId,
        Guid siteId,
        IReadOnlyCollection<string> operatorAliases,
        CancellationToken ct = default) => Task.FromResult(0);
}
