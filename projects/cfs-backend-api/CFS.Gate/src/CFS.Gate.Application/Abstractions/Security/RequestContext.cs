namespace CFS.Gate.Application.Abstractions.Security; 
public sealed record RequestContext(Guid UserId,Guid ClientId,Guid SiteId);
