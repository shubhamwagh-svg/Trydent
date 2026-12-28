using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class SetSystemAdminEndpoint(ISender sender) : Endpoint<SetSystemAdminRequest>
{
    public override void Configure()
    {
        Patch("/api/users/{UserId:guid}/system-admin/{Active:bool}");
        Roles(EndpointAccess.SystemAdminGrantRevoke);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Grant or revoke SystemAdmin privilege";
            s.Description = "Sets whether the specified user has global SystemAdmin privileges. Restricted to SystemAdmin.";
        });
    }
    public override async Task HandleAsync(SetSystemAdminRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<SetSystemAdminCommand>(), ct));
}
