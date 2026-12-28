using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public interface IAccessTokenValidator
{
    Task<AccessTokenValidationResult> ValidateAsync(AccessTokenValidationRequest request, CancellationToken ct = default);
}

public interface IAccessTokenValidationCache
{
    bool TryGetValid(AccessTokenValidationRequest request, out AccessTokenValidationResult? result);
    void SetValid(AccessTokenValidationRequest request, AccessTokenValidationResult result);
}

internal sealed class NullAccessTokenValidationCache : IAccessTokenValidationCache
{
    public static readonly NullAccessTokenValidationCache Instance = new();
    public bool TryGetValid(AccessTokenValidationRequest request, out AccessTokenValidationResult? result)
    {
        result = null;
        return false;
    }

    public void SetValid(AccessTokenValidationRequest request, AccessTokenValidationResult result) { }
}
