using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Ardalis.Result;
using CFS.Admin.Api;
using CFS.Admin.Application.Authentication;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Authentication;

public sealed class MyNavigationModulesEndpoint(ISender sender) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/auth/me/modules");
        Description(x => x.WithTags(ApiTags.Authentication));
        Summary(s =>
        {
            s.Summary = "Get navigation modules for current user";
            s.Description = "Returns the navigation modules and menu items accessible to the authenticated user based on their assigned permissions.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await HttpContext.ExecuteResultAsync(await sender.Send(new GetMyNavigationModulesQuery(), ct));
}
