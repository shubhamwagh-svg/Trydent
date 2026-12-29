using CFS.Admin.Api;
using CFS.Admin.Domain;
using CFS.Admin.Application.Clients;
using FastEndpoints;
using Mapster;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Clients;

public sealed class CreateClientEndpoint(ISender sender) : Endpoint<CreateClientRequest>
{
    public override void Configure()
    {
        Post("/api/clients");
        Roles(EndpointAccess.ClientsManage);
        Description(x => x.WithTags(ApiTags.Clients));
        Summary(s =>
        {
            s.Summary = "Create a new client";
            s.Description = "Creates a new client (tenant) record with configuration and contact metadata. Restricted to SystemAdmin.";
        });
    }
    public override async Task HandleAsync(CreateClientRequest req, CancellationToken ct)
    {
        var result = await sender.Send(req.Adapt<CreateClientCommand>(), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status201Created;
            HttpContext.Response.Headers["Location"] = $"/api/clients/{result.Value.Id}";
            await HttpContext.Response.WriteAsJsonAsync(result.Value, ct);
            return;
        }
        await HttpContext.ExecuteResultAsync(result);
    }
}
