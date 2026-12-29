using CFS.YardOps.Application.Queries;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class YardSummaryTests
{
    [Theory]
    [InlineData("B", "B-25-F-1", "B")]
    [InlineData("E", "E-33-D-1", "E")]
    [InlineData("G", "G-43-A-1", "G")]
    [InlineData("", "B-25-F-1", "B")]
    [InlineData("LEGACY", "B-25-F-1", "B")]
    [InlineData("LEGACY", "E-33-D-1", "E")]
    [InlineData("b", "b-25-f-1", "B")]
    [InlineData(null, "G-43-A-1", "G")]
    [InlineData(null, "TEST-SPOT-01", "T")]
    [InlineData("", "", "")]
    [InlineData(null, null, "")]
    public void ExtractBlock_ReturnsExpectedBlockIdentifier(string? bay, string? name, string expected)
    {
        var result = GetYardSummaryHandler.ExtractBlock(bay, name);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void CalculatePercentages_WhenYardIsEmpty_ReturnsZeros()
    {
        var totalSlots = 0;
        var occupied = 0;
        var available = Math.Max(0, totalSlots - occupied);

        var occupiedPercentage = totalSlots > 0
            ? Math.Round((double)occupied / totalSlots * 100.0, 2)
            : 0.0;

        var availablePercentage = totalSlots > 0
            ? Math.Round((double)available / totalSlots * 100.0, 2)
            : 0.0;

        Assert.Equal(0, available);
        Assert.Equal(0.0, occupiedPercentage);
        Assert.Equal(0.0, availablePercentage);
    }

    [Fact]
    public void CalculatePercentages_WithStandardOccupancy_CalculatesAccurately()
    {
        var totalSlots = 100;
        var occupied = 35;
        var available = Math.Max(0, totalSlots - occupied);

        var occupiedPercentage = Math.Round((double)occupied / totalSlots * 100.0, 2);
        var availablePercentage = Math.Round((double)available / totalSlots * 100.0, 2);

        Assert.Equal(65, available);
        Assert.Equal(35.0, occupiedPercentage);
        Assert.Equal(65.0, availablePercentage);
    }

    [Fact]
    public void CalculatePercentages_WithRepeatingDecimals_RoundsToTwoDecimals()
    {
        var totalSlots = 3;
        var occupied = 1;
        var available = 2;

        var occupiedPercentage = Math.Round((double)occupied / totalSlots * 100.0, 2);
        var availablePercentage = Math.Round((double)available / totalSlots * 100.0, 2);

        Assert.Equal(33.33, occupiedPercentage);
        Assert.Equal(66.67, availablePercentage);
    }

    [Fact]
    public void UniqueBlocks_DeduplicatesAndSorts()
    {
        var sampleData = new[]
        {
            (Bay: "B", Name: "B-25-F-1"),
            (Bay: "B", Name: "B-27-F-1"),
            (Bay: "E", Name: "E-33-D-1"),
            (Bay: "G", Name: "G-43-A-1"),
            (Bay: "E", Name: "E-35-D-1")
        };

        var uniqueBlocks = sampleData
            .Select(x => GetYardSummaryHandler.ExtractBlock(x.Bay, x.Name))
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(b => b)
            .ToList();

        Assert.Equal(3, uniqueBlocks.Count);
        Assert.Equal(["B", "E", "G"], uniqueBlocks);
    }
}
