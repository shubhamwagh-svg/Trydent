using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Queries;

public sealed class GetOccupancyHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor ctx,
    IGateOutStatusReader? gateOutReader = null) : IRequestHandler<GetOccupancyQuery, OccupancyDto>
{
    public async Task<OccupancyDto> Handle(GetOccupancyQuery q, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();

        var s = await db.ParkingSpots
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == q.ParkingSpotId && x.ClientId == c.ClientId && x.SiteId == c.SiteId, ct)
            ?? throw new NotFoundException("Parking spot not found.");

        var placementIds = await db.PlacementCells
            .AsNoTracking()
            .Where(x => x.ParkingSpotId == s.Id && x.ReleasedAt == null)
            .Select(x => x.PlacementId)
            .Distinct()
            .ToListAsync(ct);

        var rawItems = await db.ContainerPlacements
            .AsNoTracking()
            .Where(x => placementIds.Contains(x.Id) && x.RemovedAt == null)
            .OrderBy(x => x.Tier)
            .ThenBy(x => x.LogicalStackNumber)
            .Select(x => new
            {
                x.Id,
                x.ContainerNumber,
                Size = x.Size == ContainerSize.Ft20 ? "20FT" : "40FT",
                x.Tier,
                x.Position,
                x.PlacedAt,
                x.ParkingLocation,
                x.LogicalStackNumber
            })
            .ToListAsync(ct);

        if (rawItems.Count > 0 && gateOutReader is not null)
        {
            var containerNumbers = rawItems.Select(x => x.ContainerNumber).Distinct().ToList();
            var gateOutStatus = await gateOutReader.GetGateOutStatusAsync(c.ClientId, c.SiteId, containerNumbers, [], ct);

            var staleReleases = rawItems
                .Where(x => gateOutStatus.LatestGateOutByContainer.TryGetValue(x.ContainerNumber, out var gateOutAt) && gateOutAt >= x.PlacedAt)
                .Select(x => (x.Id, GateOutAt: gateOutStatus.LatestGateOutByContainer[x.ContainerNumber]))
                .ToList();

            if (staleReleases.Count > 0)
            {
                var staleIds = staleReleases.Select(x => x.Id).ToHashSet();
                try
                {
                    var stalePlacements = await db.ContainerPlacements
                        .Include(x => x.Cells)
                        .Where(x => staleIds.Contains(x.Id) && x.RemovedAt == null)
                        .ToListAsync(ct);

                    foreach (var sp in stalePlacements)
                    {
                        var gateOutAt = gateOutStatus.LatestGateOutByContainer[sp.ContainerNumber];
                        sp.RemovedAt = gateOutAt;
                        sp.RemovedByEventId ??= "GATE_OUT";
                        foreach (var cell in sp.Cells.Where(cell => cell.ReleasedAt == null))
                        {
                            cell.ReleasedAt = gateOutAt;
                        }
                    }

                    if (stalePlacements.Count > 0)
                    {
                        await db.SaveChangesAsync(ct);
                    }
                }
                catch
                {
                    // Best-effort self-heal for missed Gate-Out placement release.
                }

                rawItems = rawItems.Where(x => !staleIds.Contains(x.Id)).ToList();
            }
        }

        var p = rawItems
            .Select(x => new OccupancyItem(
                x.ContainerNumber,
                x.Size,
                ParkingTierRules.FormatTier(x.Tier),
                x.Position,
                x.PlacedAt,
                x.ParkingLocation,
                x.LogicalStackNumber
            ))
            .ToList();

        return new OccupancyDto(s.Id, s.Name, p);
    }
}
