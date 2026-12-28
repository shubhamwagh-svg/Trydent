using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class UpdateUserHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<UpdateUserCommand, Result>
{
    public async Task<Result> Handle(UpdateUserCommand request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(request.UserId, UserLoad.Memberships, ct: ct);
        if (user is null) return Result.NotFound();
        Guid? auditClient = null;

        if (!currentUser.IsInRole(SystemRoles.SystemAdmin))
        {
            if (user.IsSystemAdmin) return Result.Forbidden();

            var allowed = false;
            if (currentUser.IsInRole(SystemRoles.ClientAdmin))
            {
                foreach (var clientRole in user.ClientRoles.Where(x => x.IsActive))
                    if (AuthorizationRules.CanManageClient(currentUser, clientRole.Client.Id)) { allowed = true; auditClient = clientRole.Client.Id; break; }
                if (!allowed)
                    foreach (var siteRole in user.UserSites.Where(x => x.IsActive))
                        if (AuthorizationRules.CanManageClient(currentUser, siteRole.Site.Client.Id)) { allowed = true; auditClient = siteRole.Site.Client.Id; break; }
            }

            if (!allowed && currentUser.IsInRole(SystemRoles.SiteAdmin))
                allowed = user.UserSites.Any(x => x.IsActive && AuthorizationRules.CanManageSite(currentUser, x.Site.Client.Id, x.Site.Id));

            if (!allowed) return Result.Forbidden();
        }

        var normalizedEmail = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToUpperInvariant();
        if (normalizedEmail is not null && await repository.EmailExistsAsync(normalizedEmail, user.Id, ct)) return Result.Conflict("Email already exists.");

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        user.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant();
        user.NormalizedEmail = normalizedEmail;
        user.MobileNumber = string.IsNullOrWhiteSpace(request.MobileNumber) ? null : request.MobileNumber.Trim();
        if (request.Designation != null) user.Designation = request.Designation.Trim();
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            user.Status = request.Status;
            user.IsActive = request.Status == "Active";
        }
        user.UpdatedAt = DateTimeOffset.UtcNow;
        user.UpdatedBy = currentUser.UserName;

        var siteMembershipsChanged = false;
        if (request.SiteRoles is not null)
        {
            var requestedAssignments = new List<(Site Site, Role Role)>();

            // Validate the complete requested assignment set before modifying the tracked entity.
            foreach (var assignment in request.SiteRoles)
            {
                var site = await repository.GetSiteAsync(assignment.SiteId, true, ct: ct);
                if (site is null || !site.IsActive || !site.Client.IsActive)
                    return Result.Invalid([new ValidationError(nameof(request.SiteRoles), $"Invalid or inactive site '{assignment.SiteId}'.")]);

                if (!AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id))
                    return Result.Forbidden();

                var roleName = assignment.Role.Trim();
                var role = await repository.GetRoleAsync(roleName, RoleScope.Site, ct);
                if (role is null)
                    return Result.Invalid([new ValidationError(nameof(request.SiteRoles), $"Role '{roleName}' is not a valid site role for site '{assignment.SiteId}'.")]);

                requestedAssignments.Add((site, role));
                auditClient ??= site.Client.Id;
            }

            var requestedKeys = requestedAssignments
                .Select(x => (x.Site.DatabaseId, x.Role.Id))
                .ToHashSet();

            // SiteRoles is authoritative only inside the caller's authorized scope.
            // Assignments outside that scope are deliberately left unchanged.
            var manageableExistingAssignments = user.UserSites
                .Where(x => currentUser.IsInRole(SystemRoles.SystemAdmin) ||
                    AuthorizationRules.CanManageSite(currentUser, x.Site.Client.Id, x.Site.Id))
                .ToList();

            foreach (var existing in manageableExistingAssignments)
            {
                var shouldBeActive = requestedKeys.Contains((existing.SiteDatabaseId, existing.RoleId));
                if (existing.IsActive != shouldBeActive)
                {
                    existing.IsActive = shouldBeActive;
                    existing.UpdatedAt = DateTimeOffset.UtcNow;
                    siteMembershipsChanged = true;
                }
            }

            foreach (var (site, role) in requestedAssignments)
            {
                var existing = user.UserSites.FirstOrDefault(x =>
                    x.SiteDatabaseId == site.DatabaseId && x.RoleId == role.Id);

                if (existing is null)
                {
                    user.UserSites.Add(new UserSite
                    {
                        User = user,
                        Site = site,
                        Role = role,
                        IsActive = true
                    });
                    siteMembershipsChanged = true;
                }
                else if (!existing.IsActive)
                {
                    existing.IsActive = true;
                    existing.UpdatedAt = DateTimeOffset.UtcNow;
                    siteMembershipsChanged = true;
                }
            }

            if (siteMembershipsChanged)
                user.TokenVersion++;
        }

        await uow.SaveChangesAsync(ct);

        var auditDetail = request.SiteRoles is null
            ? null
            : string.Join(",", request.SiteRoles.Select(x => $"{x.Role}@{x.SiteId}"));
        await audit.WriteAsync(new(currentUser.UserId, "UserUpdated", "User", user.Id.ToString(), auditClient, Detail: auditDetail), ct);
        return Result.NoContent();
    }
}
