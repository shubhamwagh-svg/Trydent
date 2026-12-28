using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using MediatR;

namespace CFS.Admin.Application.Users;

public sealed class SetSystemAdminHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IRequestContext requestContext, IAuditService audit)
    : IRequestHandler<SetSystemAdminCommand, Result>
{
    public async Task<Result> Handle(SetSystemAdminCommand request, CancellationToken ct)
    {
        if (!currentUser.IsInRole(SystemRoles.SystemAdmin)) return Result.Forbidden();
        if (request.UserId == currentUser.UserId && !request.Active) return Result.Invalid([new ValidationError(nameof(request.Active), "You cannot remove your own SystemAdmin access.")]);
        var user = await repository.GetUserAsync(request.UserId, ct: ct);
        if (user is null) return Result.NotFound();
        user.IsSystemAdmin = request.Active; user.TokenVersion++;
        await repository.RevokeRefreshTokensForUserAsync(user.DatabaseId, requestContext.IpAddress, ct);
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, request.Active ? "SystemAdminGranted" : "SystemAdminRevoked", "User", user.Id.ToString()), ct);
        return Result.NoContent();
    }
}
