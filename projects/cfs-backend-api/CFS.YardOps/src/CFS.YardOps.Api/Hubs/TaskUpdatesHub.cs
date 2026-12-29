using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CFS.YardOps.Api.Hubs;

[Authorize(Policy = "tasks.view|tasks.manage|yard-maps.view|yard-inventory.view|spot-requests.manage|equipment-inspection.view|equipment-inspection.manage")]
public sealed class TaskUpdatesHub : Hub
{
    private readonly ILogger<TaskUpdatesHub> _logger;

    public TaskUpdatesHub(
        ILogger<TaskUpdatesHub> logger)
    {
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        var (clientId, siteId) = ResolveTenantScope();

        if (clientId == Guid.Empty ||
            siteId == Guid.Empty)
        {
            _logger.LogWarning(
                "SignalR connection rejected: invalid tenant scope.");

            Context.Abort();

            return;
        }

        var group = SiteGroup(clientId, siteId);

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            group);

        _logger.LogInformation(
            "SignalR client connected. ClientId: {ClientId}, SiteId: {SiteId}",
            clientId,
            siteId);

        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(
        Exception? exception)
    {
        _logger.LogInformation(
            "SignalR client disconnected. ConnectionId: {ConnectionId}",
            Context.ConnectionId);

        await base.OnDisconnectedAsync(exception);
    }

    private (Guid ClientId, Guid SiteId)
        ResolveTenantScope()
    {
        var user = Context.User;

        if (user?.Identity?.IsAuthenticated != true)
        {
            return (Guid.Empty, Guid.Empty);
        }

        var clientValue =
            user.FindFirst("signalr_client_id")?.Value;

        var siteValue =
            user.FindFirst("signalr_site_id")?.Value;

        if (!Guid.TryParse(clientValue, out var clientId) ||
            !Guid.TryParse(siteValue, out var siteId))
        {
            return (Guid.Empty, Guid.Empty);
        }

        return (clientId, siteId);
    }

    internal static string SiteGroup(
        Guid clientId,
        Guid siteId)
        => $"site:{clientId:D}:{siteId:D}";

    internal static string OperatorGroup(
        Guid clientId,
        Guid siteId,
        string operatorId)
        => $"operator:{clientId:D}:{siteId:D}:{operatorId.Trim().ToUpperInvariant()}";

    internal static string TaskGroup(
        Guid clientId,
        Guid siteId,
        string taskId)
        => $"task:{clientId:D}:{siteId:D}:{taskId.Trim().ToUpperInvariant()}";
}