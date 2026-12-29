using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class ForgotPasswordHandler(IAdminRepository repository, IUnitOfWork uow, ITokenService tokens, IAuthenticationSettings settings, IPasswordResetNotifier notifier)
    : IRequestHandler<ForgotPasswordCommand, Result>
{
    public async Task<Result> Handle(ForgotPasswordCommand request, CancellationToken ct)
    {
        var value = request.UserNameOrEmail.Trim().ToUpperInvariant();
        var user = await repository.GetUserByNormalizedLoginAsync(value, ct);
        if (user is not null && user.IsActive)
        {
            await repository.InvalidatePasswordResetTokensAsync(user.DatabaseId, ct);
            var raw = tokens.NewOpaqueToken();
            repository.AddPasswordResetToken(new PasswordResetToken
            {
                UserDatabaseId = user.DatabaseId,
                User = user,
                TokenHash = tokens.HashToken(raw),
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(settings.PasswordResetTokenMinutes)
            });
            await uow.SaveChangesAsync(ct);
            if (!string.IsNullOrWhiteSpace(user.Email)) await notifier.SendAsync(user.Email, user.UserName, raw, ct);
        }
        return Result.Success(); // deliberately identical response to prevent account enumeration
    }
}
