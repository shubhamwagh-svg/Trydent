namespace CFS.Gate.Api.Authorization;

public sealed class GateSignalRScopeMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api/v1/gate/hub", StringComparison.OrdinalIgnoreCase))
        {
            var clientId = context.Request.Query["clientId"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(clientId) && !context.Request.Headers.ContainsKey("X-Client-Id"))
            {
                context.Request.Headers["X-Client-Id"] = clientId;
            }

            var siteId = context.Request.Query["siteId"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(siteId) && !context.Request.Headers.ContainsKey("X-Site-Id"))
            {
                context.Request.Headers["X-Site-Id"] = siteId;
            }
        }

        return next(context);
    }
}
