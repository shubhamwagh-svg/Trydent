using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Tasks.DTOs;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Queries;

public sealed class ListParkingSpotsHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor ctx) : IRequestHandler<ListParkingSpotsQuery, IReadOnlyList<ParkingSpotDto>>
{
    public async Task<IReadOnlyList<ParkingSpotDto>> Handle(ListParkingSpotsQuery q, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();

        if (YardOpsSiteReadCache.TryGet<IReadOnlyList<ParkingSpotDto>>(c.ClientId, c.SiteId, "parkingSpots", "all", out var cachedSpots)
            && cachedSpots is not null)
        {
            return cachedSpots;
        }

        var activeCounts = await (
                from cel in db.PlacementCells.AsNoTracking()
                join ps in db.ParkingSpots.AsNoTracking() on cel.ParkingSpotId equals ps.Id
                where cel.ReleasedAt == null
                      && ps.ClientId == c.ClientId
                      && ps.SiteId == c.SiteId
                      && ps.IsActive
                group cel by cel.ParkingSpotId into g
                select new { ParkingSpotId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ParkingSpotId, x => x.Count, ct);

        var rows = await db.ParkingSpots
            .AsNoTracking()
            .Where(x => x.ClientId == c.ClientId && x.SiteId == c.SiteId && x.IsActive)
            .OrderBy(x => x.Bay)
            .ThenBy(x => x.RowCode)
            .ThenBy(x => x.StackNumber)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Bay,
                x.StackNumber,
                x.RowCode,
                x.SourceRowNumber,
                x.MaxTier,
                CenterLongitude = x.Center == null ? (double?)null : x.Center.X,
                CenterLatitude = x.Center == null ? (double?)null : x.Center.Y,
                x.Boundary
            })
            .ToListAsync(ct);

        var spotsResult = rows.Select(x =>
        {
            var activeContainers = activeCounts.GetValueOrDefault(x.Id, 0);
            var corners = x.Boundary?.Coordinates is { Length: > 0 } ringCoords
                ? ringCoords.Take(Math.Min(4, ringCoords.Length)).Select(pt => new PolygonPointDto(pt.Y, pt.X)).ToList()
                : [];

            return new ParkingSpotDto(
                x.Id,
                x.Name,
                x.Bay,
                x.StackNumber,
                x.RowCode,
                x.SourceRowNumber,
                x.MaxTier,
                activeContainers,
                x.CenterLongitude,
                x.CenterLatitude,
                Latitude1: corners.Count > 0 ? corners[0].Lat : null,
                Longitude1: corners.Count > 0 ? corners[0].Lng : null,
                Latitude2: corners.Count > 1 ? corners[1].Lat : null,
                Longitude2: corners.Count > 1 ? corners[1].Lng : null,
                Latitude3: corners.Count > 2 ? corners[2].Lat : null,
                Longitude3: corners.Count > 2 ? corners[2].Lng : null,
                Latitude4: corners.Count > 3 ? corners[3].Lat : null,
                Longitude4: corners.Count > 3 ? corners[3].Lng : null,
                Coordinates: corners
            );
        }).ToList();

        YardOpsSiteReadCache.Set<IReadOnlyList<ParkingSpotDto>>(c.ClientId, c.SiteId, "parkingSpots", "all", spotsResult, TimeSpan.FromSeconds(60));
        return spotsResult;
    }
}
