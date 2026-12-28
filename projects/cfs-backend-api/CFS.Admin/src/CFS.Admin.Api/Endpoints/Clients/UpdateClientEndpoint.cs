using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Clients;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Clients;

public sealed class UpdateClientEndpoint(ISender sender) : Endpoint<UpdateClientRequest>
{
    public override void Configure()
    {
        Put("/api/clients/{ClientId:guid}");
        Roles(EndpointAccess.ClientsManage);
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "Update client details";
            s.Description = "Updates profile, subscription, and contact details for an existing client. Restricted to SystemAdmin.";
        });
    }
    public override async Task HandleAsync(UpdateClientRequest req, CancellationToken ct) => await HttpContext.ExecuteResultAsync(await sender.Send(req.Adapt<UpdateClientCommand>(), ct));
}
