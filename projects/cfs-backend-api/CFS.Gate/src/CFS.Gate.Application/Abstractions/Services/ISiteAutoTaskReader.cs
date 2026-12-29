namespace CFS.Gate.Application.Abstractions.Services;

/// <summary>
/// Reads whether automatic Gate-In task generation ("AutoTask" = "on" vs "off") is enabled for a site.
/// Verified live per request without caching so changes on /api/sites/{SiteId} take effect immediately.
/// </summary>
public interface ISiteAutoTaskReader
{
    Task<bool> IsAutoTaskEnabledAsync(Guid siteId, string? authorizationHeader, CancellationToken ct);
}
