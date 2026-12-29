using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class AssignSiteRoleEndpoint(ISender sender) : Endpoint<AssignSiteRoleRequest>
{
    public override void Configure()
    {
        Post("/api/users/{UserId:guid}/site-roles");
        Roles(EndpointAccess.SiteRoleAssignment);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Assign site role to user";
            s.Description = "Grants a site-scoped role to the specified user for the given site.";
        });
    }
    public override async Task HandleAsync(AssignSiteRoleRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<AssignSiteRoleCommand>(), ct));
}
