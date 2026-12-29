using CFS.Gate.Domain.Entities;

namespace CFS.Gate.Application.Abstractions.Persistence;

public interface IGateCommandInboxRepository
{
    Task<bool> ExistsAsync(string messageId, CancellationToken cancellationToken);
    void Add(GateCommandInbox inboxRecord);
}
