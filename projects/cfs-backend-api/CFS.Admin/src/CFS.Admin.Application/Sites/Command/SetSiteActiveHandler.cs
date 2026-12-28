using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Sites;

public sealed class SetSiteActiveHandler(IAdminRepository repository, IUnitOfWork uow, ICurrentUser currentUser, IAuditService audit)
    : IRequestHandler<SetSiteActiveCommand, Result>
{
    public async Task<Result> Handle(SetSiteActiveCommand request, CancellationToken ct)
    {
        var site = await repository.GetSiteAsync(request.SiteId, true, ct: ct);
        if (site is null) return Result.NotFound();
        if (!AuthorizationRules.CanManageSite(currentUser, site.Client.Id, site.Id)) return Result.Forbidden();
        site.IsActive = request.Active;
        site.UpdatedAt = DateTimeOffset.UtcNow;
        await uow.SaveChangesAsync(ct);
        await audit.WriteAsync(new(currentUser.UserId, request.Active ? "SiteActivated" : "SiteDeactivated", "Site", site.Id.ToString(), site.Client.Id, site.Id), ct);
        return Result.NoContent();
    }
}
