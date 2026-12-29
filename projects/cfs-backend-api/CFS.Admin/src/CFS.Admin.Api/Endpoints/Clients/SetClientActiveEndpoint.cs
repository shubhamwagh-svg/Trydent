using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Clients;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Clients;

public sealed class SetClientActiveEndpoint(ISender sender) : Endpoint<SetClientActiveRequest>
{
    public override void Configure()
    {
        Patch("/api/clients/{ClientId:guid}/active/{Active:bool}");
        Roles(EndpointAccess.ClientsManage);
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "Activate or deactivate a client";
            s.Description = "Sets the active boolean flag for the specified client. Restricted to SystemAdmin.";
        });
    }
    public override async Task HandleAsync(SetClientActiveRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<SetClientActiveCommand>(), ct));
}
