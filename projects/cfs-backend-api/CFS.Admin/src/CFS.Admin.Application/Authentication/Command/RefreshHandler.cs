using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class RefreshHandler(
    IAdminRepository repository,
    IUnitOfWork uow,
    ITokenService tokens,
    IAuthenticationSettings settings,
    IRequestContext requestContext,
    IAuditService audit)
    : IRequestHandler<RefreshCommand, Result<TokenDto>>
{
    public async Task<Result<TokenDto>> Handle(RefreshCommand request, CancellationToken ct)
    {
        var old = await repository.GetRefreshTokenByHashAsync(tokens.HashToken(request.RefreshToken), ct);
        if (old is null) return Result<TokenDto>.Unauthorized();
        if (old.RevokedAt is not null)
        {
            await repository.RevokeRefreshFamilyAsync(old.FamilyId, requestContext.IpAddress, ct);
            await audit.WriteAsync(new(old.User.Id, "RefreshTokenReuseDetected", "RefreshToken", old.Id.ToString()), ct);
            return Result<TokenDto>.Unauthorized();
        }
        if (old.ExpiresAt <= DateTimeOffset.UtcNow || !old.User.IsActive)
            return Result<TokenDto>.Unauthorized();

        var rawRefresh = tokens.NewOpaqueToken();
        var next = new RefreshToken
        {
            UserDatabaseId = old.UserDatabaseId,
            User = old.User,
            TokenHash = tokens.HashToken(rawRefresh),
            FamilyId = old.FamilyId,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(settings.RefreshTokenDays),
            CreatedByIp = requestContext.IpAddress
        };
        old.RevokedAt = DateTimeOffset.UtcNow;
        old.RevokedByIp = requestContext.IpAddress;
        old.ReplacedByTokenId = next.Id;
        repository.AddRefreshToken(next);
        var userAccess = await repository.GetUserAccessSnapshotAsync(old.User.DatabaseId, old.User.IsSystemAdmin, ct);
        var access = tokens.CreateAccessToken(old.User, null, null, userAccess.Roles, userAccess);
        await uow.SaveChangesAsync(ct);
        return Result<TokenDto>.Success(new(access.Token, rawRefresh, access.ExpiresAt));
    }
}
