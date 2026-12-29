namespace CFS.YardOps.Application.Abstractions;

public interface IGateArrivalReader
{
    Task<DateTimeOffset?> GetLatestArrivalAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        CancellationToken ct = default);
}

public sealed class NullGateArrivalReader : IGateArrivalReader
{
    public static readonly NullGateArrivalReader Instance = new();

    public Task<DateTimeOffset?> GetLatestArrivalAsync(
        Guid clientId,
        Guid siteId,
        string containerNumber,
        CancellationToken ct = default) =>
        Task.FromResult<DateTimeOffset?>(null);
}
