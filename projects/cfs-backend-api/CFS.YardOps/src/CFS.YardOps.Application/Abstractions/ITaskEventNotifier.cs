namespace CFS.YardOps.Application.Abstractions;

/// <summary>
/// Payload broadcast across pods and pushed to connected SignalR clients when a task's status changes.
/// </summary>
public sealed record TaskStatusNotificationDto(
    string TaskId,
    Guid ClientId,
    Guid SiteId,
    string ContainerNo,
    string Type,
    string Status,
    string PreviousStatus,
    string Source,
    string Destination,
    string? PreviousDestination,
    string? EquipmentId,
    string? OperatorId,
    string? OperatorName,
    DateTimeOffset? CompletedAt,
    DateTimeOffset UpdatedAt,
    string ChangedBy,
    string Trigger,
    Guid? YardEventId = null,
    IReadOnlyList<string>? UnlockedTaskIds = null);

/// <summary>
/// Pushed to the site's connected clients the moment a stacker yard event (PICK / DROP) is stored, so the Yard Map and
/// Yard Events screens reload at once instead of on a timer. A hint only: clients reload from the REST API.
/// </summary>
public sealed record YardEventCreatedNotificationDto(
    Guid YardEventId,
    Guid ClientId,
    Guid SiteId,
    string ContainerNo,
    string Status,
    string ParkingLocation,
    DateTimeOffset EventTimestamp,
    DateTimeOffset StoredAt);

/// <summary>
/// Pushed to connected site clients when yard equipment or sensor health transitions (e.g., ONLINE -> DEGRADED/OFFLINE).
/// </summary>
public sealed record EquipmentHealthNotificationDto(
    Guid ClientId,
    Guid SiteId,
    string EquipmentId,
    string? EdgeDeviceId,
    string ConnectivityStatus,
    int TotalSensors,
    int SensorsOnline,
    int SensorsOffline,
    DateTimeOffset UpdatedAt,
    string Trigger);

/// <summary>
/// Publishes task status transitions across service instances.
/// </summary>
public interface ITaskEventNotifier
{
    Task NotifyTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default);

    /// <summary>A yard event was stored (default: not published, for notifiers that only carry task events).</summary>
    Task NotifyYardEventCreatedAsync(YardEventCreatedNotificationDto notification, CancellationToken ct = default)
        => Task.CompletedTask;

    /// <summary>Equipment or sensor connectivity changed.</summary>
    Task NotifyEquipmentHealthChangedAsync(EquipmentHealthNotificationDto notification, CancellationToken ct = default)
        => Task.CompletedTask;
}

/// <summary>
/// Dispatches task status notifications to clients connected to the current server instance.
/// </summary>
public interface ITaskRealtimeDispatcher
{
    Task DispatchTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default);

    /// <summary>Sends a stored yard event to the site's connected clients (default: nothing).</summary>
    Task DispatchYardEventCreatedAsync(YardEventCreatedNotificationDto notification, CancellationToken ct = default)
        => Task.CompletedTask;

    /// <summary>Sends an equipment health transition notification to the site's connected clients.</summary>
    Task DispatchEquipmentHealthChangedAsync(EquipmentHealthNotificationDto notification, CancellationToken ct = default)
        => Task.CompletedTask;
}

public sealed class NullTaskEventNotifier : ITaskEventNotifier
{
    public static readonly NullTaskEventNotifier Instance = new();

    public Task NotifyTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default)
        => Task.CompletedTask;
}

public sealed class NullTaskRealtimeDispatcher : ITaskRealtimeDispatcher
{
    public static readonly NullTaskRealtimeDispatcher Instance = new();

    public Task DispatchTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default)
        => Task.CompletedTask;
}
