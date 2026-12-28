using CFS.Admin.Api;
using CFS.Admin.Application.Sites;
using CFS.Admin.Domain;
using FastEndpoints;
using MediatR;

namespace CFS.Admin.Api.Endpoints.Sites;

public sealed class SitesSummaryRequest
{
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public Guid? ClientId { get; set; }
}

public sealed class GetSitesSummaryEndpoint(ISender sender) : Endpoint<SitesSummaryRequest>
{
    public override void Configure()
    {
        Get("/api/sites/summary");
        Roles(EndpointAccess.SitesRead);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Get sites summary metrics";
            s.Description = "Returns aggregate site counts and status metrics, optionally filtered by client ID and date range.";
        });
    }

    public override async Task HandleAsync(SitesSummaryRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetSitesSummaryQuery(req.From, req.To, req.ClientId), ct));
}

public sealed class GetSiteDetailRequest
{
    public Guid Id { get; set; }
}

public sealed class GetSiteDetailEndpoint(ISender sender) : Endpoint<GetSiteDetailRequest>
{
    public override void Configure()
    {
        Get("/api/sites/{id:guid}");
        Roles(EndpointAccess.SitesRead);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Get site details";
            s.Description = "Returns full configuration and operational details for the specified site ID.";
        });
    }

    public override async Task HandleAsync(GetSiteDetailRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetSiteDetailQuery(req.Id), ct));
}

public sealed class UpdateSiteStatusReq
{
    public Guid Id { get; set; }
    public string Status { get; set; } = "Active";
}

public sealed class UpdateSiteStatusEndpoint(ISender sender) : Endpoint<UpdateSiteStatusReq>
{
    public override void Configure()
    {
        Patch("/api/sites/{id:guid}/status");
        Roles(EndpointAccess.SitesUpdateOrActivate);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Update site status";
            s.Description = "Updates the operational status (e.g., Active, Inactive, Maintenance) for the specified site.";
        });
    }

    public override async Task HandleAsync(UpdateSiteStatusReq req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new UpdateSiteStatusCommand(req.Id, req.Status), ct));
}

public sealed class GetSiteLocationsEndpoint(ISender sender) : Endpoint<GetSiteDetailRequest>
{
    public override void Configure()
    {
        Get("/api/sites/{id:guid}/locations");
        Roles(EndpointAccess.SitesRead);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "List locations within a site";
            s.Description = "Returns all functional locations (yard blocks, gates, warehouses, etc.) configured under the specified site.";
        });
    }

    public override async Task HandleAsync(GetSiteDetailRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetSiteLocationsQuery(req.Id), ct));
}

public sealed class CreateSiteLocationReq
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Type { get; set; } = "Yard Block";
    public string Status { get; set; } = "Active";
}

public sealed class CreateSiteLocationEndpoint(ISender sender) : Endpoint<CreateSiteLocationReq>
{
    public override void Configure()
    {
        Post("/api/sites/{id:guid}/locations");
        Roles(EndpointAccess.SitesUpdateOrActivate);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Create a site location";
            s.Description = "Adds a new location (e.g., Yard Block, Gate, Warehouse) to the specified site.";
        });
    }

    public override async Task HandleAsync(CreateSiteLocationReq req, CancellationToken ct)
    {
        var result = await sender.Send(new CreateSiteLocationCommand(req.Id, req.Name, req.Code, req.Type, req.Status), ct);
        if (result.IsSuccess)
        {
            HttpContext.Response.StatusCode = StatusCodes.Status201Created;
            await HttpContext.Response.WriteAsJsonAsync(result.Value, ct);
            return;
        }

        await HttpContext.ExecuteResultAsync(result);
    }
}

public sealed class UpdateSiteLocationReq
{
    public Guid Id { get; set; }
    public Guid LocId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Type { get; set; } = "Yard Block";
    public string Status { get; set; } = "Active";
}

public sealed class UpdateSiteLocationEndpoint(ISender sender) : Endpoint<UpdateSiteLocationReq>
{
    public override void Configure()
    {
        Put("/api/sites/{id:guid}/locations/{locId:guid}");
        Roles(EndpointAccess.SitesUpdateOrActivate);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Update a site location";
            s.Description = "Updates the name, code, type, and status of an existing location within a site.";
        });
    }

    public override async Task HandleAsync(UpdateSiteLocationReq req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new UpdateSiteLocationCommand(req.Id, req.LocId, req.Name, req.Code, req.Type, req.Status), ct));
}

public sealed class DeleteSiteLocationReq
{
    public Guid Id { get; set; }
    public Guid LocId { get; set; }
}

public sealed class DeleteSiteLocationEndpoint(ISender sender) : Endpoint<DeleteSiteLocationReq>
{
    public override void Configure()
    {
        Delete("/api/sites/{id:guid}/locations/{locId:guid}");
        Roles(EndpointAccess.SitesUpdateOrActivate);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Delete a site location";
            s.Description = "Removes the specified location from the site.";
        });
    }

    public override async Task HandleAsync(DeleteSiteLocationReq req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new DeleteSiteLocationCommand(req.Id, req.LocId), ct));
}

public sealed class GetSiteUsersEndpoint(ISender sender) : Endpoint<GetSiteDetailRequest>
{
    public override void Configure()
    {
        Get("/api/sites/{id:guid}/users");
        Roles(EndpointAccess.SitesRead);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "List users assigned to a site";
            s.Description = "Returns all users currently assigned to the specified site along with their site roles.";
        });
    }

    public override async Task HandleAsync(GetSiteDetailRequest req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new GetSiteAssignedUsersQuery(req.Id), ct));
}

public sealed class AssignSiteUserReq
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Role { get; set; } = SystemRoles.User;
}

public sealed class AssignSiteUserEndpoint(ISender sender) : Endpoint<AssignSiteUserReq>
{
    public override void Configure()
    {
        Post("/api/sites/{id:guid}/users");
        Roles(EndpointAccess.SitesUpdateOrActivate);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Assign a user to a site";
            s.Description = "Assigns a user to the specified site with the provided role.";
        });
    }

    public override async Task HandleAsync(AssignSiteUserReq req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new AssignUserToSiteCommand(req.Id, req.UserId, req.Role), ct));
}

public sealed class RemoveSiteUserReq
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
}

public sealed class RemoveSiteUserEndpoint(ISender sender) : Endpoint<RemoveSiteUserReq>
{
    public override void Configure()
    {
        Delete("/api/sites/{id:guid}/users/{userId:guid}");
        Roles(EndpointAccess.SitesUpdateOrActivate);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "Remove a user from a site";
            s.Description = "Revokes a user's assignment to the specified site.";
        });
    }

    public override async Task HandleAsync(RemoveSiteUserReq req, CancellationToken ct)
        => await HttpContext.ExecuteResultAsync(await sender.Send(new RemoveUserFromSiteCommand(req.Id, req.UserId), ct));
}

// ============================================================
// Lookups Endpoints (Section 5)
// ============================================================

public sealed class GetSiteTypesEndpoint : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/lookups/site-types");
        Roles(EndpointAccess.SitesRead);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "List supported site types";
            s.Description = "Returns reference lookup values for facility site types (e.g., ICD, CFS, Port Terminal).";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var types = new[] { "Inland Container Depot", "Container Freight Station", "Port Terminal", "Empty Yard" };
        HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        await HttpContext.Response.WriteAsJsonAsync(types, ct);
    }
}

public sealed class GetLocationTypesEndpoint : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/lookups/location-types");
        Roles(EndpointAccess.SitesRead);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "List supported location types";
            s.Description = "Returns reference lookup values for site location types (e.g., Yard Block, Warehouse, Gate).";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var types = new[] { "Yard Block", "Warehouse", "Gate", "Inspection Bay", "Weighbridge", "Parking" };
        HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        await HttpContext.Response.WriteAsJsonAsync(types, ct);
    }
}

public sealed class GetRegionsEndpoint : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/lookups/regions");
        Roles(EndpointAccess.SitesRead);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "List supported regions";
            s.Description = "Returns reference lookup values for geographic regions.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var regions = new[] { "North America", "South America", "Europe", "Middle East", "Asia Pacific", "South Asia", "Africa" };
        HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        await HttpContext.Response.WriteAsJsonAsync(regions, ct);
    }
}

public sealed class GetTimeZonesEndpoint : EndpointWithoutRequest
{
    public override void Configure()
    {
        Get("/api/lookups/time-zones");
        Roles(EndpointAccess.SitesRead);
        Description(x => x.WithTags(ApiTags.Sites));
        Summary(s =>
        {
            s.Summary = "List supported time zones";
            s.Description = "Returns reference lookup entries of IANA time zones and display labels for site configuration.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var timeZones = new[]
        {
            new { id = "UTC", displayName = "UTC (Coordinated Universal Time)" },
            new { id = "Asia/Kolkata", displayName = "Asia/Kolkata (IST +05:30)" },
            new { id = "Asia/Dubai", displayName = "Asia/Dubai (GST +04:00)" },
            new { id = "Asia/Singapore", displayName = "Asia/Singapore (SGT +08:00)" },
            new { id = "Europe/London", displayName = "Europe/London (GMT/BST)" },
            new { id = "Europe/Berlin", displayName = "Europe/Berlin (CET/CEST)" },
            new { id = "America/New_York", displayName = "America/New_York (EST/EDT)" },
            new { id = "America/Chicago", displayName = "America/Chicago (CST/CDT)" },
            new { id = "America/Los_Angeles", displayName = "America/Los_Angeles (PST/PDT)" },
            new { id = "Australia/Sydney", displayName = "Australia/Sydney (AEST/AEDT)" }
        };
        HttpContext.Response.StatusCode = StatusCodes.Status200OK;
        await HttpContext.Response.WriteAsJsonAsync(timeZones, ct);
    }
}
