using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class CreateUserEndpoint(ISender sender) : Endpoint<CreateUserRequest>
{
    public override void Configure()
    {
        Post("/api/users");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Create a new user";
            s.Description = "Creates a user account with credentials, profile attributes, and optional client/site role assignments.";
        });
    }
    public override async Task HandleAsync(CreateUserRequest req, CancellationToken ct)
    {
        var command = new CreateUserCommand(
            req.UserName,
            req.Password,
            req.FirstName,
            req.LastName,
            req.Email,
            req.MobileNumber,
            req.ClientId,
            req.SiteId,
            req.Role,
            req.SiteRoles?.Select(x => new UserSiteAssignmentInput(x.SiteId, x.Role)).ToList());

        var result = await sender.Send(command, ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status201Created;
            HttpContext.Response.Headers["Location"] = $"/api/users/{result.Value.Id}";
            await HttpContext.Response.WriteAsJsonAsync(result.Value, ct);
            return;
        }
        await HttpContext.ExecuteResultAsync(result);
    }
}
