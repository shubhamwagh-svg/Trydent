using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class RemoveSiteRoleEndpoint(ISender sender) : Endpoint<RemoveSiteRoleRequest>
{
    public override void Configure()
    {
        Delete("/api/users/{UserId:guid}/site-roles/{SiteId:guid}/{Role}");
        Roles(EndpointAccess.SiteRoleAssignment);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Remove site role from user";
            s.Description = "Revokes the specified site-scoped role from the user for the given site.";
        });
    }
    public override async Task HandleAsync(RemoveSiteRoleRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<RemoveSiteRoleCommand>(), ct));
}
