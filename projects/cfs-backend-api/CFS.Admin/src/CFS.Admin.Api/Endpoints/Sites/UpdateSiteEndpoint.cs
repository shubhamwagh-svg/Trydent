using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Sites;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Sites;

public sealed class UpdateSiteEndpoint(ISender sender) : Endpoint<UpdateSiteRequest>
{
    public override void Configure()
    {
        Put("/api/sites/{SiteId:guid}");
        Roles(EndpointAccess.SitesUpdateOrActivate);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Update site details";
            s.Description = "Updates metadata, address, timezone, and operational settings for an existing site.";
        });
    }
    public override async Task HandleAsync(UpdateSiteRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<UpdateSiteCommand>(), ct));
}
