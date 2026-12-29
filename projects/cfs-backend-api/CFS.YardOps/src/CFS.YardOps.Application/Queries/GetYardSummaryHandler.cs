using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace CFS.YardOps.Application.Queries;

public sealed class GetYardSummaryHandler(
    IYardOpsDbContext db,
    IRequestContextAccessor ctx) : IRequestHandler<GetYardSummaryQuery, YardSummaryDto>
{
    public async Task<YardSummaryDto> Handle(GetYardSummaryQuery request, CancellationToken ct)
    {
        var c = ctx.GetRequiredContext();

        if (YardOpsSiteReadCache.TryGet<YardSummaryDto>(c.ClientId, c.SiteId, "yardSummary", "default", out var cached)
            && cached is not null)
        {
            return cached;
        }

        var activeSpots = await db.ParkingSpots
            .AsNoTracking()
            .Where(x => x.ClientId == c.ClientId && x.SiteId == c.SiteId && x.IsActive)
            .Select(x => new { x.Bay, x.Name })
            .ToListAsync(ct);

        var totalSlots = activeSpots.Count;

        var uniqueBlocks = activeSpots
            .Select(x => ExtractBlock(x.Bay, x.Name))
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(b => b)
            .ToList();

        var totalBlocks = uniqueBlocks.Count;

        var occupied = await db.PlacementCells
            .AsNoTracking()
            .Where(pc => pc.ReleasedAt == null &&
                         db.ParkingSpots.Any(ps => ps.Id == pc.ParkingSpotId &&
                                                   ps.ClientId == c.ClientId &&
                                                   ps.SiteId == c.SiteId &&
                                                   ps.IsActive))
            .Select(pc => pc.ParkingSpotId)
            .Distinct()
            .CountAsync(ct);

        var available = Math.Max(0, totalSlots - occupied);

        var occupiedPercentage = totalSlots > 0
            ? Math.Round((double)occupied / totalSlots * 100.0, 2)
            : 0.0;

        var availablePercentage = totalSlots > 0
            ? Math.Round((double)available / totalSlots * 100.0, 2)
            : 0.0;

        var result = new YardSummaryDto(
            totalBlocks,
            totalSlots,
            occupied,
            available,
            occupiedPercentage,
            availablePercentage,
            uniqueBlocks
        );
        YardOpsSiteReadCache.Set(c.ClientId, c.SiteId, "yardSummary", "default", result, TimeSpan.FromSeconds(15));
        return result;
    }

    public static string ExtractBlock(string? bay, string? name)
    {
        if (!string.IsNullOrWhiteSpace(bay) && !bay.Equals("LEGACY", StringComparison.OrdinalIgnoreCase))
        {
            var trimmed = bay.Trim();
            return trimmed[0].ToString().ToUpperInvariant();
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            var parts = name.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]))
            {
                return parts[0][0].ToString().ToUpperInvariant();
            }
        }

        return string.Empty;
    }
}
