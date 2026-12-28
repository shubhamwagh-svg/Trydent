using CFS.Admin.Api;
using CFS.Admin.Application.Roles;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Roles;

public sealed class GetRolesRequest
{
    public string? Scope { get; set; }
}

public sealed class GetRolesEndpoint(ISender sender) : Endpoint<GetRolesRequest>
{
    public override void Configure()
    {
        Get("/api/roles");
        Policies("sa.roles-permissions.view|admin.roles.view|site-roles.view");
        Description(x => x.WithTags(ApiTags.Roles));
        Summary(s =>
        {
            s.Summary = "List roles";
            s.Description = "Returns roles visible to the caller along with assigned user counts and permissions, optionally filtered by scope (System, Client, or Site).";
        });
    }

    public override async Task HandleAsync(GetRolesRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetRolesQuery(req.Scope), ct));
}
