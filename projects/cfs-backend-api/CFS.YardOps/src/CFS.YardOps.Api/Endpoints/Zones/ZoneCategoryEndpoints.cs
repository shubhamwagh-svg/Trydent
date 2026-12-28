using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Zones;
using FastEndpoints;

namespace CFS.YardOps.Api.Endpoints.Zones;

public sealed class ListZoneCategoriesEndpoint(
    IZoneManagementService service,
    IRequestContextAccessor ctx) : Endpoint<ListZoneCategoriesRequest, IReadOnlyList<ZoneCategoryDto>>
{
    public override void Configure()
    {
        Get("api/zone-categories");
        Policies("yard-maps.view");
        Tags("YardOps");
        Summary(s =>
        {
            s.Summary = "List site zone categories";
            s.Description = "Returns all zone categories scoped to X-Site-Id with zoneCount and optional status/search filters.";
        });
    }

    public override async Task HandleAsync(ListZoneCategoriesRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var result = await service.ListCategoriesAsync(c.ClientId, c.SiteId, r.Status, r.Search, ct);
        await Send.OkAsync(result, ct);
    }
}

public sealed class CreateZoneCategoryEndpoint(
    IZoneManagementService service,
    IRequestContextAccessor ctx) : Endpoint<SaveZoneCategoryHttpRequest, ZoneCategoryDto>
{
    public override void Configure()
    {
        Post("api/zone-categories");
        Policies("yard-maps.manage");
        Tags("YardOps");
        Summary(s =>
        {
            s.Summary = "Create a zone category";
            s.Description = "Creates a zone category for the site. Duplicate categoryCode or categoryName returns 409.";
        });
    }

    public override async Task HandleAsync(SaveZoneCategoryHttpRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var actor = ZoneEndpointsSupport.ResolvePerformedBy(HttpContext, c);
        var result = await service.CreateCategoryAsync(
            c.ClientId,
            c.SiteId,
            new SaveZoneCategoryRequest(r.CategoryCode, r.CategoryName, r.Description, r.ColorHex, r.Priority, r.Status),
            actor,
            ct);

        await Send.ResponseAsync(result, 201, ct);
    }
}

public sealed class UpdateZoneCategoryEndpoint(
    IZoneManagementService service,
    IRequestContextAccessor ctx) : Endpoint<SaveZoneCategoryHttpRequest, ZoneCategoryDto>
{
    public override void Configure()
    {
        Put("api/zone-categories/{id}");
        Policies("yard-maps.manage");
        Tags("YardOps");
        Summary(s =>
        {
            s.Summary = "Update a zone category";
            s.Description = "Updates a zone category by id in the current site. Renamed categories preserve existing zone links.";
        });
    }

    public override async Task HandleAsync(SaveZoneCategoryHttpRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var id = ZoneEndpointsSupport.ParseRouteIdOrNotFound(r.Id, "Zone category");
        var actor = ZoneEndpointsSupport.ResolvePerformedBy(HttpContext, c);
        var result = await service.UpdateCategoryAsync(
            c.ClientId,
            c.SiteId,
            id,
            new SaveZoneCategoryRequest(r.CategoryCode, r.CategoryName, r.Description, r.ColorHex, r.Priority, r.Status),
            actor,
            ct);

        await Send.OkAsync(result, ct);
    }
}

public sealed class DeleteZoneCategoryEndpoint(
    IZoneManagementService service,
    IRequestContextAccessor ctx) : Endpoint<ZoneRouteIdRequest>
{
    public override void Configure()
    {
        Delete("api/zone-categories/{id}");
        Policies("yard-maps.manage");
        Tags("YardOps");
        Summary(s =>
        {
            s.Summary = "Delete a zone category";
            s.Description = "Deletes a zone category if no zones reference it; returns 409 with zoneCount otherwise.";
        });
    }

    public override async Task HandleAsync(ZoneRouteIdRequest r, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var id = ZoneEndpointsSupport.ParseRouteIdOrNotFound(r.Id, "Zone category");
        await service.DeleteCategoryAsync(c.ClientId, c.SiteId, id, ct);
        await Send.NoContentAsync(ct);
    }
}
