using CFS.YardOps.Application.Abstractions;

namespace CFS.YardOps.Api.Hubs;

public sealed class AzureSignalRTaskEventNotifier(
    ITaskRealtimeDispatcher dispatcher)
    : ITaskEventNotifier
{
    public Task NotifyTaskStatusChangedAsync(
        TaskStatusNotificationDto notification,
        CancellationToken ct = default)
    {
        return dispatcher.DispatchTaskStatusChangedAsync(
            notification,
            ct);
    }

    public Task NotifyYardEventCreatedAsync(
        YardEventCreatedNotificationDto notification,
        CancellationToken ct = default)
    {
        return dispatcher.DispatchYardEventCreatedAsync(
            notification,
            ct);
    }

    public Task NotifyEquipmentHealthChangedAsync(
        EquipmentHealthNotificationDto notification,
        CancellationToken ct = default)
    {
        return dispatcher.DispatchEquipmentHealthChangedAsync(
            notification,
            ct);
    }
}