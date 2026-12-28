using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class SetUserActiveHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IRequestContext requestContext, IAuditService audit)
    : IRequestHandler<SetUserActiveCommand, Result>
{
    public async Task<Result> Handle(SetUserActiveCommand request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(request.UserId, UserLoad.Memberships, ct: ct);
        if (user is null) return Result.NotFound();
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin))
        {
            if (user.IsSystemAdmin) return Result.Forbidden();
            var allowedByClient = currentUser.IsInRole(SystemRoles.ClientAdmin) &&
                (user.ClientRoles.Any(x => x.IsActive && AuthorizationRules.CanManageClient(currentUser, x.Client.Id)) ||
                 user.UserSites.Any(x => x.IsActive && AuthorizationRules.CanManageClient(currentUser, x.Site.Client.Id)));
            var allowedBySite = currentUser.IsInRole(SystemRoles.SiteAdmin) &&
                user.UserSites.Any(x => x.IsActive && AuthorizationRules.CanManageSite(currentUser, x.Site.Client.Id, x.Site.Id));
            if (!allowedByClient && !allowedBySite) return Result.Forbidden();
        }
        user.IsActive = request.Active; user.TokenVersion++; user.UpdatedAt = DateTimeOffset.UtcNow;
        if (!request.Active) await repository.RevokeRefreshTokensForUserAsync(user.DatabaseId, requestContext.IpAddress, ct);
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, request.Active ? "UserActivated" : "UserDeactivated", "User", user.Id.ToString(), currentUser.ClientId), ct);
        return Result.NoContent();
    }
}
