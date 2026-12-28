using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class RefreshEndpoint(ISender sender) : Endpoint<RefreshRequest>
{
    public override void Configure()
    {
        Post("/api/auth/refresh");
        AllowAnonymous();
        Options(x => x.RequireRateLimiting("auth"));
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Refresh JWT access token";
            s.Description = "Rotates an active opaque refresh token and issues a new JWT access token and refresh token pair.";
        });
    }
    public override async Task HandleAsync(RefreshRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<RefreshCommand>(), ct));
}
