using System.Text.RegularExpressions;
using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Domain;
using MediatR;

namespace CFS.Admin.Application.Roles;

public sealed class CreateRoleHandler(
    IAdminRepository repository,
    ICurrentUser currentUser,
    IAuditService auditService)
    : IRequestHandler<CreateRoleCommand, Result<RoleDto>>
{
    public async Task<Result<RoleDto>> Handle(CreateRoleCommand request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<RoleDto>.Unauthorized();

        bool isSystemAdmin = currentUser.IsInRole(SystemRoles.SystemAdmin) || currentUser.HasPermission("sa.roles-permissions.manage");
        bool isClientAdmin = currentUser.IsInRole(SystemRoles.ClientAdmin) || currentUser.HasPermission("admin.roles.manage");
        bool isSiteAdmin = currentUser.IsInRole(SystemRoles.SiteAdmin) || currentUser.HasPermission("site-roles.manage");

        if (!isSystemAdmin && !isClientAdmin && !isSiteAdmin)
        {
            return Result<RoleDto>.Forbidden();
        }

        if (!Enum.TryParse<RoleScope>(request.Scope.Trim(), true, out var scope) || scope == RoleScope.System)
        {
            return Result<RoleDto>.Invalid(new ValidationError("Scope must be 'Client' or 'Site'."));
        }

        if (isSiteAdmin && !isSystemAdmin && !isClientAdmin && scope != RoleScope.Site)
        {
            return Result<RoleDto>.Forbidden();
        }

        var trimmedDisplayName = request.DisplayName.Trim();
        if (await repository.RoleDisplayNameExistsAsync(trimmedDisplayName, scope, null, ct))
        {
            return Result<RoleDto>.Invalid(new ValidationError($"A role with display name '{trimmedDisplayName}' already exists in the {scope} scope."));
        }

        // Generate unique internal name slug
        var baseSlug = Regex.Replace(trimmedDisplayName, @"[^a-zA-Z0-9]", "");
        if (string.IsNullOrWhiteSpace(baseSlug))
        {
            baseSlug = $"Role{Guid.NewGuid():N}"[..12];
        }

        var candidateName = baseSlug;
        var existingRole = await repository.GetRoleAsync(candidateName, scope, ct);
        int suffix = 1;
        while (existingRole is not null)
        {
            candidateName = $"{baseSlug}{suffix++}";
            existingRole = await repository.GetRoleAsync(candidateName, scope, ct);
        }

        var newRole = new Role
        {
            Name = candidateName,
            DisplayName = trimmedDisplayName,
            Scope = scope,
            Description = request.Description?.Trim(),
            IsSystem = false,
            FullAccess = false,
            CreatedAt = DateTimeOffset.UtcNow
        };

        if (request.Permissions is not null && request.Permissions.Count > 0)
        {
            var unknown = await repository.ValidatePermissionCodesAsync(request.Permissions, ct);
            if (unknown.Count > 0)
            {
                return Result<RoleDto>.Invalid(new ValidationError($"Unknown permission codes: {string.Join(", ", unknown)}"));
            }

            var allPerms = await repository.GetPermissionsAsync(null, ct);
            var permMap = allPerms.ToDictionary(p => p.Code, p => p.Id, StringComparer.OrdinalIgnoreCase);

            foreach (var code in request.Permissions.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (permMap.TryGetValue(code, out var pid))
                {
                    newRole.RolePermissions.Add(new RolePermission
                    {
                        Role = newRole,
                        PermissionId = pid
                    });
                }
            }
        }
        else if (request.CopyPermissionsFromRoleId.HasValue)
        {
            var sourceRole = await repository.GetRoleByIdAsync(request.CopyPermissionsFromRoleId.Value, true, ct);
            if (sourceRole is null)
            {
                return Result<RoleDto>.Invalid(new ValidationError($"Role with id '{request.CopyPermissionsFromRoleId.Value}' to copy permissions from was not found."));
            }

            foreach (var rp in sourceRole.RolePermissions)
            {
                newRole.RolePermissions.Add(new RolePermission
                {
                    Role = newRole,
                    PermissionId = rp.PermissionId
                });
            }
        }

        repository.AddRole(newRole);

        await auditService.WriteAsync(new AuditEntry(
            currentUser.UserId,
            "Role.Create",
            "Role",
            newRole.Name,
            currentUser.ClientId,
            currentUser.SiteId,
            $"Created role '{newRole.DisplayName}' ({newRole.Scope})"), ct);

        var detailedDto = await repository.GetDetailedRoleAsync(newRole.Id, ct);
        if (detailedDto is null)
        {
            // If ID was identity-generated and not yet re-queried, build DTO
            detailedDto = new RoleDto(
                newRole.Id,
                newRole.Name,
                newRole.DisplayName,
                newRole.Scope.ToString(),
                newRole.Description,
                newRole.IsSystem,
                newRole.FullAccess,
                0,
                Array.Empty<string>());
        }

        return Result<RoleDto>.Success(detailedDto);
    }
}
