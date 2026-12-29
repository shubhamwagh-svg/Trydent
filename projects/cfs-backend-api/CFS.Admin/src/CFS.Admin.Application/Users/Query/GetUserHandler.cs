using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class GetUserHandler(IAdminRepository repository, ICurrentUser currentUser)
    : IRequestHandler<GetUserQuery, Result<UserDetailsDto>>
{
    public async Task<Result<UserDetailsDto>> Handle(GetUserQuery request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(request.UserId, UserLoad.Memberships, false, ct);
        if (user is null) return Result<UserDetailsDto>.NotFound();
        if (currentUser.IsInRole(SystemRoles.SystemAdmin)) return Result<UserDetailsDto>.Success(ToDetails(user, null, null));

        if (currentUser.IsInRole(SystemRoles.ClientAdmin))
        {
            var clientId = user.ClientRoles.Where(x => x.IsActive).Select(x => x.Client.Id)
                .Concat(user.UserSites.Where(x => x.IsActive).Select(x => x.Site.Client.Id))
                .Distinct()
                .FirstOrDefault(x => AuthorizationRules.CanManageClient(currentUser, x));
            if (clientId != Guid.Empty)
            {
                var client = await repository.GetClientAsync(clientId, false, ct);
                if (client is not null) return Result<UserDetailsDto>.Success(ToDetails(user, client.DatabaseId, null));
            }
        }

        if (currentUser.IsInRole(SystemRoles.SiteAdmin))
        {
            var siteMembership = user.UserSites.FirstOrDefault(x => x.IsActive &&
                AuthorizationRules.CanManageSite(currentUser, x.Site.Client.Id, x.Site.Id));
            if (siteMembership is not null)
                return Result<UserDetailsDto>.Success(ToDetails(user, siteMembership.Site.ClientDatabaseId, siteMembership.SiteDatabaseId));
        }

        return Result<UserDetailsDto>.Forbidden();
    }

    private static UserDetailsDto ToDetails(User user, long? clientDatabaseId, long? siteDatabaseId)
    {
        var clientRoles = user.ClientRoles.Where(x => x.IsActive && (!clientDatabaseId.HasValue || x.ClientDatabaseId == clientDatabaseId.Value))
            .Select(x => new UserClientRoleDto(x.Client.Id, x.Client.Name, x.Role.Name)).ToList();
        var siteRoles = user.UserSites.Where(x => x.IsActive && (!clientDatabaseId.HasValue || x.Site.ClientDatabaseId == clientDatabaseId.Value) && (!siteDatabaseId.HasValue || x.SiteDatabaseId == siteDatabaseId.Value))
            .Select(x => new UserSiteRoleDto(x.Site.Id, x.Site.Name, x.Role.Name)).ToList();
        return new(user.Id, user.UserName, user.FirstName, user.LastName, user.Email, user.MobileNumber, user.IsActive, user.IsSystemAdmin, clientRoles, siteRoles);
    }
}
