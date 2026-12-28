using CFS.Admin.Api;
using CFS.Admin.Application.Permissions;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Permissions;

public sealed class GetPermissionsRequest
{
    public string? Portal { get; set; }
}

public sealed class GetPermissionsEndpoint(ISender sender) : Endpoint<GetPermissionsRequest>
{
    public override void Configure()
    {
        Get("/api/permissions");
        Policies("sa.roles-permissions.view|admin.roles.view|site-roles.view");
        Description(x => x.WithTags(ApiTags.Permissions));
        Summary(s =>
        {
            s.Summary = "List permission catalog";
            s.Description = "Returns grouped permission definitions, optionally filtered by portal (Admin or Site).";
        });
    }

    public override async Task HandleAsync(GetPermissionsRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetPermissionsQuery(req.Portal), ct));
}
