using System.Security.Claims;

namespace CFS.Alerts.Api.Authorization;

public sealed class SignalRScopeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api/alerts/hub") &&
            !context.Request.Path.StartsWithSegments("/api/v1/alerts/hub"))
        {
            await next(context);
            return;
        }

        var user = context.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var clientValue = context.Request.Query["clientId"].FirstOrDefault();
        var siteValue = context.Request.Query["siteId"].FirstOrDefault();

        if (!Guid.TryParse(clientValue, out var clientId) ||
            !Guid.TryParse(siteValue, out var siteId) ||
            clientId == Guid.Empty ||
            siteId == Guid.Empty)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Valid clientId and siteId query parameters are required.");
            return;
        }

        var allowedClients = GetAllowedIds(user, "client_id", "client_ids");
        var allowedSites = GetAllowedIds(user, "site_id", "site_ids");
        var isSystemAdmin = user.IsInRole("SystemAdmin") || user.HasClaim("role", "SystemAdmin");

        if (!isSystemAdmin)
        {
            if (allowedClients.Count != 1 || !allowedClients.Contains(clientId) || !allowedSites.Contains(siteId))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsync("Access denied for the selected client or site.");
                return;
            }
        }

        var identity = user.Identities.First(i => i.IsAuthenticated);
        foreach (var old in identity.Claims.Where(c => c.Type.StartsWith("signalr_", StringComparison.Ordinal)).ToList())
        {
            identity.RemoveClaim(old);
        }

        identity.AddClaim(new Claim("signalr_client_id", clientId.ToString("D")));
        identity.AddClaim(new Claim("signalr_site_id", siteId.ToString("D")));

        // Optional operator tablet filters (PDF p.16: "The operator tablet needs alerts for its own tasks and equipment.")
        var operatorId = context.Request.Query["operatorId"].FirstOrDefault();
        var equipmentId = context.Request.Query["equipmentId"].FirstOrDefault();
        var taskId = context.Request.Query["taskId"].FirstOrDefault();

        if (!string.IsNullOrWhiteSpace(operatorId))
            identity.AddClaim(new Claim("signalr_operator_id", operatorId.Trim()));
        if (!string.IsNullOrWhiteSpace(equipmentId))
            identity.AddClaim(new Claim("signalr_equipment_id", equipmentId.Trim()));
        if (!string.IsNullOrWhiteSpace(taskId))
            identity.AddClaim(new Claim("signalr_task_id", taskId.Trim()));

        await next(context);
    }

    private static HashSet<Guid> GetAllowedIds(ClaimsPrincipal user, params string[] claimNames) =>
        claimNames
            .SelectMany(name => user.FindAll(name))
            .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(v => Guid.TryParse(v, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToHashSet();
}
