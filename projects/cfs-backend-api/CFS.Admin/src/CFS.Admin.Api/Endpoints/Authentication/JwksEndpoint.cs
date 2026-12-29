using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class JwksEndpoint(ISender sender) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/.well-known/jwks.json");
        AllowAnonymous();
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Get JSON Web Key Set (JWKS)";
            s.Description = "Returns the public RSA signing keys in JWKS format for validating JWT access tokens issued by CFS.Admin.";
        });
    }
    public override async Task HandleAsync(CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(new GetJwksQuery(), ct));
}
