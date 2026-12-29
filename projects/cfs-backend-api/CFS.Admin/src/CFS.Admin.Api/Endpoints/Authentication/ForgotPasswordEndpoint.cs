using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class ForgotPasswordEndpoint(ISender sender) : Endpoint<ForgotPasswordRequest>
{
    public override void Configure()
    {
        Post("/api/auth/forgot-password");
        AllowAnonymous();
        Options(x => x.RequireRateLimiting("auth"));
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Initiate password reset";
            s.Description = "Generates a password reset token and sends reset instructions if a matching active user account exists.";
        });
    }
    public override async Task HandleAsync(ForgotPasswordRequest req, CancellationToken ct)
    {
        var result = await sender.Send(req.Adapt<ForgotPasswordCommand>(), ct);
        if (result.IsSuccess) { HttpContext.Response.StatusCode = StatusCodes.Status202Accepted; return; }
        await HttpContext.ExecuteResultAsync(result);
    }
}
