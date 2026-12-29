using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class SelectContextHandler(IAdminRepository repository, ICurrentUser currentUser, ITokenService tokens, IAuditService audit)
    : IRequestHandler<SelectContextCommand, Result<ContextTokenDto>>
{
    public async Task<Result<ContextTokenDto>> Handle(SelectContextCommand request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(currentUser.UserId, ct: ct);
        if (user is null || !user.IsActive) return Result<ContextTokenDto>.Unauthorized();
        var client = await repository.GetClientAsync(request.ClientId, false, ct);
        if (client is null || !client.IsActive) return Result<ContextTokenDto>.NotFound();

        var systemAdmin = user.IsSystemAdmin;
        var clientAdmin = await repository.HasClientRoleAsync(user.DatabaseId, client.DatabaseId, SystemRoles.ClientAdmin, ct);
        var roles = new List<string>();
        if (systemAdmin) roles.Add(SystemRoles.SystemAdmin);
        if (clientAdmin) roles.Add(SystemRoles.ClientAdmin);

        if (request.SiteId.HasValue)
        {
            var site = await repository.GetSiteAsync(request.SiteId.Value, true, false, ct);
            if (site is null || !site.IsActive || site.ClientDatabaseId != client.DatabaseId)
                return Result<ContextTokenDto>.Invalid([new ValidationError(nameof(request.SiteId), "Site does not belong to the selected client or is inactive.")]);
            var siteRoles = await repository.GetSiteRoleNamesAsync(user.DatabaseId, site.DatabaseId, ct);
            roles.AddRange(siteRoles);
            if (!systemAdmin && !clientAdmin && siteRoles.Count == 0) return Result<ContextTokenDto>.Forbidden();
        }
        else if (!systemAdmin && !clientAdmin)
            return Result<ContextTokenDto>.Forbidden();

        var userAccess = await repository.GetUserAccessSnapshotAsync(user.DatabaseId, user.IsSystemAdmin, ct);
        var access = tokens.CreateAccessToken(user, client.Id, request.SiteId, roles, userAccess);
        await audit.WriteAsync(new(user.Id, "ContextSelected", "Client", client.Id.ToString(), client.Id, request.SiteId), ct);
        return Result<ContextTokenDto>.Success(new(access.Token, access.ExpiresAt));
    }
}
