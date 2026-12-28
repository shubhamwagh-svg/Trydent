using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class ChangePasswordHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IPasswordService passwords, IRequestContext requestContext, IAuditService audit)
    : IRequestHandler<ChangePasswordCommand, Result>
{
    public async Task<Result> Handle(ChangePasswordCommand request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(currentUser.UserId, UserLoad.Credential, ct: ct);
        if (user is null || user.Credential is null || !passwords.Verify(user, user.Credential.PasswordHash, request.CurrentPassword))
            return Result.Unauthorized();
        user.Credential.PasswordHash = passwords.Hash(user, request.NewPassword);
        user.Credential.PasswordChangedAt = DateTimeOffset.UtcNow;
        user.Credential.MustChangePassword = false;
        user.TokenVersion++;
        await repository.RevokeRefreshTokensForUserAsync(user.DatabaseId, requestContext.IpAddress, ct);
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(user.Id, "PasswordChanged", "User", user.Id.ToString()), ct);
        return Result.NoContent();
    }
}
