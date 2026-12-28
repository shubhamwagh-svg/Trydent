using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Enums;
using CFS.Alerts.Domain.Validation;
using CFS.Alerts.Test.TestHelpers;
using Xunit;

namespace CFS.Alerts.Test;

public sealed class CatalogAndValidationTests
{
    public static IEnumerable<object[]> AllAlertCodes() =>
        AlertCatalog.All.Select(d => new object[] { d.Code, d.Module, d.DefaultLevel, d.TriggersSystemSecurityHold });

    [Fact]
    public void Catalog_ContainsAllDefinedPdfAlertCodes_WithUniqueKeys()
    {
        Assert.Equal(77, AlertCatalog.All.Count);
        var distinct = AlertCatalog.All.Select(x => x.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Assert.Equal(AlertCatalog.All.Count, distinct);
    }

    [Theory]
    [MemberData(nameof(AllAlertCodes))]
    public async Task EveryCatalogAlertCode_CanBeRaised_Verified_Deduplicated_AndMapped(
        string code, AlertModule expectedModule, AlertLevel expectedLevel, bool triggersHold)
    {
        using var h = new AlertTestHarness();

        var r1 = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, code,
            ContainerNo: "MSCU1234565",
            DeviceId: "DEV-01",
            VerificationSummary: $"Verified test case for {code}"));

        Assert.True(r1.Raised);
        Assert.False(r1.Deduplicated);
        Assert.NotNull(r1.Alert);
        Assert.Equal(code, r1.Alert!.Code);
        Assert.Equal(expectedModule.ToString(), r1.Alert.Module);
        Assert.Equal(expectedLevel.ToString(), r1.Alert.Level);
        Assert.Equal("OPEN", r1.Alert.Status);
        Assert.Equal(1, r1.Alert.OccurrenceCount);
        Assert.Equal(triggersHold, r1.Alert.SecurityHoldId.HasValue);

        // Second identical raise while OPEN must deduplicate and increment count
        var r2 = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, code,
            ContainerNo: "MSCU1234565",
            DeviceId: "DEV-01"));

        Assert.False(r2.Raised);
        Assert.True(r2.Deduplicated);
        Assert.Equal(r1.Alert.Id, r2.Alert!.Id);
        Assert.Equal(2, r2.Alert.OccurrenceCount);
    }

    [Theory]
    [InlineData("CSQU3054383", true)]   // Official ISO 6346 example
    [InlineData("MSCU6639870", true)]   // Real valid check digit
    [InlineData("CSQU3054384", false)]  // Wrong check digit
    [InlineData("ABCU1234567", false)]  // Sample non-ISO check digit
    [InlineData("SHORT12", false)]
    [InlineData("", false)]
    [InlineData("12345678901", false)]
    public void Iso6346_CheckDigit_ValidatesCorrectly(string containerNo, bool expectedValid)
    {
        Assert.Equal(expectedValid, Iso6346CheckDigitValidator.IsValid(containerNo));
    }

    [Fact]
    public void Iso6346_GeneratedCheckDigits_AllVerifyValid_Over50Containers()
    {
        for (var i = 0; i < 50; i++)
        {
            var prefix = $"MSCU{100000 + i * 137:D6}";
            var digit = Iso6346CheckDigitValidator.ComputeCheckDigit(prefix);
            var valid = $"{prefix}{digit}";
            var invalid = $"{prefix}{(digit + 1) % 10}";

            Assert.True(Iso6346CheckDigitValidator.IsValid(valid));
            Assert.False(Iso6346CheckDigitValidator.IsValid(invalid));
        }
    }
}
