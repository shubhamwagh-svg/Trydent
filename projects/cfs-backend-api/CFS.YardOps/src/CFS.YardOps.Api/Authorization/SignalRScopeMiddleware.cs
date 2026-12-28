using System.Security.Claims;

namespace CFS.YardOps.Api.Authorization;

public sealed class SignalRScopeMiddleware(
    RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        // Apply only to the SignalR hub.
        if (!context.Request.Path.StartsWithSegments(
                "/api/tasks/hub"))
        {
            await next(context);
            return;
        }

        var user = context.User;

        if (user.Identity?.IsAuthenticated != true)
        {
            context.Response.StatusCode =
                StatusCodes.Status401Unauthorized;

            return;
        }

        // Read selected client and site.
        var clientValue =
            context.Request.Query["clientId"]
                .FirstOrDefault();

        var siteValue =
            context.Request.Query["siteId"]
                .FirstOrDefault();

        if (!Guid.TryParse(clientValue, out var clientId) ||
            !Guid.TryParse(siteValue, out var siteId) ||
            clientId == Guid.Empty ||
            siteId == Guid.Empty)
        {
            context.Response.StatusCode =
                StatusCodes.Status400BadRequest;

            await context.Response.WriteAsync(
                "Valid clientId and siteId are required.");

            return;
        }

        var allowedClients = GetAllowedIds(
            user,
            "client_id",
            "client_ids");

        var allowedSites = GetAllowedIds(
            user,
            "site_id",
            "site_ids");

        var isSystemAdmin =
            user.IsInRole("SystemAdmin") ||
            user.HasClaim("role", "SystemAdmin");

        // Validate tenant scope.
        if (!isSystemAdmin)
        {
            if (allowedClients.Count != 1 ||
                !allowedClients.Contains(clientId) ||
                !allowedSites.Contains(siteId))
            {
                context.Response.StatusCode =
                    StatusCodes.Status403Forbidden;

                await context.Response.WriteAsync(
                    "Access denied for the selected client or site.");

                return;
            }
        }

        // Remove any previously supplied SignalR scope claims.
        foreach (var identity in user.Identities)
        {
            var oldClaims = identity.Claims
                .Where(c =>
                    c.Type == "signalr_client_id" ||
                    c.Type == "signalr_site_id")
                .ToList();

            foreach (var claim in oldClaims)
            {
                identity.RemoveClaim(claim);
            }
        }

        var authenticatedIdentity = user.Identities
            .First(i => i.IsAuthenticated);

        // Add server-validated tenant claims.
        authenticatedIdentity.AddClaim(
            new Claim(
                "signalr_client_id",
                clientId.ToString("D")));

        authenticatedIdentity.AddClaim(
            new Claim(
                "signalr_site_id",
                siteId.ToString("D")));

        await next(context);
    }

    private static HashSet<Guid> GetAllowedIds(
        ClaimsPrincipal user,
        params string[] claimNames)
    {
        return claimNames
            .SelectMany(name => user.FindAll(name))
            .SelectMany(c => c.Value.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries))
            .Select(value =>
                Guid.TryParse(value, out var id)
                    ? id
                    : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToHashSet();
    }
}