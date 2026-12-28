using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Zones;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Zones;

public sealed class ListZonesEndpoint(
    IZoneManagementService service,
    IRequestContextAccessor ctx) : Endpoint<ListZonesRequest, IReadOnlyList<ZoneDto>>
{
    public override void Configure()
    {
        Get("api/zones");
        Policies("yard-maps.view");
        Tags("YardOps");
        Summary(s =>
        {
            s.Summary = "List site zones";
            s.Description = "Returns all zones scoped to X-Site-Id with categoryName and optional categoryId/block/status/search filters.";
        });
    }

    public override async Task HandleAsync(ListZonesRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var categoryId = ZoneEndpointsSupport.ParseOptionalCategoryId(r.CategoryId);
        var result = await service.ListZonesAsync(c.ClientId, c.SiteId, categoryId, r.Block, r.Status, r.Search, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class CreateZoneEndpoint(
    IZoneManagementService service,
    IRequestContextAccessor ctx) : Endpoint<SaveZoneHttpRequest, ZoneDto>
{
    public override void Configure()
    {
        Post("api/zones");
        Policies("yard-maps.manage");
        Tags("YardOps");
        Summary(s =>
        {
            s.Summary = "Create a yard zone";
            s.Description = "Creates a yard zone for the site, validating zoneId format/uniqueness, categoryId, and active site blocks.";
        });
    }

    public override async Task HandleAsync(SaveZoneHttpRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var actor = ZoneEndpointsSupport.ResolvePerformedBy(HttpContext, c);
        var categoryId = ZoneEndpointsSupport.ParseRequiredCategoryId(r.CategoryId);
        var result = await service.CreateZoneAsync(
            c.ClientId,
            c.SiteId,
            new SaveZoneRequest(r.ZoneId, r.ZoneName, categoryId, r.ColorHex, r.Blocks, r.Stacks, r.Status),
            actor,
            ct);

        await Send.ResponseAsync(result, 201, ct);
    }
}

public sealed class UpdateZoneEndpoint(
    IZoneManagementService service,
    IRequestContextAccessor ctx) : Endpoint<SaveZoneHttpRequest, ZoneDto>
{
    public override void Configure()
    {
        Put("api/zones/{id}");
        Policies("yard-maps.manage");
        Tags("YardOps");
        Summary(s =>
        {
            s.Summary = "Update a yard zone";
            s.Description = "Updates an existing yard zone in the current site.";
        });
    }

    public override async Task HandleAsync(SaveZoneHttpRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var id = ZoneEndpointsSupport.ParseRouteIdOrNotFound(r.Id, "Zone");
        var actor = ZoneEndpointsSupport.ResolvePerformedBy(HttpContext, c);
        var categoryId = ZoneEndpointsSupport.ParseRequiredCategoryId(r.CategoryId);
        var result = await service.UpdateZoneAsync(
            c.ClientId,
            c.SiteId,
            id,
            new SaveZoneRequest(r.ZoneId, r.ZoneName, categoryId, r.ColorHex, r.Blocks, r.Stacks, r.Status),
            actor,
            ct);

        await Send.OkAsync(result, ct);
    }
}

public sealed class DeleteZoneEndpoint(
    IZoneManagementService service,
    IRequestContextAccessor ctx) : Endpoint<ZoneRouteIdRequest>
{
    public override void Configure()
    {
        Delete("api/zones/{id}");
        Policies("yard-maps.manage");
        Tags("YardOps");
        Summary(s =>
        {
            s.Summary = "Delete a yard zone";
            s.Description = "Deletes a yard zone by id in the current site.";
        });
    }

    public override async Task HandleAsync(ZoneRouteIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var id = ZoneEndpointsSupport.ParseRouteIdOrNotFound(r.Id, "Zone");
        await service.DeleteZoneAsync(c.ClientId, c.SiteId, id, ct);
        await Send.NoContentAsync(ct);
    }
}
