using CFS.Gate.Application.Common.Utils;
using Xunit;

namespace CFS.Gate.Test.Features.GateEvents;

public sealed class ContainerFuzzyMatcherTests
{
    [Theory]
    [InlineData("MSCU1234567", "MSCU1234567", 0)] // Exact match
    [InlineData("MSCU123456O", "MSCU1234560", 1)] // Single substitution ('O' vs '0')
    [InlineData("MSCU123456", "MSCU1234567", 1)]  // Single deletion (missing last char)
    [InlineData("MSCU12345678", "MSCU1234567", 1)] // Single insertion (extra char)
    [InlineData("MSCU1234576", "MSCU1234567", 1)] // Single transposition ('76' vs '67')
    [InlineData("MSCU1234567", "TGHU1234567", 3)] // 3 substitutions (M->T, S->G, C->H; 'U' matches)
    [InlineData("MSCU1234567", "XXXX1234567", 4)] // 4 substitutions
    [InlineData("", "MSCU1234567", 11)]            // Empty vs 11 chars
    [InlineData("MSCU1234567", "", 11)]            // 11 chars vs empty
    [InlineData(null, "MSCU1234567", 11)]          // Null vs 11 chars
    [InlineData("MSCU1234567", null, 11)]          // 11 chars vs null
    public void ComputeDistance_CalculatesExpectedDistance(string? a, string? b, int expectedDistance)
    {
        var distance = ContainerFuzzyMatcher.ComputeDistance(a, b);
        Assert.Equal(expectedDistance, distance);
    }

    [Fact]
    public void ComputeSimilarity_Returns100_WhenDistanceIsZero()
    {
        var similarity = ContainerFuzzyMatcher.ComputeSimilarity("MSCU1234567", "MSCU1234567", 0);
        Assert.Equal(100.0m, similarity);
    }

    [Fact]
    public void ComputeSimilarity_ReturnsCorrectPercentage_ForDistance1()
    {
        // 11 chars, 1 edit => 10/11 = 90.91%
        var similarity = ContainerFuzzyMatcher.ComputeSimilarity("MSCU123456O", "MSCU1234560", 1);
        Assert.Equal(90.91m, similarity);
    }

    [Fact]
    public void ComputeSimilarity_Returns100_WhenBothEmpty()
    {
        var similarity = ContainerFuzzyMatcher.ComputeSimilarity("", "", 0);
        Assert.Equal(100.0m, similarity);
    }
}
