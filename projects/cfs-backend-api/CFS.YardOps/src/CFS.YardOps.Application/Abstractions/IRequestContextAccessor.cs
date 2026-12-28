namespace CFS.YardOps.Application.Abstractions;

public interface IRequestContextAccessor
{
    RequestContext GetRequiredContext();
    string? GetAuthorizationHeader() => null;
}

public sealed record RequestContext(
    Guid UserId,
    Guid ClientId,
    Guid SiteId,
    string? UserName = null,
    IReadOnlyList<string>? UserAliases = null
);