using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed class GetRoleByIdHandler(IAdminRepository repository, ICurrentUser currentUser)
    : IRequestHandler<GetRoleByIdQuery, Result<RoleDto>>
{
    public async Task<Result<RoleDto>> Handle(GetRoleByIdQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<RoleDto>.Unauthorized();
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) &&
            !currentUser.IsInRole(SystemRoles.ClientAdmin) &&
            !currentUser.IsInRole(SystemRoles.SiteAdmin) &&
            !currentUser.HasPermission("sa.roles-permissions.view") &&
            !currentUser.HasPermission("admin.roles.view") &&
            !currentUser.HasPermission("site-roles.view"))
        {
            return Result<RoleDto>.Forbidden();
        }

        var role = await repository.GetDetailedRoleAsync(request.Id, ct);
        if (role is null) return Result<RoleDto>.NotFound();

        // Check visibility according to caller scope
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) && !currentUser.HasPermission("sa.roles-permissions.view"))
        {
            if (string.Equals(role.Name, SystemRoles.SystemAdmin, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(role.Scope, "System", StringComparison.OrdinalIgnoreCase))
            {
                return Result<RoleDto>.NotFound();
            }

            if ((currentUser.IsInRole(SystemRoles.SiteAdmin) || currentUser.HasPermission("site-roles.view")) &&
                !currentUser.IsInRole(SystemRoles.ClientAdmin) && !currentUser.HasPermission("admin.roles.view"))
            {
                if (!string.Equals(role.Scope, "Site", StringComparison.OrdinalIgnoreCase))
                {
                    return Result<RoleDto>.NotFound();
                }
            }
        }

        return Result<RoleDto>.Success(role);
    }
}
