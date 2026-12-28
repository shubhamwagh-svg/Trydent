using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class RemoveClientRoleEndpoint(ISender sender) : Endpoint<RemoveClientRoleRequest>
{
    public override void Configure()
    {
        Delete("/api/users/{UserId:guid}/client-roles/{ClientId:guid}/{Role}");
        Roles(EndpointAccess.ClientRoleAssignment);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Remove client role from user";
            s.Description = "Revokes the specified client-scoped role from the user for the given client.";
        });
    }
    public override async Task HandleAsync(RemoveClientRoleRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<RemoveClientRoleCommand>(), ct));
}
