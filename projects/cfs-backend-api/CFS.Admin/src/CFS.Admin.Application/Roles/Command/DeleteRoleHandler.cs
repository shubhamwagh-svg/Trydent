using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed class DeleteRoleHandler(
    IAdminRepository repository,
    ICurrentUser currentUser,
    IAuditService auditService)
    : IRequestHandler<DeleteRoleCommand, Result>
{
    public async Task<Result> Handle(DeleteRoleCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result.Unauthorized();

        bool isSystemAdmin = currentUser.IsInRole(SystemRoles.SystemAdmin) || currentUser.HasPermission("sa.roles-permissions.manage");
        bool isClientAdmin = currentUser.IsInRole(SystemRoles.ClientAdmin) || currentUser.HasPermission("admin.roles.manage");
        bool isSiteAdmin = currentUser.IsInRole(SystemRoles.SiteAdmin) || currentUser.HasPermission("site-roles.manage");

        if (!isSystemAdmin && !isClientAdmin && !isSiteAdmin)
        {
            return Result.Forbidden();
        }

        var role = await repository.GetRoleByIdAsync(request.Id, false, ct);
        if (role is null) return Result.NotFound();

        if (role.IsSystem)
        {
            return Result.Invalid(new ValidationError("System roles cannot be deleted."));
        }

        if (isSiteAdmin && !isSystemAdmin && !isClientAdmin && role.Scope != RoleScope.Site)
        {
            return Result.Forbidden();
        }

        int userCount = await repository.GetRoleAssignedUserCountAsync(request.Id, ct);
        if (userCount > 0)
        {
            return Result.Conflict($"Cannot delete role because it is assigned to {userCount} user(s). Reassign them first.");
        }

        repository.DeleteRole(role);

        await auditService.WriteAsync(new AuditEntry(
            currentUser.UserId,
            "Role.Delete",
            "Role",
            role.Name,
            currentUser.ClientId,
            currentUser.SiteId,
            $"Deleted role '{role.DisplayName}' ({role.Scope})"), ct);

        return Result.Success();
    }
}
