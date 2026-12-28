using System.Security.Claims;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;

namespace CFS.YardOps.Api.Endpoints.Zones;

internal static class ZoneEndpointsSupport
{
    public static string ResolvePerformedBy(HttpContext? httpContext, RequestContext ctx)
    {
        if (httpContext?.User?.Identity?.IsAuthenticated == true)
        {
            var identity =
                httpContext.User.FindFirst("unique_name")?.Value ??
                httpContext.User.FindFirst("preferred_username")?.Value ??
                httpContext.User.FindFirst(ClaimTypes.Name)?.Value ??
                httpContext.User.FindFirst(ClaimTypes.Email)?.Value ??
                httpContext.User.FindFirst("email")?.Value ??
                httpContext.User.FindFirst("name")?.Value;

            if (!string.IsNullOrWhiteSpace(identity))
            {
                return identity.Trim();
            }
        }

        return ctx.UserId != Guid.Empty ? ctx.UserId.ToString() : "system";
    }

    public static Guid ParseRouteIdOrNotFound(string? rawId, string resourceLabel)
    {
        if (!Guid.TryParse(rawId, out var parsed) || parsed == Guid.Empty)
        {
            throw ZoneApiException.NotFound($"{resourceLabel} '{rawId}' was not found in this site.");
        }

        return parsed;
    }

    public static Guid ParseRequiredCategoryId(string? rawCategoryId)
    {
        if (string.IsNullOrWhiteSpace(rawCategoryId))
        {
            return Guid.Empty;
        }

        if (!Guid.TryParse(rawCategoryId.Trim(), out var parsed))
        {
            throw ZoneApiException.Validation(
                "Category ID must be a valid GUID.",
                new Dictionary<string, string[]> { ["categoryId"] = ["Category ID must be a valid GUID."] });
        }

        return parsed;
    }

    public static Guid? ParseOptionalCategoryId(string? rawCategoryId)
    {
        if (string.IsNullOrWhiteSpace(rawCategoryId))
        {
            return null;
        }

        if (!Guid.TryParse(rawCategoryId.Trim(), out var parsed))
        {
            throw ZoneApiException.Validation(
                "Category ID filter must be a valid GUID.",
                new Dictionary<string, string[]> { ["categoryId"] = ["Category ID filter must be a valid GUID."] });
        }

        return parsed;
    }
}

public sealed class ListZoneCategoriesRequest
{
    public string? Status { get; set; }
    public string? Search { get; set; }
}

public sealed class SaveZoneCategoryHttpRequest
{
    public string? Id { get; set; }
    public string? CategoryCode { get; set; }
    public string? CategoryName { get; set; }
    public string? Description { get; set; }
    public string? ColorHex { get; set; }
    public string? Priority { get; set; }
    public string? Status { get; set; }
}

public sealed class ListZonesRequest
{
    public string? CategoryId { get; set; }
    public string? Block { get; set; }
    public string? Status { get; set; }
    public string? Search { get; set; }
}

public sealed class SaveZoneHttpRequest
{
    public string? Id { get; set; }
    public string? ZoneId { get; set; }
    public string? ZoneName { get; set; }
    public string? CategoryId { get; set; }
    public string? ColorHex { get; set; }
    public IReadOnlyList<string>? Blocks { get; set; }
    public IReadOnlyList<int>? Stacks { get; set; }
    public string? Status { get; set; }
}

public sealed class ZoneRouteIdRequest
{
    public string Id { get; set; } = string.Empty;
}
