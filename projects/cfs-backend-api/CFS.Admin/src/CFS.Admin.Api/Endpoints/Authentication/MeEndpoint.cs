using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class MeEndpoint(ISender sender) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/auth/me");
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Get current authenticated user profile";
            s.Description = "Returns identity details, active context, assigned clients, sites, roles, and permissions for the current authenticated user.";
        });
    }
    public override async Task HandleAsync(CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(new GetMeQuery(), ct));
}
