using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.DTOs;
using Microsoft.AspNetCore.SignalR;

namespace CFS.Alerts.Api.Hubs;

public sealed class SignalRAlertRealtimeDispatcher(IHubContext<AlertsHub> hubContext) : IAlertRealtimeDispatcher
{
    public const string AlertRaisedMethod = "AlertRaised";
    public const string AlertUpdatedMethod = "AlertUpdated";
    public const string DeviceStatusChangedMethod = "DeviceStatusChanged";

    public Task DispatchAlertRaisedAsync(AlertRealtimeEventDto payload, CancellationToken ct = default)
    {
        var groups = BuildAlertGroups(payload.ClientId, payload.SiteId, payload.Alert);
        return hubContext.Clients.Groups(groups).SendAsync(AlertRaisedMethod, payload.Alert, ct);
    }

    public Task DispatchAlertUpdatedAsync(AlertRealtimeEventDto payload, CancellationToken ct = default)
    {
        var groups = BuildAlertGroups(payload.ClientId, payload.SiteId, payload.Alert);
        return hubContext.Clients.Groups(groups).SendAsync(AlertUpdatedMethod, payload.Alert, ct);
    }

    public Task DispatchDeviceStatusChangedAsync(DeviceStatusChangedEventDto payload, CancellationToken ct = default)
    {
        var groups = new List<string>(2)
        {
            AlertsHub.SiteGroup(payload.ClientId, payload.SiteId)
        };
        if (!string.IsNullOrWhiteSpace(payload.Device.GateOrEquipment))
        {
            groups.Add(AlertsHub.EquipmentGroup(payload.ClientId, payload.SiteId, payload.Device.GateOrEquipment));
        }

        return hubContext.Clients.Groups(groups).SendAsync(DeviceStatusChangedMethod, payload, ct);
    }

    public static IReadOnlyList<string> BuildAlertGroups(Guid clientId, Guid siteId, AlertDto alert)
    {
        var groups = new List<string>(4)
        {
            AlertsHub.SiteGroup(clientId, siteId)
        };

        if (!string.IsNullOrWhiteSpace(alert.OperatorId))
        {
            groups.Add(AlertsHub.OperatorGroup(clientId, siteId, alert.OperatorId));
        }

        if (!string.IsNullOrWhiteSpace(alert.EquipmentId))
        {
            groups.Add(AlertsHub.EquipmentGroup(clientId, siteId, alert.EquipmentId));
        }

        if (!string.IsNullOrWhiteSpace(alert.TaskId))
        {
            groups.Add(AlertsHub.TaskGroup(clientId, siteId, alert.TaskId));
        }

        return groups;
    }
}
