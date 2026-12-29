namespace CFS.Gate.Application.Abstractions.Security;

public interface IRequestContextAccessor
{
    RequestContext GetRequiredContext(string permission);
    IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission);
    string GetUserName() => "System User";
    string? GetAuthorizationHeader() => null;
}
