using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed class UpdateRoleHandler(
    IAdminRepository repository,
    ICurrentUser currentUser,
    IAuditService auditService)
    : IRequestHandler<UpdateRoleCommand, Result<RoleDto>>
{
    public async Task<Result<RoleDto>> Handle(UpdateRoleCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<RoleDto>.Unauthorized();

        bool isSystemAdmin = currentUser.IsInRole(SystemRoles.SystemAdmin) || currentUser.HasPermission("sa.roles-permissions.manage");
        bool isClientAdmin = currentUser.IsInRole(SystemRoles.ClientAdmin) || currentUser.HasPermission("admin.roles.manage");
        bool isSiteAdmin = currentUser.IsInRole(SystemRoles.SiteAdmin) || currentUser.HasPermission("site-roles.manage");

        if (!isSystemAdmin && !isClientAdmin && !isSiteAdmin)
        {
            return Result<RoleDto>.Forbidden();
        }

        var role = await repository.GetRoleByIdAsync(request.Id, false, ct);
        if (role is null) return Result<RoleDto>.NotFound();

        if (role.IsSystem)
        {
            return Result<RoleDto>.Invalid(new ValidationError("System roles cannot be renamed or modified."));
        }

        if (isSiteAdmin && !isSystemAdmin && !isClientAdmin && role.Scope != RoleScope.Site)
        {
            return Result<RoleDto>.Forbidden();
        }

        var trimmedDisplayName = request.DisplayName.Trim();
        if (await repository.RoleDisplayNameExistsAsync(trimmedDisplayName, role.Scope, role.Id, ct))
        {
            return Result<RoleDto>.Invalid(new ValidationError($"A role with display name '{trimmedDisplayName}' already exists in the {role.Scope} scope."));
        }

        var oldDisplayName = role.DisplayName;
        role.DisplayName = trimmedDisplayName;
        role.Description = request.Description?.Trim();
        role.UpdatedAt = DateTimeOffset.UtcNow;

        await auditService.WriteAsync(new AuditEntry(
            currentUser.UserId,
            "Role.Update",
            "Role",
            role.Name,
            currentUser.ClientId,
            currentUser.SiteId,
            $"Updated role '{role.Name}': renamed from '{oldDisplayName}' to '{trimmedDisplayName}'"), ct);

        var detailedDto = await repository.GetDetailedRoleAsync(role.Id, ct);
        return Result<RoleDto>.Success(detailedDto!);
    }
}
