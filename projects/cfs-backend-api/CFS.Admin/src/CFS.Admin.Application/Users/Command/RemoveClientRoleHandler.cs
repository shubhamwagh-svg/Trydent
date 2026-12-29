using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class RemoveClientRoleHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<RemoveClientRoleCommand, Result>
{
    public async Task<Result> Handle(RemoveClientRoleCommand request, CancellationToken ct)
    {
        var client = await repository.GetClientAsync(request.ClientId, ct: ct);
        var user = await repository.GetUserAsync(request.UserId, ct: ct);
        var role = await repository.GetRoleAsync(request.Role, RoleScope.Client, ct);
        if (client is null || user is null || role is null) return Result.NotFound();
        if (!AuthorizationRules.CanManageClient(currentUser, client.Id)) return Result.Forbidden();
        var assignment = await repository.GetClientRoleAssignmentAsync(user.DatabaseId, client.DatabaseId, role.Id, true, ct);
        if (assignment is null) return Result.NotFound();
        assignment.IsActive = false; user.TokenVersion++;
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, "ClientRoleRemoved", "User", user.Id.ToString(), client.Id, Detail: role.Name), ct);
        return Result.NoContent();
    }
}
