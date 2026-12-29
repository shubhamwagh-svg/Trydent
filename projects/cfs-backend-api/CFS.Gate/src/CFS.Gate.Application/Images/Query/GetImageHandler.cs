using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Images.Dto;
using MediatR;

namespace CFS.Gate.Application.Images.Query;
public sealed class GetImageHandler(IVisitRepository repo,IRequestContextAccessor ctx):IRequestHandler<GetImageQuery,StoredImageDto?>
{
    public Task<StoredImageDto?> Handle(GetImageQuery r,CancellationToken ct)
    {
        var c=ctx.GetRequiredContext(GatePermissions.ImagesRead);return repo.GetImageAsync(c.ClientId,c.SiteId,r.VisitId,r.ImageId,ct);
    }
}
