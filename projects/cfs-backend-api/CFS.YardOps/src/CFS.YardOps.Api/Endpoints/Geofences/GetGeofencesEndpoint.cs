using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using FastEndpoints;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Api.Endpoints.Geofences;

public sealed class GetGeofencesRequest
{
    public string? Type { get; set; }
    public string? Name { get; set; }
}

public sealed class GetGeofencesEndpoint(IYardOpsDbContext db, IRequestContextAccessor ctx) 
    : Endpoint<GetGeofencesRequest, IReadOnlyList<GeofenceDto>>
{
    public override void Configure()
    {
        Get( "api/yard/geofences");
        Roles("SystemAdmin", "ClientAdmin", "SiteAdmin", "User");
        Tags("YardOps");
        Summary(s =>
        {
            s.Summary = "Get yard and gate geofences";
            s.Description = "Returns geofence boundary coordinates and center points for Gate In, Gate Out, and yard locations.";
        });
    }

    public override async Task HandleAsync(GetGeofencesRequest r, CancellationToken ct)
    {
        var context = ctx.GetRequiredContext();
        var query = db.Geofences.AsNoTracking();

        if (context.ClientId != Guid.Empty)
            query = query.Where(x => x.ClientId == null || x.ClientId == context.ClientId);

        if (context.SiteId != Guid.Empty)
            query = query.Where(x => x.SiteId == null || x.SiteId == context.SiteId);

        if (!string.IsNullOrWhiteSpace(r.Type))
        {
            var typeUpper = r.Type.Trim().ToUpperInvariant();
            query = query.Where(x => x.LocationType != null && x.LocationType.ToUpper().Contains(typeUpper));
        }

        if (!string.IsNullOrWhiteSpace(r.Name))
        {
            var nameUpper = r.Name.Trim().ToUpperInvariant();
            query = query.Where(x => x.Name.ToUpper().Contains(nameUpper));
        }

        var list = await query.OrderBy(x => x.Name).ToListAsync(ct);

        var dtos = list.Select(g => new GeofenceDto(
            Id: g.Id,
            Name: g.Name,
            LocationType: g.LocationType,
            ParentName: g.ParentName,
            Capacity: g.Capacity,
            Latitude1: g.Latitude1,
            Longitude1: g.Longitude1,
            Latitude2: g.Latitude2,
            Longitude2: g.Longitude2,
            Latitude3: g.Latitude3,
            Longitude3: g.Longitude3,
            Latitude4: g.Latitude4,
            Longitude4: g.Longitude4,
            CenterLatitude: g.CenterLatitude,
            CenterLongitude: g.CenterLongitude,
            CircleRadius: g.CircleRadius,
            CircleCenter: g.CircleCenter,
            Coordinates:
            [
                new(g.Latitude1, g.Longitude1),
                new(g.Latitude2, g.Longitude2),
                new(g.Latitude3, g.Longitude3),
                new(g.Latitude4, g.Longitude4)
            ],
            CenterPoint: g.CenterLatitude.HasValue && g.CenterLongitude.HasValue
                ? new(g.CenterLatitude.Value, g.CenterLongitude.Value)
                : null
        )).ToList();

        await Send.OkAsync(dtos, ct);
    }
}
