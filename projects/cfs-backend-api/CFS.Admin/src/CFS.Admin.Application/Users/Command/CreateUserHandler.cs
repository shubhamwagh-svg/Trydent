using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class CreateUserHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IPasswordService passwords, IAuditService audit)
    : IRequestHandler<CreateUserCommand, Result<UserCreatedDto>>
{
    public async Task<Result<UserCreatedDto>> Handle(CreateUserCommand request, CancellationToken ct)
    {
        var isSystem = currentUser.IsInRole(SystemRoles.SystemAdmin);
        var isClientAdmin = currentUser.IsInRole(SystemRoles.ClientAdmin);
        var isSiteAdmin = currentUser.IsInRole(SystemRoles.SiteAdmin);
        if (!isSystem && !isClientAdmin && !isSiteAdmin) return Result<UserCreatedDto>.Forbidden();

        var requestedRole = string.IsNullOrWhiteSpace(request.Role) ? null : request.Role.Trim();
        var creatingSystemAdmin = string.Equals(requestedRole, SystemRoles.SystemAdmin, StringComparison.OrdinalIgnoreCase);
        var creatingClientAdmin = string.Equals(requestedRole, SystemRoles.ClientAdmin, StringComparison.OrdinalIgnoreCase);
        var usingSiteRoles = request.SiteRoles is { Count: > 0 };

        // Only an existing SystemAdmin may create another SystemAdmin.
        if (creatingSystemAdmin && !isSystem) return Result<UserCreatedDto>.Forbidden();

        var normalized = request.UserName.Trim().ToUpperInvariant();
        if (await repository.UserNameExistsAsync(normalized, ct: ct)) return Result<UserCreatedDto>.Conflict("Username already exists.");
        var normalizedEmail = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToUpperInvariant();
        if (normalizedEmail is not null && await repository.EmailExistsAsync(normalizedEmail, ct: ct)) return Result<UserCreatedDto>.Conflict("Email already exists.");

        Client? assignedClient = null;
        Site? assignedSite = null;
        Role? assignedRole = null;
        var siteAssignments = new List<(Site Site, Role Role)>();

        var hasClientAdminRequest = creatingClientAdmin
            || (usingSiteRoles && request.SiteRoles!.Any(s => string.Equals(s.Role?.Trim(), SystemRoles.ClientAdmin, StringComparison.OrdinalIgnoreCase)));

        if (hasClientAdminRequest)
        {
            var clientId = request.ClientId;
            if (!clientId.HasValue && request.SiteId.HasValue)
            {
                var site = await repository.GetSiteAsync(request.SiteId.Value, true, ct: ct);
                clientId = site?.Client?.Id;
            }
            if (!clientId.HasValue && usingSiteRoles)
            {
                var firstSiteId = request.SiteRoles!.FirstOrDefault()?.SiteId;
                if (firstSiteId.HasValue)
                {
                    var site = await repository.GetSiteAsync(firstSiteId.Value, true, ct: ct);
                    clientId = site?.Client?.Id;
                }
            }

            if (!clientId.HasValue)
                return Result<UserCreatedDto>.Invalid([new ValidationError(nameof(request.ClientId), "ClientId is required for ClientAdmin.")]);

            assignedClient = await repository.GetClientAsync(clientId.Value, ct: ct);
            if (assignedClient is null || !assignedClient.IsActive)
                return Result<UserCreatedDto>.Invalid([new ValidationError(nameof(request.ClientId), "Invalid or inactive client.")]);

            if (!AuthorizationRules.CanManageClient(currentUser, assignedClient.Id))
                return Result<UserCreatedDto>.Forbidden();

            assignedRole = await repository.GetRoleAsync(SystemRoles.ClientAdmin, RoleScope.Client, ct);
            if (assignedRole is null)
                return Result<UserCreatedDto>.Invalid([new ValidationError(nameof(request.Role), "ClientAdmin role is not configured.")]);
        }

        if (usingSiteRoles)
        {
            foreach (var assignment in request.SiteRoles!)
            {
                var roleName = assignment.Role.Trim();
                if (string.Equals(roleName, SystemRoles.ClientAdmin, StringComparison.OrdinalIgnoreCase))
                    continue;

                var site = await repository.GetSiteAsync(assignment.SiteId, true, ct: ct);
                if (site is null || !site.IsActive || !site.Client.IsActive)
                    return Result<UserCreatedDto>.Invalid([new ValidationError(nameof(request.SiteRoles), $"Invalid or inactive site '{assignment.SiteId}'.")]);

                if (!AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id))
                    return Result<UserCreatedDto>.Forbidden();

                var role = await repository.GetRoleAsync(roleName, RoleScope.Site, ct);
                if (role is null)
                    return Result<UserCreatedDto>.Invalid([new ValidationError(nameof(request.SiteRoles), $"Role '{roleName}' is not a valid site role for site '{assignment.SiteId}'.")]);

                siteAssignments.Add((site, role));
            }
        }
        else if (!creatingSystemAdmin && !hasClientAdminRequest && request.SiteId.HasValue)
        {
            assignedSite = await repository.GetSiteAsync(request.SiteId.Value, true, ct: ct);
            if (assignedSite is null || !assignedSite.IsActive || !assignedSite.Client.IsActive)
                return Result<UserCreatedDto>.Invalid([new ValidationError(nameof(request.SiteId), "Invalid or inactive site.")]);

            if (!AuthorizationRules.CanManageSite(currentUser, assignedSite.Client.Id, assignedSite.Id))
                return Result<UserCreatedDto>.Forbidden();

            var roleName = string.IsNullOrWhiteSpace(requestedRole) ? SystemRoles.User : requestedRole;
            assignedRole = await repository.GetRoleAsync(roleName, RoleScope.Site, ct);
            if (assignedRole is null)
                return Result<UserCreatedDto>.Invalid([new ValidationError(nameof(request.Role), "Invalid site role.")]);
        }
        else if (!creatingSystemAdmin && !hasClientAdminRequest && !string.IsNullOrWhiteSpace(requestedRole))
        {
            return Result<UserCreatedDto>.Invalid([new ValidationError(nameof(request.SiteId), "SiteId is required for site-scoped roles.")]);
        }

        var user = new User
        {
            UserName = request.UserName.Trim(),
            NormalizedUserName = normalized,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant(),
            NormalizedEmail = normalizedEmail,
            MobileNumber = string.IsNullOrWhiteSpace(request.MobileNumber) ? null : request.MobileNumber.Trim(),
            IsSystemAdmin = creatingSystemAdmin
        };

        user.Credential = new UserCredential
        {
            User = user,
            PasswordHash = passwords.Hash(user, request.Password),
            MustChangePassword = false
        };

        if (assignedClient is not null && assignedRole is not null && assignedRole.Scope == RoleScope.Client)
        {
            user.ClientRoles.Add(new UserClientRole
            {
                User = user,
                Client = assignedClient,
                Role = assignedRole
            });
        }

        foreach (var (site, role) in siteAssignments)
        {
            user.UserSites.Add(new UserSite
            {
                User = user,
                Site = site,
                Role = role
            });
        }

        if (assignedSite is not null && assignedRole is not null && assignedRole.Scope == RoleScope.Site)
        {
            user.UserSites.Add(new UserSite
            {
                User = user,
                Site = assignedSite,
                Role = assignedRole
            });
        }

        repository.AddUser(user);
        await uow.SaveChangesAsync(ct);

        var firstSiteAssignment = siteAssignments.FirstOrDefault();
        var auditClientId = assignedClient?.Id ?? assignedSite?.Client.Id ?? firstSiteAssignment.Site?.Client.Id ?? currentUser.ClientId;
        var auditSiteId = assignedSite?.Id ?? firstSiteAssignment.Site?.Id;
        var auditRole = creatingSystemAdmin
            ? SystemRoles.SystemAdmin
            : usingSiteRoles
                ? string.Join(",", siteAssignments.Select(x => $"{x.Role.Name}@{x.Site.Id}"))
                : assignedRole?.Name;

        await audit.WriteAsync(new(currentUser.UserId, "UserCreated", "User", user.Id.ToString(), auditClientId, auditSiteId, auditRole), ct);
        return Result<UserCreatedDto>.Success(new(user.Id, user.UserName));
    }
}
