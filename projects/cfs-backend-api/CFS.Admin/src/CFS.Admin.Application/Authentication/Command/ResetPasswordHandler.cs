using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class ResetPasswordHandler(IAdminRepository repository, IUnitOfWork uow, IPasswordService passwords, ITokenService tokens, IRequestContext requestContext)
    : IRequestHandler<ResetPasswordCommand, Result>
{
    public async Task<Result> Handle(ResetPasswordCommand request, CancellationToken ct)
    {
        var reset = await repository.GetPasswordResetTokenByHashAsync(tokens.HashToken(request.Token), ct);
        if (reset is null || !reset.IsActive || !reset.User.IsActive || reset.User.Credential is null)
            return Result.Invalid([new ValidationError(nameof(request.Token), "Invalid or expired reset token.")]);
        reset.UsedAt = DateTimeOffset.UtcNow;
        reset.User.Credential.PasswordHash = passwords.Hash(reset.User, request.NewPassword);
        reset.User.Credential.PasswordChangedAt = DateTimeOffset.UtcNow;
        reset.User.Credential.MustChangePassword = false;
        reset.User.TokenVersion++;
        await repository.RevokeRefreshTokensForUserAsync(reset.UserDatabaseId, requestContext.IpAddress, ct);
        await uow.SaveChangesAsync(ct);
        return Result.NoContent();
    }
}
