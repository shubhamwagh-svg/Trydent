using CFS.Admin.Api;
using CFS.Admin.Application.Users;
using CFS.Admin.Domain;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class UpdateUserEndpoint(ISender sender) : Endpoint<UpdateUserRequest>
{
    public override void Configure()
    {
        Put("/api/users/{UserId:guid}");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Update user details";
            s.Description = "Updates profile fields, status, and optional site role assignments for an existing user.";
        });
    }

    public override async Task HandleAsync(UpdateUserRequest req, CancellationToken ct)
    {
        var command = new UpdateUserCommand(
            UserId: req.UserId,
            FirstName: req.FirstName,
            LastName: req.LastName,
            Email: req.Email,
            MobileNumber: req.MobileNumber,
            Designation: req.Designation,
            Status: req.Status,
            SiteRoles: req.SiteRoles?.Select(x => new UserSiteAssignmentInput(x.SiteId, x.Role)).ToList());

        await HttpContext.ExecuteResultAsync(await sender.Send(command, ct));
    }
}
