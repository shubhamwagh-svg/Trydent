using System.Security.Claims;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;

namespace CFS.YardOps.Api.Authorization;

public sealed class HttpRequestContextAccessor(IHttpContextAccessor accessor) : IRequestContextAccessor
{
    public string? GetAuthorizationHeader()
    {
        var raw = accessor.HttpContext?.Request.Headers.Authorization.FirstOrDefault();
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();
    }

    public RequestContext GetRequiredContext()
    {
        var httpContext = accessor.HttpContext
            ?? throw new ForbiddenException("HTTP context unavailable.");

        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            // Allow development or fallback if scope headers are present
            if (Guid.TryParse(httpContext.Request.Headers["X-Site-Id"].FirstOrDefault(), out var hSite) &&
                Guid.TryParse(httpContext.Request.Headers["X-Client-Id"].FirstOrDefault(), out var hClient))
            {
                Guid.TryParse(httpContext.Request.Headers["X-User-Id"].FirstOrDefault(), out var hUser);
                var hUserName = httpContext.Request.Headers["X-User-Name"].FirstOrDefault()
                    ?? httpContext.Request.Headers["X-Operator-Name"].FirstOrDefault()
                    ?? httpContext.Request.Headers["X-Created-By"].FirstOrDefault();
                var normalizedName = string.IsNullOrWhiteSpace(hUserName) ? null : hUserName.Trim();
                var headerAliases = CollectAliases(httpContext, hUser, normalizedName);
                return new RequestContext(hUser, hClient, hSite, normalizedName, headerAliases);
            }

            throw new ForbiddenException("Authentication required.");
        }

        Guid GetGuidClaim(params string[] claimNames)
        {
            foreach (var name in claimNames)
            {
                var values = httpContext.User
                    .FindAll(name)
                    .SelectMany(x => x.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

                foreach (var val in values)
                {
                    if (Guid.TryParse(val, out var guid))
                    {
                        return guid;
                    }
                }
            }

            throw new ForbiddenException($"Token does not contain a valid {string.Join('/', claimNames)} claim.");
        }

        var user = GetGuidClaim(ClaimTypes.NameIdentifier, "sub", "user_id");

        Guid client;
        if (Guid.TryParse(httpContext.Request.Headers["X-Client-Id"].FirstOrDefault(), out var headerClientId))
        {
            client = headerClientId;
        }
        else
        {
            client = GetGuidClaim("client_id", "client_ids");
        }

        Guid site;
        if (Guid.TryParse(httpContext.Request.Headers["X-Site-Id"].FirstOrDefault(), out var headerSiteId))
        {
            site = headerSiteId;
        }
        else
        {
            site = GetGuidClaim("site_id", "site_ids");
        }

        var resolvedName = ResolveUserName(httpContext);
        var aliases = CollectAliases(httpContext, user, resolvedName);
        return new RequestContext(user, client, site, resolvedName, aliases);

        static string? ResolveUserName(HttpContext ctx)
        {
            var identityName = ctx.User?.FindFirst("name")?.Value
                ?? ctx.User?.FindFirst("unique_name")?.Value
                ?? ctx.User?.FindFirst("user_name")?.Value
                ?? ctx.User?.FindFirst("preferred_username")?.Value
                ?? ctx.User?.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value
                ?? ctx.User?.FindFirst("email")?.Value
                ?? ctx.User?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;

            if (string.IsNullOrWhiteSpace(identityName))
            {
                var first = ctx.User?.FindFirst("first_name")?.Value
                    ?? ctx.User?.FindFirst(System.Security.Claims.ClaimTypes.GivenName)?.Value;
                var last = ctx.User?.FindFirst("last_name")?.Value
                    ?? ctx.User?.FindFirst(System.Security.Claims.ClaimTypes.Surname)?.Value;
                var full = string.Join(" ", new[] { first, last }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim();
                if (!string.IsNullOrWhiteSpace(full))
                    identityName = full;
            }

            if (string.IsNullOrWhiteSpace(identityName))
            {
                identityName = ctx.Request.Headers["X-User-Name"].FirstOrDefault()
                    ?? ctx.Request.Headers["X-Operator-Name"].FirstOrDefault()
                    ?? ctx.Request.Headers["X-Created-By"].FirstOrDefault();
            }

            return string.IsNullOrWhiteSpace(identityName) ? null : identityName.Trim();
        }

        static IReadOnlyList<string> CollectAliases(HttpContext ctx, Guid userGuid, string? resolvedUserName)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            static void AddValue(HashSet<string> target, string? raw)
            {
                if (string.IsNullOrWhiteSpace(raw)) return;
                var trimmed = raw.Trim();
                if (Guid.TryParse(trimmed, out var g))
                {
                    if (g != Guid.Empty)
                    {
                        target.Add(g.ToString("D"));
                        target.Add(g.ToString("N"));
                    }
                    return;
                }
                target.Add(trimmed);
            }

            if (userGuid != Guid.Empty)
            {
                set.Add(userGuid.ToString("D"));
                set.Add(userGuid.ToString("N"));
            }

            AddValue(set, resolvedUserName);

            if (ctx.User?.Identity?.IsAuthenticated == true)
            {
                string[] claimTypes =
                [
                    ClaimTypes.NameIdentifier,
                    "sub",
                    "user_id",
                    "name",
                    "unique_name",
                    "user_name",
                    "preferred_username",
                    ClaimTypes.Name,
                    "email",
                    ClaimTypes.Email,
                    "operator_id",
                    "OperatorId",
                    "badge",
                    "employee_id"
                ];

                foreach (var claimType in claimTypes)
                {
                    foreach (var claim in ctx.User.FindAll(claimType))
                    {
                        AddValue(set, claim.Value);
                    }
                }

                var first = ctx.User.FindFirst("first_name")?.Value
                    ?? ctx.User.FindFirst("given_name")?.Value
                    ?? ctx.User.FindFirst(ClaimTypes.GivenName)?.Value;
                var last = ctx.User.FindFirst("last_name")?.Value
                    ?? ctx.User.FindFirst("family_name")?.Value
                    ?? ctx.User.FindFirst(ClaimTypes.Surname)?.Value;
                var full = string.Join(" ", new[] { first, last }.Where(x => !string.IsNullOrWhiteSpace(x))).Trim();
                AddValue(set, full);
            }

            string[] headerNames =
            [
                "X-User-Id",
                "X-Operator-Id",
                "X-User-Name",
                "X-Operator-Name",
                "X-User-Email",
                "X-Created-By"
            ];

            foreach (var header in headerNames)
            {
                foreach (var val in ctx.Request.Headers[header])
                {
                    AddValue(set, val);
                }
            }

            return set.ToList();
        }
    }
}
