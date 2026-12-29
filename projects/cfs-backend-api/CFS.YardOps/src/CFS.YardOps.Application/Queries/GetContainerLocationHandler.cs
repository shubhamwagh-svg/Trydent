using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Queries;

public sealed class GetContainerLocationHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor ctx,
    IGateOutStatusReader? gateOutReader = null) : IRequestHandler<GetContainerLocationQuery, ContainerLocationDto?>
{
    public async Task<ContainerLocationDto?> Handle(GetContainerLocationQuery q, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();
        var n = q.ContainerNumber.Trim().ToUpperInvariant();

        var p = await db.ContainerPlacements
            .FirstOrDefaultAsync(x => x.ClientId == c.ClientId && x.SiteId == c.SiteId && x.ContainerNumber == n && x.RemovedAt == null, ct);

        if (p is null)
        {
            return null;
        }

        if (gateOutReader is not null)
        {
            var gateOutStatus = await gateOutReader.GetGateOutStatusAsync(c.ClientId, c.SiteId, [p.ContainerNumber], [], ct);
            if (gateOutStatus.LatestGateOutByContainer.TryGetValue(p.ContainerNumber, out var gateOutAt) && gateOutAt >= p.PlacedAt)
            {
                try
                {
                    p.RemovedAt = gateOutAt;
                    p.RemovedByEventId ??= "GATE_OUT";
                    var openCells = await db.PlacementCells
                        .Where(x => x.PlacementId == p.Id && x.ReleasedAt == null)
                        .ToListAsync(ct);
                    foreach (var cell in openCells)
                    {
                        cell.ReleasedAt = gateOutAt;
                    }
                    await db.SaveChangesAsync(ct);
                }
                catch
                {
                    // Best-effort self-heal for missed Gate-Out placement release.
                }

                return null;
            }
        }

        var physicalSpotIds = await db.PlacementCells
            .AsNoTracking()
            .Where(x => x.PlacementId == p.Id && x.ReleasedAt == null)
            .Select(x => x.ParkingSpotId)
            .Distinct()
            .ToListAsync(ct);

        var physicalStacks = await db.ParkingSpots
            .AsNoTracking()
            .Where(x => physicalSpotIds.Contains(x.Id))
            .OrderBy(x => x.StackNumber)
            .Select(x => x.StackNumber)
            .ToListAsync(ct);

        return new ContainerLocationDto(
            p.ContainerNumber,
            p.ParkingLocation,
            ParkingTierRules.FormatTier(p.Tier),
            p.Position,
            p.Size == ContainerSize.Ft20 ? "20FT" : "40FT",
            p.PlacementPoint.X,
            p.PlacementPoint.Y,
            p.PlacedAt,
            p.Bay,
            p.LogicalStackNumber,
            p.RowCode,
            physicalStacks
        );
    }
}
