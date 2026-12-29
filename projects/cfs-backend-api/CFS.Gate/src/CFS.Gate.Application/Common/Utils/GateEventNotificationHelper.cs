using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CFS.Gate.Application.Common.Utils;

public static class GateEventNotificationHelper
{
    public static async Task SafeNotifyAsync(
        IServiceProvider? serviceProvider,
        GateEventNotificationDto notification,
        ILogger? logger = null,
        CancellationToken ct = default)
    {
        try
        {
            var invRepo = serviceProvider?.GetService<IInventoryRepository>();
            if (invRepo is not null)
            {
                invRepo.InvalidateDwellCache(notification.ClientId, notification.SiteId);
                if (!string.IsNullOrWhiteSpace(notification.ContainerNumber) &&
                    !notification.Kind.StartsWith("INVENTORY_", StringComparison.Ordinal))
                {
                    await invRepo.RefreshContainerCurrentAsync(
                        notification.ClientId,
                        notification.SiteId,
                        [notification.ContainerNumber],
                        ct);
                }
            }
            serviceProvider?.GetService<IVisitRepository>()?.InvalidateSiteCache(notification.ClientId, notification.SiteId);
        }
        catch
        {
            // Cache invalidation is best-effort.
        }

        var notifier = serviceProvider?.GetService<IGateEventNotifier>();
        if (notifier is null)
        {
            return;
        }

        try
        {
            await notifier.NotifyGateEventChangedAsync(notification, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger?.LogWarning(
                ex,
                "Failed to dispatch Gate SignalR notification {Kind} for client {ClientId}, site {SiteId}.",
                notification.Kind,
                notification.ClientId,
                notification.SiteId);
        }
    }
}
