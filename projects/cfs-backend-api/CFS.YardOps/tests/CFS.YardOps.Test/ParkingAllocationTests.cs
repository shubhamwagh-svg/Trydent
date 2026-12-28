using CFS.YardOps.Application.Common;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class ParkingAllocationTests
{
    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 4)]
    [InlineData(5, 6)]
    [InlineData(7, 8)]
    [InlineData(9, 10)]
    [InlineData(11, 12)]
    [InlineData(13, 14)]
    [InlineData(15, 16)]
    public void PhysicalOddStack_MapsToFixed40FtLogicalStack(int physical, int logical)
    {
        Assert.Equal(logical, ParkingStackRules.Get40FtLogicalStack(physical));
    }

    [Theory]
    [InlineData(1, 3, 2)]
    [InlineData(3, 5, 4)]
    [InlineData(5, 7, 6)]
    [InlineData(7, 9, 8)]
    [InlineData(9, 11, 10)]
    public void PhysicalOddPair_CalculatesLogicalStack(int first, int second, int expectedLogical)
    {
        Assert.Equal(expectedLogical, ParkingStackRules.Get40FtLogicalStack(first, second));
    }

    [Theory]
    [InlineData(2, 1, 3)]
    [InlineData(4, 3, 5)]
    [InlineData(6, 5, 7)]
    [InlineData(8, 7, 9)]
    [InlineData(10, 9, 11)]
    [InlineData(14, 13, 15)]
    public void Logical40FtStack_MapsToFixedPhysicalPair(int logical, int first, int second)
    {
        Assert.Equal((first, second), ParkingStackRules.Get40FtPhysicalStacks(logical));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(-2)]
    [InlineData(0)]
    public void Invalid40FtLogicalStacks_AreRejected(int logical)
    {
        Assert.Throws<BadRequestException>(() => ParkingStackRules.Get40FtPhysicalStacks(logical));
    }

    [Fact]
    public void EmptyPhysicalSpot_20Ft_GoesToTier1()
    {
        var spot = Spot(1);
        var allocation = ParkingAllocationService.Find(
            ContainerSize.Ft20,
            spot,
            [spot],
            new HashSet<(Guid, int)>());

        Assert.Equal(1, allocation.Tier);
        Assert.Equal(1, allocation.LogicalStackNumber);
        Assert.Equal("A-1-A-G", allocation.ParkingLocation);
        Assert.Single(allocation.PhysicalParkingSpotIds);
    }

    [Fact]
    public void EmptyFixedPair_40Ft_GoesToTier1()
    {
        var s5 = Spot(5);
        var s7 = Spot(7);

        var allocation = ParkingAllocationService.Find(
            ContainerSize.Ft40,
            s7,
            [s5, s7],
            new HashSet<(Guid, int)>());

        Assert.Equal(1, allocation.Tier);
        Assert.Equal(6, allocation.LogicalStackNumber);
        Assert.Equal("A-6-A-G", allocation.ParkingLocation);
        Assert.Equal(2, allocation.PhysicalParkingSpotIds.Count);
    }

    [Fact]
    public void AdjacentSpots_3And5_AllocateToLogicalStack4()
    {
        var s3 = Spot(3);
        var s5 = Spot(5);

        var allocation = ParkingAllocationService.Find(
            ContainerSize.Ft40,
            s3,
            [s3, s5],
            new HashSet<(Guid, int)>());

        Assert.Equal(1, allocation.Tier);
        Assert.Equal(4, allocation.LogicalStackNumber);
        Assert.Equal("A-4-A-G", allocation.ParkingLocation);
        Assert.Equal(2, allocation.PhysicalParkingSpotIds.Count);
    }

    [Fact]
    public void AdjacentSpots_7And9_AllocateToLogicalStack8()
    {
        var s7 = Spot(7);
        var s9 = Spot(9);

        var allocation = ParkingAllocationService.Find(
            ContainerSize.Ft40,
            s7,
            [s7, s9],
            new HashSet<(Guid, int)>());

        Assert.Equal(1, allocation.Tier);
        Assert.Equal(8, allocation.LogicalStackNumber);
        Assert.Equal("A-8-A-G", allocation.ParkingLocation);
        Assert.Equal(2, allocation.PhysicalParkingSpotIds.Count);
    }

    [Fact]
    public void Two20FtSupports_Allow40FtOnTier2()
    {
        var s1 = Spot(1);
        var s3 = Spot(3);
        var occupied = new HashSet<(Guid, int)>
        {
            (s1.Id, 1),
            (s3.Id, 1)
        };

        var allocation = ParkingAllocationService.Find(ContainerSize.Ft40, s1, [s1, s3], occupied);

        Assert.Equal(2, allocation.Tier);
        Assert.Equal("A-2-A-1", allocation.ParkingLocation);
    }

    [Fact]
    public void FourTiers_AllocateAcross_G_1_2_3()
    {
        var spot = Spot(1, maxTier: 4);

        // Tier 1: G
        var alloc1 = ParkingAllocationService.Find(ContainerSize.Ft20, spot, [spot], new HashSet<(Guid, int)>());
        Assert.Equal(1, alloc1.Tier);
        Assert.Equal("A-1-A-G", alloc1.ParkingLocation);

        // Tier 2: 1
        var occupied = new HashSet<(Guid, int)> { (spot.Id, 1) };
        var alloc2 = ParkingAllocationService.Find(ContainerSize.Ft20, spot, [spot], occupied);
        Assert.Equal(2, alloc2.Tier);
        Assert.Equal("A-1-A-1", alloc2.ParkingLocation);

        // Tier 3: 2
        occupied.Add((spot.Id, 2));
        var alloc3 = ParkingAllocationService.Find(ContainerSize.Ft20, spot, [spot], occupied);
        Assert.Equal(3, alloc3.Tier);
        Assert.Equal("A-1-A-2", alloc3.ParkingLocation);

        // Tier 4: 3
        occupied.Add((spot.Id, 3));
        var alloc4 = ParkingAllocationService.Find(ContainerSize.Ft20, spot, [spot], occupied);
        Assert.Equal(4, alloc4.Tier);
        Assert.Equal("A-1-A-3", alloc4.ParkingLocation);

        // Tier 5: exceeds 4 tiers, throws ConflictException
        occupied.Add((spot.Id, 4));
        Assert.Throws<ConflictException>(() =>
            ParkingAllocationService.Find(ContainerSize.Ft20, spot, [spot], occupied));
    }

    [Fact]
    public void FourTiers_40Ft_AllocateAcross_G_1_2_3()
    {
        var s3 = Spot(3, maxTier: 4);
        var s5 = Spot(5, maxTier: 4);

        // Tier 1: G
        var alloc1 = ParkingAllocationService.Find(ContainerSize.Ft40, s3, [s3, s5], new HashSet<(Guid, int)>());
        Assert.Equal(1, alloc1.Tier);
        Assert.Equal("A-4-A-G", alloc1.ParkingLocation);

        // Tier 2: 1
        var occupied = new HashSet<(Guid, int)> { (s3.Id, 1), (s5.Id, 1) };
        var alloc2 = ParkingAllocationService.Find(ContainerSize.Ft40, s3, [s3, s5], occupied);
        Assert.Equal(2, alloc2.Tier);
        Assert.Equal("A-4-A-1", alloc2.ParkingLocation);

        // Tier 3: 2
        occupied.Add((s3.Id, 2));
        occupied.Add((s5.Id, 2));
        var alloc3 = ParkingAllocationService.Find(ContainerSize.Ft40, s3, [s3, s5], occupied);
        Assert.Equal(3, alloc3.Tier);
        Assert.Equal("A-4-A-2", alloc3.ParkingLocation);

        // Tier 4: 3
        occupied.Add((s3.Id, 3));
        occupied.Add((s5.Id, 3));
        var alloc4 = ParkingAllocationService.Find(ContainerSize.Ft40, s3, [s3, s5], occupied);
        Assert.Equal(4, alloc4.Tier);
        Assert.Equal("A-4-A-3", alloc4.ParkingLocation);

        // Exceeds max tier 4
        occupied.Add((s3.Id, 4));
        occupied.Add((s5.Id, 4));
        Assert.Throws<ConflictException>(() =>
            ParkingAllocationService.Find(ContainerSize.Ft40, s3, [s3, s5], occupied));
    }

    [Fact]
    public void OneSupportOnly_DoesNotAllow40FtOnTier2()
    {
        var s1 = Spot(1);
        var s3 = Spot(3);
        var occupied = new HashSet<(Guid, int)>
        {
            (s1.Id, 1),
            (s3.Id, 2)
        };

        Assert.Throws<ConflictException>(() =>
            ParkingAllocationService.Find(ContainerSize.Ft40, s1, [s1, s3], occupied));
    }

    [Fact]
    public void Pick40Ft_WithContainerAboveEitherHalf_IsRejected()
    {
        var s5 = Spot(5);
        var s7 = Spot(7);
        var occupied = new HashSet<(Guid, int)>
        {
            (s5.Id, 1),
            (s7.Id, 1),
            (s7.Id, 2)
        };

        Assert.Throws<ConflictException>(() =>
            ParkingAllocationService.EnsurePickAllowed(1, new[] { s5.Id, s7.Id }, occupied, 4));
    }

    [Fact]
    public void LocationName_IsNormalized()
    {
        Assert.Equal("A-6-B-G", ParkingLocationName.Create(" a ", 6, " b ", 1));
        Assert.Equal("A-6-B-1", ParkingLocationName.Create(" a ", 6, " b ", 2));
        Assert.Equal("A-6-B-2", ParkingLocationName.Create(" a ", 6, " b ", 3));
        Assert.Equal("A-6-B-3", ParkingLocationName.Create(" a ", 6, " b ", 4));
    }

    private static ParkingSpot Spot(int stack, string bay = "A", string row = "A", int maxTier = 4)
        => new()
        {
            Id = Guid.NewGuid(),
            Bay = bay,
            StackNumber = stack,
            RowCode = row,
            Name = $"{bay}-{stack}-{row}",
            MaxTier = maxTier,
            IsActive = true
        };
}
