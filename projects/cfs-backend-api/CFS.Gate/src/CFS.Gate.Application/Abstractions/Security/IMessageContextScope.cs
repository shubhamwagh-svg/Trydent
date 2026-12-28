namespace CFS.Gate.Application.Abstractions.Security;

public interface IMessageContextScope
{
    void SetContext(Guid userId, Guid clientId, Guid siteId);
}
