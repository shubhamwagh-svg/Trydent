using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed class UpdateRolePermissionsHandler(
    IAdminRepository repository,
    ICurrentUser currentUser,
    IAuditService auditService)
    : IRequestHandler<UpdateRolePermissionsCommand, Result<RoleDto>>
{
    public async Task<Result<RoleDto>> Handle(UpdateRolePermissionsCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<RoleDto>.Unauthorized();

        bool isSystemAdmin = currentUser.IsInRole(SystemRoles.SystemAdmin) || currentUser.HasPermission("sa.roles-permissions.manage");
        bool isClientAdmin = currentUser.IsInRole(SystemRoles.ClientAdmin) || currentUser.HasPermission("admin.roles.manage");
        bool isSiteAdmin = currentUser.IsInRole(SystemRoles.SiteAdmin) || currentUser.HasPermission("site-roles.manage");

        if (!isSystemAdmin && !isClientAdmin && !isSiteAdmin)
        {
            return Result<RoleDto>.Forbidden();
        }

        var role = await repository.GetRoleByIdAsync(request.Id, true, ct);
        if (role is null) return Result<RoleDto>.NotFound();

        if (role.FullAccess)
        {
            return Result<RoleDto>.Invalid(new ValidationError("Permissions cannot be modified for full-access system roles."));
        }

        if (isSiteAdmin && !isSystemAdmin && !isClientAdmin && role.Scope != RoleScope.Site)
        {
            return Result<RoleDto>.Forbidden();
        }

        var newPermissions = request.Permissions.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // Validate unknown permission codes
        var unknownCodes = await repository.ValidatePermissionCodesAsync(newPermissions, ct);
        if (unknownCodes.Count > 0)
        {
            return Result<RoleDto>.Invalid(new ValidationError($"Unknown permission code(s): {string.Join(", ", unknownCodes)}"));
        }

        // Scope enforcement on permissions granted
        if (!isSystemAdmin)
        {
            if (newPermissions.Any(p => p.StartsWith("sa.", StringComparison.OrdinalIgnoreCase)))
            {
                return Result<RoleDto>.Forbidden();
            }

            if (isSiteAdmin && !isClientAdmin)
            {
                if (newPermissions.Any(p => p.StartsWith("admin.", StringComparison.OrdinalIgnoreCase)))
                {
                    return Result<RoleDto>.Forbidden();
                }
            }
        }

        var oldCodes = role.RolePermissions.Select(rp => rp.Permission?.Code ?? string.Empty).Where(c => !string.IsNullOrEmpty(c)).ToList();
        var added = newPermissions.Except(oldCodes, StringComparer.OrdinalIgnoreCase).ToList();
        var removed = oldCodes.Except(newPermissions, StringComparer.OrdinalIgnoreCase).ToList();

        await repository.UpdateRolePermissionsAsync(request.Id, newPermissions, ct);

        // Invalidate active tokens for all users assigned this role
        await repository.BumpTokenVersionForRoleUsersAsync(request.Id, ct);

        await auditService.WriteAsync(new AuditEntry(
            currentUser.UserId,
            "Role.PermissionsUpdate",
            "Role",
            role.Name,
            currentUser.ClientId,
            currentUser.SiteId,
            $"Updated permissions for role '{role.DisplayName}': +[{string.Join(",", added)}] -[{string.Join(",", removed)}]"), ct);

        var updatedDto = await repository.GetDetailedRoleAsync(role.Id, ct);
        return Result<RoleDto>.Success(updatedDto!);
    }
}
