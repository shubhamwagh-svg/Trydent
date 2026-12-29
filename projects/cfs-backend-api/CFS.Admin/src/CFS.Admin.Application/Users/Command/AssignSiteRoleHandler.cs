using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class AssignSiteRoleHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<AssignSiteRoleCommand, Result>
{
    public async Task<Result> Handle(AssignSiteRoleCommand request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(request.UserId, ct: ct);
        var site = await repository.GetSiteAsync(request.SiteId, true, ct: ct);
        var role = await repository.GetRoleAsync(request.Role, RoleScope.Site, ct);
        if (user is null || site is null || role is null) return Result.Invalid([new ValidationError("assignment", "Invalid user, site or site-scoped role.")]);
        if (!AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id)) return Result.Forbidden();
        var existing = await repository.GetSiteRoleAssignmentAsync(user.DatabaseId, site.DatabaseId, role.Id, false, ct);
        if (existing is null) repository.AddSiteRole(new UserSite { UserDatabaseId = user.DatabaseId, SiteDatabaseId = site.DatabaseId, RoleId = role.Id }); else existing.IsActive = true;
        user.TokenVersion++;
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, "SiteRoleAssigned", "User", user.Id.ToString(), site.Client.Id, site.Id, role.Name), ct);
        return Result.NoContent();
    }
}
