using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class ResetPasswordEndpoint(ISender sender) : Endpoint<ResetPasswordRequest>
{
    public override void Configure()
    {
        Post("/api/auth/reset-password");
        AllowAnonymous();
        Options(x => x.RequireRateLimiting("auth"));
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Complete password reset";
            s.Description = "Validates a password reset token, updates the user's password hash, and invalidates previous access tokens.";
        });
    }
    public override async Task HandleAsync(ResetPasswordRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<ResetPasswordCommand>(), ct));
}
