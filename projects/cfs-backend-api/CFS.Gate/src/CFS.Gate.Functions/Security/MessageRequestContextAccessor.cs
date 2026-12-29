using CFS.Gate.Application.Abstractions.Security;

namespace CFS.Gate.Functions.Security;

public sealed class MessageRequestContextAccessor : IRequestContextAccessor, IMessageContextScope
{
    private RequestContext? _context;

    public void SetContext(Guid userId, Guid clientId, Guid siteId)
    {
        if (clientId == Guid.Empty) throw new ArgumentException("ClientId must be non-empty.", nameof(clientId));
        if (siteId == Guid.Empty) throw new ArgumentException("SiteId must be non-empty.", nameof(siteId));

        _context = new RequestContext(userId, clientId, siteId);
    }

    public RequestContext GetRequiredContext(string permission) =>
        _context ?? throw new InvalidOperationException("Tenant request context has not been established for the current message.");

    public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) =>
        _context is not null
            ? [_context]
            : throw new InvalidOperationException("Tenant request context has not been established for the current message.");
}
