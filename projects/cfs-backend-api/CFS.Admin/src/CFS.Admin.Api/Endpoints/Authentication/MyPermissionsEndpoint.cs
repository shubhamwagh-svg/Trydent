using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class MyPermissionsEndpoint(ISender sender) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/auth/me/permissions");
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Get effective permissions for current user";
            s.Description = "Returns the list of effective permission codes granted to the currently authenticated user.";
        });
    }
    public override async Task HandleAsync(CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(new GetMyPermissionsQuery(), ct));
}
