using System.Security.Claims;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CFS.Gate.Api.Hubs;

[Authorize]
public sealed class GateUpdatesHub(
    IRequestContextAccessor requestContext,
    ILogger<GateUpdatesHub> logger) : Hub
{
    public static string SiteGroup(Guid clientId, Guid siteId) =>
        $"site:{clientId:D}:{siteId:D}";

    public override async Task OnConnectedAsync()
    {
        try
        {
            var ctx = requestContext.GetRequiredContext(GatePermissions.GateEventsRead);
            var group = SiteGroup(ctx.ClientId, ctx.SiteId);
            await Groups.AddToGroupAsync(Context.ConnectionId, group);
            logger.LogDebug(
                "Gate SignalR client {ConnectionId} joined {Group} (user {User}).",
                Context.ConnectionId, group, Context.User?.FindFirstValue("sub"));
            await base.OnConnectedAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Gate SignalR connection {ConnectionId} rejected.", Context.ConnectionId);
            Context.Abort();
        }
    }
}
