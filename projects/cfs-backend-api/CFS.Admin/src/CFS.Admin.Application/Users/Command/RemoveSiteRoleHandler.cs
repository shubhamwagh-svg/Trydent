using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class RemoveSiteRoleHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<RemoveSiteRoleCommand, Result>
{
    public async Task<Result> Handle(RemoveSiteRoleCommand request, CancellationToken ct)
    {
        var site = await repository.GetSiteAsync(request.SiteId, true, ct: ct);
        var user = await repository.GetUserAsync(request.UserId, ct: ct);
        var role = await repository.GetRoleAsync(request.Role, RoleScope.Site, ct);
        if (site is null || user is null || role is null) return Result.NotFound();
        if (!AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id)) return Result.Forbidden();
        var assignment = await repository.GetSiteRoleAssignmentAsync(user.DatabaseId, site.DatabaseId, role.Id, true, ct);
        if (assignment is null) return Result.NotFound();
        assignment.IsActive = false; user.TokenVersion++;
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, "SiteRoleRemoved", "User", user.Id.ToString(), site.Client.Id, site.Id, role.Name), ct);
        return Result.NoContent();
    }
}
