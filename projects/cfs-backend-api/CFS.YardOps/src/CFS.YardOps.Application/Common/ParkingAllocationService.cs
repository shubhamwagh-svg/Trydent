using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;

namespace CFS.YardOps.Application.Common;

public static class ParkingAllocationService
{
    public sealed record Allocation(
        int Tier,
        int LogicalStackNumber,
        string ParkingLocation,
        IReadOnlyList<Guid> PhysicalParkingSpotIds);

    public static Allocation Find(
        ContainerSize size,
        ParkingSpot observedSpot,
        IReadOnlyList<ParkingSpot> footprintSpots,
        IReadOnlySet<(Guid ParkingSpotId, int Tier)> occupied)
    {
        if (footprintSpots.Count == 0)
        {
            throw new ConflictException("No physical parking footprint was resolved.");
        }

        ValidateFootprint(size, observedSpot, footprintSpots);

        var logicalStack = size == ContainerSize.Ft20
            ? observedSpot.StackNumber
            : (footprintSpots[0].StackNumber + footprintSpots[1].StackNumber) / 2;

        var maxTier = footprintSpots.Min(x => x.MaxTier);
        for (var tier = 1; tier <= maxTier; tier++)
        {
            if (CanUse(tier, footprintSpots, occupied))
            {
                return new Allocation(
                    tier,
                    logicalStack,
                    ParkingLocationName.Create(observedSpot.Bay, logicalStack, observedSpot.RowCode, tier),
                    footprintSpots.Select(x => x.Id).ToArray());
            }
        }

        throw new ConflictException("Parking position has no supported free tier for this container size.");
    }

    public static bool TryFind(
        ContainerSize size,
        ParkingSpot observedSpot,
        IReadOnlyList<ParkingSpot> footprintSpots,
        IReadOnlySet<(Guid ParkingSpotId, int Tier)> occupied,
        out Allocation allocation)
    {
        if (footprintSpots.Count == 0)
        {
            allocation = default!;
            return false;
        }

        try
        {
            ValidateFootprint(size, observedSpot, footprintSpots);
        }
        catch
        {
            allocation = default!;
            return false;
        }

        var logicalStack = size == ContainerSize.Ft20
            ? observedSpot.StackNumber
            : (footprintSpots[0].StackNumber + footprintSpots[1].StackNumber) / 2;

        var maxTier = footprintSpots.Min(x => x.MaxTier);
        for (var tier = 1; tier <= maxTier; tier++)
        {
            if (CanUse(tier, footprintSpots, occupied))
            {
                allocation = new Allocation(
                    tier,
                    logicalStack,
                    ParkingLocationName.Create(observedSpot.Bay, logicalStack, observedSpot.RowCode, tier),
                    footprintSpots.Select(x => x.Id).ToArray());
                return true;
            }
        }

        allocation = default!;
        return false;
    }

    public static void EnsurePickAllowed(
        int tier,
        IReadOnlyCollection<Guid> footprintParkingSpotIds,
        IReadOnlySet<(Guid ParkingSpotId, int Tier)> occupied,
        int maxTier)
    {
        for (var t = tier + 1; t <= maxTier; t++)
        {
            foreach (var spotId in footprintParkingSpotIds)
            {
                if (occupied.Contains((spotId, t)))
                {
                    throw new ConflictException("Container cannot be picked because another container is stacked above its footprint.");
                }
            }
        }
    }

    private static bool CanUse(
        int tier,
        IReadOnlyList<ParkingSpot> footprintSpots,
        IReadOnlySet<(Guid ParkingSpotId, int Tier)> occupied)
    {
        if (footprintSpots.Any(s => occupied.Contains((s.Id, tier))))
        {
            return false;
        }

        if (tier == 1)
        {
            return true;
        }

        return footprintSpots.All(s => occupied.Contains((s.Id, tier - 1)));
    }

    private static void ValidateFootprint(ContainerSize size, ParkingSpot observedSpot, IReadOnlyList<ParkingSpot> footprintSpots)
    {
        if (!ParkingStackRules.IsValidPhysical20FtStack(observedSpot.StackNumber))
        {
            throw new ConflictException($"Parking spot {observedSpot.Name} has invalid physical stack {observedSpot.StackNumber}. Physical stacks must be odd.");
        }

        if (size == ContainerSize.Ft20)
        {
            if (footprintSpots.Count != 1 || footprintSpots[0].Id != observedSpot.Id)
            {
                throw new ConflictException("20FT placement must resolve to exactly one physical parking spot.");
            }
            return;
        }

        if (footprintSpots.Count != 2)
        {
            throw new ConflictException("40FT placement requires exactly two physical 20FT parking spots.");
        }

        var actual = footprintSpots.Select(x => x.StackNumber).OrderBy(x => x).ToArray();
        var logical = (actual[0] + actual[1]) / 2;
        var pair = ParkingStackRules.Get40FtPhysicalStacks(logical);
        var expected = new[] { pair.First, pair.Second };

        if (!actual.SequenceEqual(expected) ||
            actual[1] - actual[0] != 2 ||
            footprintSpots.Any(x => !x.Bay.Equals(observedSpot.Bay, StringComparison.OrdinalIgnoreCase) ||
                                    !x.RowCode.Equals(observedSpot.RowCode, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ConflictException("40FT parking footprint is invalid. Both adjacent physical stacks must exist in the same bay and row.");
        }
    }
}
