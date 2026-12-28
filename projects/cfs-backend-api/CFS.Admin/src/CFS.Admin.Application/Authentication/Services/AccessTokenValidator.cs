using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class AccessTokenValidator(
    IAdminRepository repository,
    IAccessTokenValidationCache? validationCache = null) : IAccessTokenValidator
{
    public async Task<AccessTokenValidationResult> ValidateAsync(AccessTokenValidationRequest request, CancellationToken ct = default)
    {
        if (validationCache is not null &&
            validationCache.TryGetValid(request, out var cached) &&
            cached is not null)
        {
            return cached;
        }

        var user = await repository.GetUserAsync(request.UserId, UserLoad.Credential, false, ct);
        if (user is null || user.Credential is null || !user.IsActive || user.TokenVersion != request.TokenVersion)
            return new(false, "Token is no longer valid.");

        if (request.ClientId.HasValue)
        {
            var client = await repository.GetClientAsync(request.ClientId.Value, false, ct);
            if (client is null || !client.IsActive)
                return new(false, "The selected client is inactive or no longer exists.");

            if (request.SiteId.HasValue)
            {
                var site = await repository.GetSiteAsync(request.SiteId.Value, true, false, ct);
                if (site is null || !site.IsActive || site.ClientDatabaseId != client.DatabaseId)
                    return new(false, "The selected site is inactive, no longer exists, or does not belong to the selected client.");
            }
        }
        else if (request.SiteId.HasValue)
            return new(false, "A site context cannot exist without a client context.");

        var valid = new AccessTokenValidationResult(true);
        validationCache?.SetValid(request, valid);
        return valid;
    }
}
