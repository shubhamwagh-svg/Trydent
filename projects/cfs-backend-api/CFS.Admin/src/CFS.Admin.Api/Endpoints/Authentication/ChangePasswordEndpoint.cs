using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class ChangePasswordEndpoint(ISender sender) : Endpoint<ChangePasswordRequest>
{
    public override void Configure()
    {
        Post("/api/auth/change-password");
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Change current user password";
            s.Description = "Verifies the current password for the authenticated user, updates the password hash, and increments the token version.";
        });
    }
    public override async Task HandleAsync(ChangePasswordRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<ChangePasswordCommand>(), ct));
}
