using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Devices.Dto;
using CFS.Gate.Domain.Entities;

namespace CFS.Gate.Application.Abstractions.Persistence;

public interface IDeviceEventRepository
{
    Task<DeviceEventRecord?> GetByEventIdAsync(
        Guid clientId,
        Guid siteId,
        string eventId,
        CancellationToken cancellationToken);

    Task<DeviceEventRecord?> GetLatestForDeviceLocationAsync(
        Guid clientId,
        Guid siteId,
        string deviceId,
        string location,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DeviceEventRecord>> GetLatestAsync(
        Guid clientId,
        Guid siteId,
        DeviceEventSearchCriteria criteria,
        CancellationToken cancellationToken);

    void Add(DeviceEventRecord record);
}
