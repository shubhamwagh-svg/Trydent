using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class ContextEndpoint(ISender sender) : Endpoint<ContextRequest>
{
    public override void Configure()
    {
        Post("/api/auth/context");
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Select active client and site context";
            s.Description = "Issues a context-scoped JWT access token for the specified client and optional site after validating the user's assigned access.";
        });
    }
    public override async Task HandleAsync(ContextRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<SelectContextCommand>(), ct));
}
