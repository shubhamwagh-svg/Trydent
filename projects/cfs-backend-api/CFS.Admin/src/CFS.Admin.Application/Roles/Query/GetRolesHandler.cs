using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed class GetRolesHandler(IAdminRepository repository, ICurrentUser currentUser)
    : IRequestHandler<GetRolesQuery, Result<IReadOnlyList<RoleDto>>>
{
    public async Task<Result<IReadOnlyList<RoleDto>>> Handle(GetRolesQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<RoleDto>>.Unauthorized();
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) &&
            !currentUser.IsInRole(SystemRoles.ClientAdmin) &&
            !currentUser.IsInRole(SystemRoles.SiteAdmin) &&
            !currentUser.HasPermission("sa.roles-permissions.view") &&
            !currentUser.HasPermission("admin.roles.view") &&
            !currentUser.HasPermission("site-roles.view"))
        {
            return Result<IReadOnlyList<RoleDto>>.Forbidden();
        }

        var roles = await repository.GetDetailedRolesAsync(ct);
        IEnumerable<RoleDto> visible = roles;

        if (currentUser.IsInRole(SystemRoles.SystemAdmin) || currentUser.HasPermission("sa.roles-permissions.view"))
        {
            visible = roles;
        }
        else if (currentUser.IsInRole(SystemRoles.ClientAdmin) || currentUser.HasPermission("admin.roles.view"))
        {
            visible = roles.Where(x => !string.Equals(x.Name, SystemRoles.SystemAdmin, StringComparison.OrdinalIgnoreCase)
                                    && !string.Equals(x.Scope, "System", StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            visible = roles.Where(x => string.Equals(x.Scope, "Site", StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(request.Scope))
        {
            visible = visible.Where(x => string.Equals(x.Scope, request.Scope.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        return Result<IReadOnlyList<RoleDto>>.Success(visible.OrderBy(x => x.Id).ToList());
    }
}
