using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CFS.Alerts.Api.Hubs;

[Authorize(Policy = "alerts.view|alerts.manage")]
public sealed class AlertsHub(ILogger<AlertsHub> logger) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        if (user?.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(user.FindFirst("signalr_client_id")?.Value, out var clientId) ||
            !Guid.TryParse(user.FindFirst("signalr_site_id")?.Value, out var siteId) ||
            clientId == Guid.Empty || siteId == Guid.Empty)
        {
            logger.LogWarning("AlertsHub connection rejected: invalid tenant scope.");
            Context.Abort();
            return;
        }

        var operatorId = user.FindFirst("signalr_operator_id")?.Value;
        var equipmentId = user.FindFirst("signalr_equipment_id")?.Value;
        var taskId = user.FindFirst("signalr_task_id")?.Value;

        // If the client connected with operator/equipment/task scoping (operator tablet),
        // join those targeted groups; otherwise join the full site group.
        var isTargetedTablet = !string.IsNullOrWhiteSpace(operatorId) ||
                               !string.IsNullOrWhiteSpace(equipmentId) ||
                               !string.IsNullOrWhiteSpace(taskId);

        if (!isTargetedTablet)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, SiteGroup(clientId, siteId));
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(operatorId))
                await Groups.AddToGroupAsync(Context.ConnectionId, OperatorGroup(clientId, siteId, operatorId));
            if (!string.IsNullOrWhiteSpace(equipmentId))
                await Groups.AddToGroupAsync(Context.ConnectionId, EquipmentGroup(clientId, siteId, equipmentId));
            if (!string.IsNullOrWhiteSpace(taskId))
                await Groups.AddToGroupAsync(Context.ConnectionId, TaskGroup(clientId, siteId, taskId));
        }

        logger.LogInformation(
            "AlertsHub client connected. ClientId={ClientId}, SiteId={SiteId}, Operator={OperatorId}, Equipment={EquipmentId}",
            clientId, siteId, operatorId ?? "-", equipmentId ?? "-");

        await base.OnConnectedAsync();
    }

    internal static string SiteGroup(Guid clientId, Guid siteId)
        => $"alerts:site:{clientId:D}:{siteId:D}";

    internal static string OperatorGroup(Guid clientId, Guid siteId, string operatorId)
        => $"alerts:operator:{clientId:D}:{siteId:D}:{operatorId.Trim().ToUpperInvariant()}";

    internal static string EquipmentGroup(Guid clientId, Guid siteId, string equipmentId)
        => $"alerts:equipment:{clientId:D}:{siteId:D}:{equipmentId.Trim().ToUpperInvariant()}";

    internal static string TaskGroup(Guid clientId, Guid siteId, string taskId)
        => $"alerts:task:{clientId:D}:{siteId:D}:{taskId.Trim().ToUpperInvariant()}";
}
