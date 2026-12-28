using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class AssignClientRoleEndpoint(ISender sender) : Endpoint<AssignClientRoleRequest>
{
    public override void Configure()
    {
        Post("/api/users/{UserId:guid}/client-roles");
        Roles(EndpointAccess.ClientRoleAssignment);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Assign client role to user";
            s.Description = "Grants a client-scoped role to the specified user for the given client.";
        });
    }
    public override async Task HandleAsync(AssignClientRoleRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<AssignClientRoleCommand>(), ct));
}
