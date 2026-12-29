using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Sites;

public sealed class GetSitesHandler(IAdminRepository repository, ICurrentUser currentUser)
    : IRequestHandler<GetSitesQuery, Result<IReadOnlyList<SiteDto>>>
{
    public async Task<Result<IReadOnlyList<SiteDto>>> Handle(GetSitesQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Result<IReadOnlyList<SiteDto>>.Unauthorized();

        var targetClientId = request.ClientId.HasValue && request.ClientId.Value != Guid.Empty
            ? request.ClientId.Value
            : currentUser.ClientId;

        if (targetClientId.HasValue && targetClientId.Value != Guid.Empty)
        {
            var client = await repository.GetClientAsync(targetClientId.Value, false, ct);
            if (client is null) return Result<IReadOnlyList<SiteDto>>.NotFound();

            var sites = await repository.GetSitesByClientAsync(client.DatabaseId, ct);
            if (AuthorizationRules.CanManageClient(currentUser, client.Id))
            {
                return Result<IReadOnlyList<SiteDto>>.Success(
                    sites.OrderBy(x => x.Name)
                         .Select(x => new SiteDto(x.Id, x.Name, x.Code, x.IsActive, x.AutoTask, x.AutoTaskUpdatedBy, x.AutoTaskUpdatedTime))
                         .ToList());
            }

            var allowed = sites
                .Where(x => AuthorizationRules.CanManageSite(currentUser, client.Id, x.Id)
                         || currentUser.AssignedSiteIds.Contains(x.Id)
                         || currentUser.SiteId == x.Id)
                .OrderBy(x => x.Name)
                .Select(x => new SiteDto(x.Id, x.Name, x.Code, x.IsActive, x.AutoTask, x.AutoTaskUpdatedBy, x.AutoTaskUpdatedTime))
                .ToList();

            return allowed.Count > 0
                ? Result<IReadOnlyList<SiteDto>>.Success(allowed)
                : Result<IReadOnlyList<SiteDto>>.Forbidden();
        }

        // When no specific clientId is requested, return accessible sites across all clients
        var user = await repository.GetUserAsync(currentUser.UserId, ct: ct);
        if (user is null) return Result<IReadOnlyList<SiteDto>>.Unauthorized();

        var accessibleSites = await repository.GetAccessibleSitesAsync(user.DatabaseId, user.IsSystemAdmin, ct);
        return Result<IReadOnlyList<SiteDto>>.Success(
            accessibleSites.OrderBy(x => x.Name)
                           .Select(x => new SiteDto(x.Id, x.Name, x.Code, x.IsActive, x.AutoTask, x.AutoTaskUpdatedBy, x.AutoTaskUpdatedTime))
                           .ToList());
    }
}
