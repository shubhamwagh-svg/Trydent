using CFS.Gate.Domain.Entities;

namespace CFS.Gate.Application.Abstractions.Persistence;

public interface IGateDeviceRepository
{
    Task<GateDevice?> GetAsync(Guid clientId, Guid siteId, string deviceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<GateDevice>> FindByDeviceIdAsync(
        Guid clientId,
        IReadOnlyCollection<Guid> siteIds,
        string deviceId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<GateDevice>> ListAsync(Guid clientId, Guid siteId, CancellationToken cancellationToken);
    void Add(GateDevice device);
}
