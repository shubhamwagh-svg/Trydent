using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class GetMeHandler(IAdminRepository repository, ICurrentUser currentUser) : IRequestHandler<GetMeQuery, Result<MeDto>>
{
    public async Task<Result<MeDto>> Handle(GetMeQuery request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(currentUser.UserId, UserLoad.Basic, false, ct);
        if (user is null) return Result<MeDto>.NotFound();
        return Result<MeDto>.Success(new(user.Id, user.UserName, user.FirstName, user.LastName, user.Email, user.IsActive, user.IsSystemAdmin, currentUser.ClientId, currentUser.SiteId));
    }
}
