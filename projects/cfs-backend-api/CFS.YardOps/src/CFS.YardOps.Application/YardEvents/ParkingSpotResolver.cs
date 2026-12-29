using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Distance;

namespace CFS.YardOps.Application.YardEvents;

internal sealed record ParkingSpotResolution(
    ParkingSpot Spot,
    bool IsNearestFallback,
    double DistanceMeters);

internal static class ParkingSpotResolver
{
    internal const double DefaultMaxSpotSnapDistanceMeters = 1.0;
    private const double AmbiguityBandMeters = 0.10;
    private const double EarthRadiusMeters = 6_371_000.0;
    private const double MetersPerDegreeLat = 111_320.0;

    internal static double GetMaxSnapDistanceMeters(IConfiguration? configuration)
    {
        var configured = configuration?.GetValue<double?>("YardEvents:MaxSpotSnapDistanceMeters");
        if (!configured.HasValue)
        {
            return DefaultMaxSpotSnapDistanceMeters;
        }

        if (double.IsNaN(configured.Value) || double.IsInfinity(configured.Value) || configured.Value <= 0)
        {
            return 0;
        }

        return configured.Value;
    }

    internal static bool IsValidCoordinate(Point point) =>
        !double.IsNaN(point.X) &&
        !double.IsInfinity(point.X) &&
        !double.IsNaN(point.Y) &&
        !double.IsInfinity(point.Y) &&
        point.Y is >= -90.0 and <= 90.0 &&
        point.X is >= -180.0 and <= 180.0 &&
        !(point.X == 0 && point.Y == 0);

    internal static async Task<ParkingSpotResolution?> ResolveAsync(
        IYardOpsDbContext db,
        Guid clientId,
        Guid siteId,
        Point point,
        ContainerSize? size,
        int? tierLevel,
        double maxSnapDistanceMeters,
        ILogger? logger,
        CancellationToken ct)
    {
        if (!IsValidCoordinate(point))
        {
            return null;
        }

        // 1. Primary: exact polygon containment (preserves existing behavior for in-polygon coordinates)
        var exactMatches = await db.ParkingSpots
            .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.IsActive && x.Boundary.Covers(point))
            .OrderBy(x => x.SourceRowNumber)
            .Take(5)
            .ToListAsync(ct);

        if (exactMatches.Count > 0)
        {
            var selected = SelectClosestExactSpot(exactMatches, point, logger);
            return new ParkingSpotResolution(selected, IsNearestFallback: false, DistanceMeters: 0);
        }

        if (maxSnapDistanceMeters <= 0)
        {
            return null;
        }

        // 2. Fallback: nearest active spot within configured metric tolerance
        var cosLat = Math.Max(0.1, Math.Cos(point.Y * Math.PI / 180.0));
        var maxDegrees = (maxSnapDistanceMeters / (MetersPerDegreeLat * cosLat)) * 1.15;

        var nearbyCandidates = await db.ParkingSpots
            .Where(x => x.ClientId == clientId && x.SiteId == siteId && x.IsActive && x.Boundary.IsWithinDistance(point, maxDegrees))
            .ToListAsync(ct);

        if (nearbyCandidates.Count == 0)
        {
            return null;
        }

        var scored = nearbyCandidates
            .Select(spot => new
            {
                Spot = spot,
                EdgeMeters = ComputeEdgeDistanceMeters(spot.Boundary, point),
                CenterMeters = ComputeHaversineMeters(spot.Center ?? spot.Boundary.Centroid, point)
            })
            .Where(x => x.EdgeMeters <= maxSnapDistanceMeters)
            .ToList();

        if (scored.Count == 0)
        {
            return null;
        }

        if (size.HasValue)
        {
            scored = scored
                .Where(x => ParkingStackRules.IsValidPhysical20FtStack(x.Spot.StackNumber))
                .ToList();

            if (scored.Count == 0)
            {
                return null;
            }
        }

        if (size == ContainerSize.Ft40)
        {
            var bays = scored.Select(x => x.Spot.Bay).Distinct().ToList();
            var rows = scored.Select(x => x.Spot.RowCode).Distinct().ToList();
            var neededStacks = scored
                .SelectMany(x => x.Spot.StackNumber > 2
                    ? new[] { x.Spot.StackNumber - 2, x.Spot.StackNumber + 2 }
                    : new[] { x.Spot.StackNumber + 2 })
                .Distinct()
                .ToList();

            var adjacentKeys = await db.ParkingSpots
                .AsNoTracking()
                .Where(x => x.ClientId == clientId &&
                            x.SiteId == siteId &&
                            x.IsActive &&
                            bays.Contains(x.Bay) &&
                            rows.Contains(x.RowCode) &&
                            neededStacks.Contains(x.StackNumber))
                .Select(x => new { x.Bay, x.RowCode, x.StackNumber })
                .ToListAsync(ct);

            var adjSet = adjacentKeys
                .Select(k => (k.Bay, k.RowCode, k.StackNumber))
                .ToHashSet();

            scored = scored
                .Where(x => adjSet.Contains((x.Spot.Bay, x.Spot.RowCode, x.Spot.StackNumber + 2)) ||
                            (x.Spot.StackNumber > 2 && adjSet.Contains((x.Spot.Bay, x.Spot.RowCode, x.Spot.StackNumber - 2))))
                .ToList();

            if (scored.Count == 0)
            {
                return null;
            }
        }

        scored = scored
            .OrderBy(x => x.EdgeMeters)
            .ThenBy(x => x.CenterMeters)
            .ThenBy(x => x.Spot.SourceRowNumber)
            .ToList();

        var best = scored[0];

        if (scored.Count > 1 && tierLevel.HasValue && tierLevel.Value >= ParkingTierRules.GroundLevel)
        {
            var tied = scored
                .Where(x => x.EdgeMeters - best.EdgeMeters <= AmbiguityBandMeters)
                .ToList();

            if (tied.Count > 1)
            {
                var tiedIds = tied.Select(x => x.Spot.Id).ToList();
                var targetTier = tierLevel.Value;
                var relevantTiers = targetTier > ParkingTierRules.GroundLevel
                    ? new List<int> { targetTier, targetTier - 1 }
                    : new List<int> { targetTier };

                var occupied = (await db.PlacementCells
                    .AsNoTracking()
                    .Where(c => tiedIds.Contains(c.ParkingSpotId) &&
                                c.ReleasedAt == null &&
                                relevantTiers.Contains(c.Tier))
                    .Select(c => new { c.ParkingSpotId, c.Tier })
                    .ToListAsync(ct))
                    .Select(c => (c.ParkingSpotId, c.Tier))
                    .ToHashSet();

                best = tied
                    .OrderBy(x => occupied.Contains((x.Spot.Id, targetTier)) ? 1 : 0)
                    .ThenBy(x => targetTier > ParkingTierRules.GroundLevel
                        ? (occupied.Contains((x.Spot.Id, targetTier - 1)) ? 0 : 1)
                        : 0)
                    .ThenBy(x => x.EdgeMeters)
                    .ThenBy(x => x.CenterMeters)
                    .ThenBy(x => x.Spot.SourceRowNumber)
                    .First();
            }
        }

        logger?.LogInformation(
            "Resolved GPS ({Lat}, {Lng}) via nearest-spot fallback to {Spot} ({DistanceMeters:F3} m from boundary, cap {CapMeters:F2} m).",
            point.Y, point.X, best.Spot.Name, best.EdgeMeters, maxSnapDistanceMeters);

        return new ParkingSpotResolution(best.Spot, IsNearestFallback: true, DistanceMeters: best.EdgeMeters);
    }

    internal static double ComputeEdgeDistanceMeters(Polygon boundary, Point point)
    {
        if (boundary.Covers(point))
        {
            return 0;
        }

        var nearest = DistanceOp.NearestPoints(boundary, point);
        return ComputeHaversineMeters(nearest[0].Y, nearest[0].X, nearest[1].Y, nearest[1].X);
    }

    private static double ComputeHaversineMeters(Point a, Point b) =>
        ComputeHaversineMeters(a.Y, a.X, b.Y, b.X);

    private static double ComputeHaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = (lat2 - lat1) * Math.PI / 180.0;
        var dLon = (lon2 - lon1) * Math.PI / 180.0;
        var rLat1 = lat1 * Math.PI / 180.0;
        var rLat2 = lat2 * Math.PI / 180.0;

        var sinLat = Math.Sin(dLat / 2.0);
        var sinLon = Math.Sin(dLon / 2.0);
        var h = sinLat * sinLat + Math.Cos(rLat1) * Math.Cos(rLat2) * sinLon * sinLon;
        return 2.0 * EarthRadiusMeters * Math.Asin(Math.Min(1.0, Math.Sqrt(h)));
    }

    private static ParkingSpot SelectClosestExactSpot(IReadOnlyList<ParkingSpot> matches, Point point, ILogger? logger)
    {
        if (matches.Count == 1)
        {
            return matches[0];
        }

        var selected = matches
            .OrderBy(x => ComputeHaversineMeters(x.Center ?? x.Boundary.Centroid, point))
            .ThenBy(x => x.SourceRowNumber)
            .First();

        logger?.LogWarning("GPS point ({Lat}, {Lng}) overlapped multiple parking spots ({Spots}); selected closest spot {Selected}.",
            point.Y, point.X, string.Join(", ", matches.Select(x => x.Name)), selected.Name);

        return selected;
    }
}
