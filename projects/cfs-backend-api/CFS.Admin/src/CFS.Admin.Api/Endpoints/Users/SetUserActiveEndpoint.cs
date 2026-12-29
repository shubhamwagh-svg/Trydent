using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Users;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Users;

public sealed class SetUserActiveEndpoint(ISender sender) : Endpoint<SetUserActiveRequest>
{
    public override void Configure()
    {
        Patch("/api/users/{UserId:guid}/active/{Active:bool}");
        Roles(EndpointAccess.Users);
        Description(x => x.WithTags(ApiTags.Users));
        Summary(s =>
        {
            s.Summary = "Activate or deactivate a user";
            s.Description = "Sets the active boolean status for the specified user account.";
        });
    }
    public override async Task HandleAsync(SetUserActiveRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<SetUserActiveCommand>(), ct));
}
