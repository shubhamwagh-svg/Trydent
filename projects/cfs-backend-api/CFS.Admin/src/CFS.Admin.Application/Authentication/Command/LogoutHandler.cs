using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class LogoutHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IRequestContext requestContext, IAuditService audit)
    : IRequestHandler<LogoutCommand, Result>
{
    public async Task<Result> Handle(LogoutCommand request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(currentUser.UserId, ct: ct);
        if (user is null) return Result.NoContent();
        await repository.RevokeRefreshTokensForUserAsync(user.DatabaseId, requestContext.IpAddress, ct);
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(user.Id, "LogoutAllSessions", "User", user.Id.ToString()), ct);
        return Result.NoContent();
    }
}
