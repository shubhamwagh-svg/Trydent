namespace CFS.YardOps.Application.Abstractions;

public sealed record GateActiveHoldInfo(string Type, string Ref);

public interface IGateInventoryHoldReader
{
    Task<GateActiveHoldInfo?> GetFirstActiveHoldAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct = default);
}
