using CFS.Admin.Api;
using CFS.Admin.Application.Roles;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Roles;

public sealed class RoleByIdRequest
{
    public int Id { get; set; }
}

public sealed class GetRoleByIdEndpoint(ISender sender) : Endpoint<RoleByIdRequest>
{
    public override void Configure()
    {
        Get("/api/roles/{id:int}");
        Policies("sa.roles-permissions.view|admin.roles.view|site-roles.view");
        Description(x => x.WithTags(ApiTags.Roles));
        Summary(s =>
        {
            s.Summary = "Get role details by ID";
            s.Description = "Returns role metadata, assigned permissions, and user count for the specified role ID.";
        });
    }

    public override async Task HandleAsync(RoleByIdRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetRoleByIdQuery(req.Id), ct));
}

public sealed class CreateRoleApiRequest
{
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Scope { get; set; } = string.Empty;
    public int? CopyPermissionsFromRoleId { get; set; }
    public List<string>? Permissions { get; set; }
}

public sealed class CreateRoleEndpoint(ISender sender) : Endpoint<CreateRoleApiRequest>
{
    public override void Configure()
    {
        Post("/api/roles");
        Policies("sa.roles-permissions.manage|admin.roles.manage|site-roles.manage");
        Description(x => x.WithTags(ApiTags.Roles));
        Summary(s =>
        {
            s.Summary = "Create a custom role";
            s.Description = "Creates a new role within the specified scope and optionally assigns permissions directly or copies them from an existing role.";
        });
    }

    public override async Task HandleAsync(CreateRoleApiRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new CreateRoleCommand(req.DisplayName, req.Description, req.Scope, req.CopyPermissionsFromRoleId, req.Permissions), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status201Created;
            await HttpContext.Response.WriteAsJsonAsync(result.Value, ct);
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}

public sealed class UpdateRoleApiRequest
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public sealed class UpdateRoleEndpoint(ISender sender) : Endpoint<UpdateRoleApiRequest>
{
    public override void Configure()
    {
        Put("/api/roles/{id:int}");
        Policies("sa.roles-permissions.manage|admin.roles.manage|site-roles.manage");
        Description(x => x.WithTags(ApiTags.Roles));
        Summary(s =>
        {
            s.Summary = "Update a custom role";
            s.Description = "Updates the display name and description of a non-system custom role.";
        });
    }

    public override async Task HandleAsync(UpdateRoleApiRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new UpdateRoleCommand(req.Id, req.DisplayName, req.Description), ct));
}

public sealed class DeleteRoleEndpoint(ISender sender) : Endpoint<RoleByIdRequest>
{
    public override void Configure()
    {
        Delete("/api/roles/{id:int}");
        Policies("sa.roles-permissions.manage|admin.roles.manage|site-roles.manage");
        Description(x => x.WithTags(ApiTags.Roles));
        Summary(s =>
        {
            s.Summary = "Delete a custom role";
            s.Description = "Deletes a non-system custom role provided no users are currently assigned to it.";
        });
    }

    public override async Task HandleAsync(RoleByIdRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new DeleteRoleCommand(req.Id), ct));
}

public sealed class UpdateRolePermissionsApiRequest
{
    public int Id { get; set; }
    public List<string> Permissions { get; set; } = [];
}

public sealed class UpdateRolePermissionsEndpoint(ISender sender) : Endpoint<UpdateRolePermissionsApiRequest>
{
    public override void Configure()
    {
        Put("/api/roles/{id:int}/permissions");
        Policies("sa.roles-permissions.manage|admin.roles.manage|site-roles.manage");
        Description(x => x.WithTags(ApiTags.Roles));
        Summary(s =>
        {
            s.Summary = "Update role permissions";
            s.Description = "Replaces the assigned permission codes for a role and bumps token versions for affected users.";
        });
    }

    public override async Task HandleAsync(UpdateRolePermissionsApiRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new UpdateRolePermissionsCommand(req.Id, req.Permissions), ct));
}
