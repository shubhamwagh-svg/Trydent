using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Sites;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Sites;

public sealed class CreateSiteEndpoint(ISender sender) : Endpoint<CreateSiteRequest>
{
    public override void Configure()
    {
        Post("/api/sites");
        Roles(EndpointAccess.SitesCreate);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Create a new site";
            s.Description = "Creates a new site under a client with location, timezone, and operational configuration.";
        });
    }
    public override async Task HandleAsync(CreateSiteRequest req, CancellationToken ct)
    {
        var result = await sender.Send(req.Adapt<CreateSiteCommand>(), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status201Created;
            HttpContext.Response.Headers["Location"] = $"/api/sites/{result.Value.Id}";
            await HttpContext.Response.WriteAsJsonAsync(result.Value, ct);
            return;
        }
        await HttpContext.ExecuteResultAsync(result);
    }
}
