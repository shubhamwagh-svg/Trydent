using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Sites;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Sites;

public sealed class SetSiteActiveEndpoint(ISender sender) : Endpoint<SetSiteActiveRequest>
{
    public override void Configure()
    {
        Patch("/api/sites/{SiteId:guid}/active/{Active:bool}");
        Roles(EndpointAccess.SitesUpdateOrActivate);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Activate or deactivate a site";
            s.Description = "Sets the active boolean flag for the specified site.";
        });
    }
    public override async Task HandleAsync(SetSiteActiveRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<SetSiteActiveCommand>(), ct));
}
