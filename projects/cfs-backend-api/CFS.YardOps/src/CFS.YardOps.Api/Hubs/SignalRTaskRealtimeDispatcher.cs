using CFS.YardOps.Application.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace CFS.YardOps.Api.Hubs;

public sealed class SignalRTaskRealtimeDispatcher(IHubContext<TaskUpdatesHub> hubContext) : ITaskRealtimeDispatcher
{
    public const string ClientMethodName = "TaskStatusUpdated";
    public const string YardEventMethodName = "YardEventCreated";
    public const string EquipmentHealthMethodName = "EquipmentHealthUpdated";

    /// <summary>Every client watching the site gets it (Yard Map, Yard Events, dashboards).</summary>
    public Task DispatchYardEventCreatedAsync(YardEventCreatedNotificationDto notification, CancellationToken ct = default)
        => hubContext.Clients.Group(TaskUpdatesHub.SiteGroup(notification.ClientId, notification.SiteId))
            .SendAsync(YardEventMethodName, notification, ct);

    /// <summary>Sends equipment/sensor health transitions to clients watching the site.</summary>
    public Task DispatchEquipmentHealthChangedAsync(EquipmentHealthNotificationDto notification, CancellationToken ct = default)
        => hubContext.Clients.Group(TaskUpdatesHub.SiteGroup(notification.ClientId, notification.SiteId))
            .SendAsync(EquipmentHealthMethodName, notification, ct);

    public Task DispatchTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default)
    {
        var groups = BuildTargetGroups(notification);
        if (groups.Count == 0)
        {
            return Task.CompletedTask;
        }

        return hubContext.Clients.Groups(groups).SendAsync(ClientMethodName, notification, ct);
    }

    public static IReadOnlyList<string> BuildTargetGroups(TaskStatusNotificationDto notification)
    {
        var groups = new List<string>(3)
        {
            TaskUpdatesHub.SiteGroup(notification.ClientId, notification.SiteId),
            TaskUpdatesHub.TaskGroup(notification.ClientId, notification.SiteId, notification.TaskId)
        };

        if (!string.IsNullOrWhiteSpace(notification.OperatorId))
        {
            groups.Add(TaskUpdatesHub.OperatorGroup(notification.ClientId, notification.SiteId, notification.OperatorId));
        }

        return groups;
    }
}
