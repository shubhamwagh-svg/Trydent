using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class AssignClientRoleHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<AssignClientRoleCommand, Result>
{
    public async Task<Result> Handle(AssignClientRoleCommand request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(request.UserId, ct: ct);
        var client = await repository.GetClientAsync(request.ClientId, ct: ct);
        var role = await repository.GetRoleAsync(request.Role, RoleScope.Client, ct);
        if (user is null || client is null || role is null) return Result.Invalid([new ValidationError("assignment", "Invalid user, client or client-scoped role.")]);
        if (!AuthorizationRules.CanManageClient(currentUser, client.Id)) return Result.Forbidden();
        var existing = await repository.GetClientRoleAssignmentAsync(user.DatabaseId, client.DatabaseId, role.Id, false, ct);
        if (existing is null) repository.AddClientRole(new UserClientRole { UserDatabaseId = user.DatabaseId, ClientDatabaseId = client.DatabaseId, RoleId = role.Id }); else existing.IsActive = true;
        user.TokenVersion++;
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, "ClientRoleAssigned", "User", user.Id.ToString(), client.Id, Detail: role.Name), ct);
        return Result.NoContent();
    }
}
