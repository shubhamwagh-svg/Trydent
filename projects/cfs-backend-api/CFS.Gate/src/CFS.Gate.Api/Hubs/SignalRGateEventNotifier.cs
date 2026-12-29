using CFS.Gate.Application.Abstractions.Services;
using Microsoft.AspNetCore.SignalR;

namespace CFS.Gate.Api.Hubs;

public sealed class SignalRGateEventNotifier(
    IHubContext<GateUpdatesHub> hub) : IGateEventNotifier
{
    public Task NotifyGateEventChangedAsync(GateEventNotificationDto notification, CancellationToken ct = default) =>
        hub.Clients
            .Group(GateUpdatesHub.SiteGroup(notification.ClientId, notification.SiteId))
            .SendAsync("GateEventChanged", notification, ct);
}
