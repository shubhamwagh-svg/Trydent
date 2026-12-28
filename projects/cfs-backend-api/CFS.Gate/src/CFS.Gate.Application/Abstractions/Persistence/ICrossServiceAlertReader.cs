using CFS.Gate.Application.Inventory.Models;

namespace CFS.Gate.Application.Abstractions.Persistence;

/// <summary>
/// Read-only reader that fetches real container alerts raised by the CFS.Alerts service.
/// </summary>
public interface ICrossServiceAlertReader
{
    Task<IReadOnlyList<ContainerAlertDto>> GetContainerAlertsAsync(
        Guid clientId,
        Guid siteId,
        string containerNo,
        CancellationToken ct);

    Task<int> GetActiveAlertCountAsync(
        Guid clientId,
        Guid siteId,
        DateTimeOffset? windowStart,
        DateTimeOffset? windowEnd,
        CancellationToken ct) => Task.FromResult(0);
}
