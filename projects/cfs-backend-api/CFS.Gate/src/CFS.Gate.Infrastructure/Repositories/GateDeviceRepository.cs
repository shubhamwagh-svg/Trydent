using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CFS.Gate.Infrastructure.Repositories;

public sealed class GateDeviceRepository(GateDbContext db) : IGateDeviceRepository
{
    public Task<GateDevice?> GetAsync(
        Guid clientId,
        Guid siteId,
        string deviceId,
        CancellationToken cancellationToken) =>
        db.Devices.SingleOrDefaultAsync(
            x => x.ClientId == clientId
                 && x.SiteId == siteId
                 && x.DeviceId == deviceId,
            cancellationToken);

    public async Task<IReadOnlyList<GateDevice>> FindByDeviceIdAsync(
        Guid clientId,
        IReadOnlyCollection<Guid> siteIds,
        string deviceId,
        CancellationToken cancellationToken)
    {
        if (siteIds.Count == 0)
            return [];

        return await db.Devices
            .AsNoTracking()
            .Where(x =>
                x.ClientId == clientId
                && siteIds.Contains(x.SiteId)
                && x.DeviceId == deviceId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<GateDevice>> ListAsync(
        Guid clientId,
        Guid siteId,
        CancellationToken cancellationToken) =>
        await db.Devices
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId)
            .OrderBy(x => x.DeviceId)
            .ToListAsync(cancellationToken);

    public void Add(GateDevice device) => db.Devices.Add(device);
}
