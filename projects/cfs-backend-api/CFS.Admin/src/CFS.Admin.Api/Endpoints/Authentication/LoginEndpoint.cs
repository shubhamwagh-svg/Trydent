using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class LoginEndpoint(ISender sender) : Endpoint<LoginRequest>
{
    public override void Configure()
    {
        Post("/api/auth/login");
        AllowAnonymous();
        Options(x => x.RequireRateLimiting("auth"));
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Authenticate user and issue tokens";
            s.Description = "Validates username and password credentials and returns a JWT access token, opaque refresh token, and token expiration timestamp.";
        });
    }
    public override async Task HandleAsync(LoginRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<LoginCommand>(), ct));
}
