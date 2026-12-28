using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using Microsoft.EntityFrameworkCore;

namespace CFS.Admin.Infrastructure;

public sealed class UnitOfWork(AdminDbContext db) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => db.SaveChangesAsync(cancellationToken);
}
