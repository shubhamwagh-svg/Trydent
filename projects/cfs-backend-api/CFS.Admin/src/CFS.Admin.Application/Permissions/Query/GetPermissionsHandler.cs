using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Permissions;

public sealed class GetPermissionsHandler(IAdminRepository repository, ICurrentUser currentUser)
    : IRequestHandler<GetPermissionsQuery, Result<IReadOnlyList<PermissionGroupDto>>>
{
    public async Task<Result<IReadOnlyList<PermissionGroupDto>>> Handle(GetPermissionsQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<PermissionGroupDto>>.Unauthorized();

        string? portalFilter = request.Portal?.Trim();

        // If caller is site-scoped only, restrict portal query to Site
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin) &&
            !currentUser.IsInRole(SystemRoles.ClientAdmin) &&
            !currentUser.HasPermission("sa.roles-permissions.view") &&
            !currentUser.HasPermission("admin.roles.view"))
        {
            portalFilter = "Site";
        }

        var permissions = await repository.GetPermissionsAsync(portalFilter, ct);

        // Filter out legacy internal compatibility codes from grouped UI catalog
        var catalogPermissions = permissions.Where(p => !string.Equals(p.GroupCode, "legacy", StringComparison.OrdinalIgnoreCase));

        // Group by groupCode, groupName, icon, portal preserving order
        var groups = catalogPermissions
            .GroupBy(p => new { p.GroupCode, p.GroupName, p.Icon, p.Portal })
            .Select(g => new PermissionGroupDto(
                g.Key.GroupCode,
                g.Key.GroupName,
                g.Key.Icon,
                g.Key.Portal,
                g.OrderBy(p => p.DisplayOrder).Select(p => new PermissionItemDto(p.Code, p.Label)).ToList()))
            .ToList();

        return Result<IReadOnlyList<PermissionGroupDto>>.Success(groups);
    }
}
