using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Devices.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CFS.Gate.Infrastructure.Repositories;

public sealed class DeviceEventRepository(GateDbContext db) : IDeviceEventRepository
{
    public Task<DeviceEventRecord?> GetByEventIdAsync(
        Guid clientId,
        Guid siteId,
        string eventId,
        CancellationToken cancellationToken) =>
        db.DeviceEvents
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.ClientId == clientId
                     && x.SiteId == siteId
                     && x.EventId == eventId,
                cancellationToken);

    public Task<DeviceEventRecord?> GetLatestForDeviceLocationAsync(
        Guid clientId,
        Guid siteId,
        string deviceId,
        string location,
        CancellationToken cancellationToken) =>
        db.DeviceEvents
            .AsNoTracking()
            .Where(x => x.ClientId == clientId
                        && x.SiteId == siteId
                        && x.DeviceId == deviceId
                        && x.Location == location)
            .OrderByDescending(x => x.Timestamp)
            .ThenByDescending(x => x.ReceivedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<DeviceEventRecord>> GetLatestAsync(
        Guid clientId,
        Guid siteId,
        DeviceEventSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        var query = db.DeviceEvents
            .AsNoTracking()
            .Where(x => x.ClientId == clientId && x.SiteId == siteId);

        if (!string.IsNullOrWhiteSpace(criteria.DeviceId))
        {
            var deviceId = criteria.DeviceId.Trim();
            query = query.Where(x => x.DeviceId == deviceId);
        }

        if (!string.IsNullOrWhiteSpace(criteria.Location))
        {
            var location = criteria.Location.Trim().ToUpperInvariant();
            query = query.Where(x => x.Location == location);
        }

        if (!string.IsNullOrWhiteSpace(criteria.EventId))
        {
            var eventId = criteria.EventId.Trim();
            query = query.Where(x => x.EventId == eventId);
        }

        if (criteria.From.HasValue)
        {
            var fromUtc = criteria.From.Value.ToUniversalTime();
            query = query.Where(x => x.Timestamp >= fromUtc);
        }

        if (criteria.To.HasValue)
        {
            var toUtc = criteria.To.Value.ToUniversalTime();
            query = query.Where(x => x.Timestamp <= toUtc);
        }

        var latestIds = await query
            .GroupBy(x => new { x.DeviceId, x.Location })
            .Select(g => g
                .OrderByDescending(x => x.Timestamp)
                .ThenByDescending(x => x.ReceivedAt)
                .ThenByDescending(x => x.Id)
                .Select(x => x.Id)
                .FirstOrDefault())
            .ToListAsync(cancellationToken);

        latestIds = latestIds.Where(id => id != Guid.Empty).ToList();
        if (latestIds.Count == 0)
        {
            return [];
        }

        return await db.DeviceEvents
            .AsNoTracking()
            .Where(x => latestIds.Contains(x.Id))
            .OrderByDescending(x => x.Timestamp)
            .ThenByDescending(x => x.ReceivedAt)
            .ToListAsync(cancellationToken);
    }

    public void Add(DeviceEventRecord record) => db.DeviceEvents.Add(record);
}
