using Ardalis.Result;
using CFS.Admin.Application.Abstractions;
using CFS.Admin.Application.Common;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FluentValidation;
using Mapster;
using MediatR;

namespace CFS.Admin.Application.Authentication;

public sealed class GetMySitesHandler(IAdminRepository repository, ICurrentUser currentUser) : IRequestHandler<GetMySitesQuery, Result<IReadOnlyList<SiteAccessDto>>>
{
    public async Task<Result<IReadOnlyList<SiteAccessDto>>> Handle(GetMySitesQuery request, CancellationToken ct)
    {
        var user = await repository.GetUserAsync(currentUser.UserId, ct: ct);
        if (user is null) return Result<IReadOnlyList<SiteAccessDto>>.NotFound();
        var sites = await repository.GetAccessibleSitesAsync(user.DatabaseId, user.IsSystemAdmin, ct);
        var dto = sites.Where(x => x.IsActive).Select(x => new SiteAccessDto(x.Id, x.Name, x.Code, x.Client.Id, x.Client.Name)).Distinct().ToList();
        return Result<IReadOnlyList<SiteAccessDto>>.Success(dto);
    }
}
