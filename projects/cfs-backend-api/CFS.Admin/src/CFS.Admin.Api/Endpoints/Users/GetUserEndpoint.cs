using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class GetUserEndpoint(ISender sender) : Endpoint<GetUserRequest>
{
    public override void Configure()
    {
        Get("/api/users/{UserId:guid}");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Get user details";
            s.Description = "Returns detailed user profile information, status, and assigned client and site roles.";
        });
    }

    public override async Task HandleAsync(GetUserRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetUserDetailNewQuery(req.UserId), ct));
}
