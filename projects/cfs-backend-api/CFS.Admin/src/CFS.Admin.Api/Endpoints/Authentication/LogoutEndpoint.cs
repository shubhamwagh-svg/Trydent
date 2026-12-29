using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class LogoutEndpoint(ISender sender) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Post("/api/auth/logout");
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Log out current user";
            s.Description = "Revokes active refresh tokens and increments the user's token version to invalidate issued access tokens.";
        });
    }
    public override async Task HandleAsync(CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(new LogoutCommand(), ct));
}
