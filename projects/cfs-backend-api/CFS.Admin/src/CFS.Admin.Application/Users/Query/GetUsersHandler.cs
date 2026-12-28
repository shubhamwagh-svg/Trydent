using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class GetUsersHandler(IAdminRepository repository, ICurrentUser currentUser)
    : IRequestHandler<GetUsersQuery, Result<IReadOnlyList<UserSummaryDto>>>
{
    public async Task<Result<IReadOnlyList<UserSummaryDto>>> Handle(GetUsersQuery request, CancellationToken ct)
    {
        var client = await repository.GetClientAsync(request.ClientId, false, ct);
        if (client is null) return Result<IReadOnlyList<UserSummaryDto>>.NotFound();
        IReadOnlyList<User> users;
        var requestedSite = request.SiteId.HasValue
            ? await repository.GetSiteAsync(request.SiteId.Value, true, false, ct)
            : null;
        if (request.SiteId.HasValue)
        {
            var site = requestedSite;
            if (site is null || site.ClientDatabaseId != client.DatabaseId)
                return Result<IReadOnlyList<UserSummaryDto>>.Invalid([new ValidationError(nameof(request.SiteId), "Site does not belong to client.")]);
            if (!AuthorizationRules.CanManageSite(currentUser, client.Id, site.Id))
                return Result<IReadOnlyList<UserSummaryDto>>.Forbidden();

            var siteUsers = await repository.GetUsersBySiteAsync(site.DatabaseId, ct);

            // A ClientAdmin is assigned at CLIENT scope (UserClientRoles), not
            // directly to UserSites. Therefore a site-filtered query normally
            // does not include ClientAdmin users.
            //
            // For SystemAdmin only, include the active ClientAdmin(s) of the
            // site's parent client in addition to the directly assigned site users.
            if (currentUser.IsInRole(SystemRoles.SystemAdmin))
            {
                var clientUsers = await repository.GetUsersByClientAsync(client.DatabaseId, ct);

                var clientAdmins = clientUsers
                    .Where(u => u.IsActive &&
                        u.ClientRoles.Any(cr =>
                            cr.IsActive &&
                            cr.ClientDatabaseId == client.DatabaseId &&
                            string.Equals(
                                cr.Role.Name,
                                SystemRoles.ClientAdmin,
                                StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                users = siteUsers
                    .Concat(clientAdmins)
                    .DistinctBy(u => u.Id)
                    .ToList();
            }
            else
            {
                users = siteUsers;
            }
        }
        else
        {
            if (AuthorizationRules.CanManageClient(currentUser, client.Id))
            {
                users = await repository.GetUsersByClientAsync(client.DatabaseId, ct);
            }
            else if (currentUser.IsInRole(SystemRoles.SiteAdmin))
            {
                var allowedSites = await repository.GetSitesByClientAsync(client.DatabaseId, ct);
                var allowedSiteDbIds = allowedSites
                    .Where(x => AuthorizationRules.CanManageSite(currentUser, client.Id, x.Id))
                    .Select(x => x.DatabaseId)
                    .ToList();
                if (allowedSiteDbIds.Count == 0) return Result<IReadOnlyList<UserSummaryDto>>.Forbidden();
                users = await repository.GetUsersBySitesAsync(allowedSiteDbIds, ct);
            }
            else return Result<IReadOnlyList<UserSummaryDto>>.Forbidden();
        }

        var dto = users
            .DistinctBy(x => x.Id)
            .OrderBy(x => x.UserName)
            .Select(x => ToSummary(x, client, requestedSite, currentUser))
            .ToList();

        return Result<IReadOnlyList<UserSummaryDto>>.Success(dto);
    }

    private static UserSummaryDto ToSummary(User user, Client client, Site? requestedSite, ICurrentUser currentUser)
    {
        // Only expose site memberships that are inside the requested client and
        // are visible to the caller. This prevents a SiteAdmin from seeing
        // memberships/roles from another site or another client.
        var visibleSiteRoles = user.UserSites
            .Where(x => x.IsActive && x.Site.ClientDatabaseId == client.DatabaseId);

        if (requestedSite is not null)
        {
            visibleSiteRoles = visibleSiteRoles.Where(x => x.SiteDatabaseId == requestedSite.DatabaseId);
        }
        else if (!AuthorizationRules.CanManageClient(currentUser, client.Id))
        {
            visibleSiteRoles = visibleSiteRoles.Where(x =>
                AuthorizationRules.CanManageSite(currentUser, client.Id, x.Site.Id));
        }

        var siteRoles = visibleSiteRoles
            .OrderBy(x => x.Site.Name)
            .ThenBy(x => x.Role.Name)
            .Select(x => new UserSiteRoleDto(x.Site.Id, x.Site.Name, x.Role.Name))
            .ToList();

        var siteIds = siteRoles
            .Select(x => x.SiteId)
            .Distinct()
            .ToList();

        var roles = siteRoles
            .Select(x => x.Role)
            .ToList();

        // Client-level roles are visible only to callers who can manage the
        // requested client (SystemAdmin/ClientAdmin for that client).
        if (AuthorizationRules.CanManageClient(currentUser, client.Id))
        {
            roles.AddRange(user.ClientRoles
                .Where(x => x.IsActive && x.ClientDatabaseId == client.DatabaseId)
                .Select(x => x.Role.Name));
        }

        roles = roles
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .ToList();

        return new UserSummaryDto(
            user.Id,
            user.UserName,
            user.FirstName,
            user.LastName,
            user.Email,
            user.MobileNumber,
            user.IsActive,
            siteIds,
            roles,
            siteRoles);
    }
}
