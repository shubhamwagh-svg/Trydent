using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Clients;

public sealed class SetClientActiveHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<SetClientActiveCommand, Result>
{
    public async Task<Result> Handle(SetClientActiveCommand request, CancellationToken ct)
    {
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin)) return Result.Forbidden();
        var client = await repository.GetClientAsync(request.ClientId, ct: ct);
        if (client is null) return Result.NotFound();
        client.IsActive = request.Active;
        client.UpdatedAt = DateTimeOffset.UtcNow;
        if (!request.Active) await repository.DeactivateSitesForClientAsync(client.DatabaseId, ct);
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, request.Active ? "ClientActivated" : "ClientDeactivated", "Client", client.Id.ToString(), client.Id), ct);
        return Result.NoContent();
    }
}
