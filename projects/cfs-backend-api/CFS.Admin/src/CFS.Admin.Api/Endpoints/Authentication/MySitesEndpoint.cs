using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class MySitesEndpoint(ISender sender) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/auth/me/sites");
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Get accessible sites for current user";
            s.Description = "Returns all clients and sites that the authenticated user is authorized to access.";
        });
    }
    public override async Task HandleAsync(CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(new GetMySitesQuery(), ct));
}
