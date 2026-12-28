using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CFS.Gate.Infrastructure.Repositories;

public sealed class GateCommandInboxRepository(GateDbContext db) : IGateCommandInboxRepository
{
    public Task<bool> ExistsAsync(string messageId, CancellationToken cancellationToken)
    {
        var normalized = messageId.Trim();
        return db.GateCommandInbox.AnyAsync(x => x.MessageId == normalized, cancellationToken);
    }

    public void Add(GateCommandInbox inboxRecord) =>
        db.GateCommandInbox.Add(inboxRecord);
}
