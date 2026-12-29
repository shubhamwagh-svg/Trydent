using FastEndpoints;

namespace CFS.Gate.Api.Endpoints.Common;

public abstract class TenantScopedRequest
{
    [FromHeader("X-Client-Id", false)]
    public string? ClientId { get; set; }

    [FromHeader("X-Site-Id")]
    public string? SiteId { get; set; }
}
