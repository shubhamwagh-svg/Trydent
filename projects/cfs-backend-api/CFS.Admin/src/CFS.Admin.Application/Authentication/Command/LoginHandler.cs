using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class LoginHandler(
    IAdminRepository repository,
    IUnitOfWork uow,
    IPasswordService passwords,
    ITokenService tokens,
    IAuthenticationSettings settings,
    IRequestContext requestContext,
    IAuditService audit)
    : IRequestHandler<LoginCommand, Result<TokenDto>>
{
    public async Task<Result<TokenDto>> Handle(LoginCommand request, CancellationToken ct)
    {
        var normalized = request.UserName.Trim().ToUpperInvariant();
        var user = await repository.GetUserByNormalizedLoginAsync(normalized, ct);
        if (user is null || !user.IsActive || user.Credential is null)
            return Result<TokenDto>.Unauthorized();

        if (user.LockoutEnd > DateTimeOffset.UtcNow)
            throw new AccountLockedException("Account is temporarily locked.");

        if (!passwords.Verify(user, user.Credential.PasswordHash, request.Password))
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= 5)
            {
                user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
                user.FailedLoginCount = 0;
            }
            await uow.SaveChangesAsync(ct);
            await audit.WriteAsync(new(user.Id, "LoginFailed", "User", user.Id.ToString()), ct);
            return Result<TokenDto>.Unauthorized();
        }

        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
        user.LastLoginAt = DateTimeOffset.UtcNow;
        var userAccess = await repository.GetUserAccessSnapshotAsync(user.DatabaseId, user.IsSystemAdmin, ct);
        var access = tokens.CreateAccessToken(user, null, null, userAccess.Roles, userAccess);
        var rawRefresh = tokens.NewOpaqueToken();
        repository.AddRefreshToken(new RefreshToken
        {
            UserDatabaseId = user.DatabaseId,
            User = user,
            TokenHash = tokens.HashToken(rawRefresh),
            FamilyId = Guid.NewGuid(),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(settings.RefreshTokenDays),
            CreatedByIp = requestContext.IpAddress
        });
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(user.Id, "LoginSucceeded", "User", user.Id.ToString()), ct);
        return Result<TokenDto>.Success(new(access.Token, rawRefresh, access.ExpiresAt));
    }
}
