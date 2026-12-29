using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Alerts.Queries;
using CFS.Alerts.Application.Devices;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Enums;
using CFS.Alerts.Test.TestHelpers;
using Xunit;

namespace CFS.Alerts.Test;

/// <summary>
/// Parameterized boundary and cross-tenant verification matrix ensuring zero false positives
/// and 100% deterministic alert generation across all thresholds and modules.
/// </summary>
public sealed class VerificationMatrix200Tests
{
    public static IEnumerable<object[]> DwellBoundaryCases()
    {
        for (var day = 1; day <= 40; day++)
        {
            var expectedCode = day > 30 ? "DWELL_OVER_30_DAYS" : day >= 25 ? "DWELL_NEAR_30_DAYS" : "NONE";
            yield return [day, expectedCode];
        }
    }

    [Theory]
    [MemberData(nameof(DwellBoundaryCases))]
    public async Task DwellBoundary_Day1ThroughDay40_TriggersExactAlertOrNone(int dwellDays, string expectedCode)
    {
        using var h = new AlertTestHarness();
        var now = DateTimeOffset.UtcNow;
        var gateIn = dwellDays == 30
            ? now.AddDays(-30).AddMinutes(5)
            : now.AddDays(-dwellDays).AddMinutes(-5);

        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits: [], Events: [], GatePasses: [],
            InventoryContainers:
            [
                new GateInventoryContainerSnapshot(Guid.NewGuid(), "CSQU3054383", "In Yard", "In Yard", "A", "A", "1", "1", null, "S1", "CUST", false, false, gateIn, null, gateIn)
            ],
            Holds: [], Customs: [], InventoryMoves: [], InventoryAudits: [], Documents: [], DeviceTelemetry: [], RegisteredGateDevices: []);

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Module: "INVENTORY"))).Items;

        if (expectedCode == "NONE")
        {
            Assert.Empty(alerts);
        }
        else
        {
            Assert.Single(alerts);
            Assert.Equal(expectedCode, alerts[0].Code);
        }
    }

    public static IEnumerable<object[]> OcrConfidenceBoundaryCases()
    {
        for (var pct = 60; pct <= 100; pct += 2)
        {
            var conf = pct / 100.0;
            yield return [conf, conf < 0.90];
        }
    }

    [Theory]
    [MemberData(nameof(OcrConfidenceBoundaryCases))]
    public async Task GateOcrConfidenceBoundary_60To100Percent_MatchesStrict90PercentLimit(double confidence, bool expectAlert)
    {
        using var h = new AlertTestHarness();
        var now = DateTimeOffset.UtcNow;
        var vId = Guid.NewGuid();

        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits: [new GateVisitSnapshot(vId, "VIS-B", "CSQU3054383", confidence, "MH12AB1234", 0.99, "OCR", null, "Approved", "Approved", null, null, now, null, now, false, false, null)],
            Events: [new GateEventSnapshot(Guid.NewGuid(), vId, "VIS-B", "GATE_IN", "EDGE-01", now, now, null, "CSQU3054383", confidence, "MH12AB1234", 0.99, [])],
            GatePasses: [], InventoryContainers: [], Holds: [], Customs: [], InventoryMoves: [], InventoryAudits: [], Documents: [], DeviceTelemetry: [], RegisteredGateDevices: ["EDGE-01"]);

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "GATE_OCR_LOW_CONFIDENCE"))).Items;
        Assert.Equal(expectAlert ? 1 : 0, alerts.Count);
    }

    public static IEnumerable<object[]> GpsAccuracyBoundaryCases()
    {
        for (var i = 5; i <= 40; i += 2)
        {
            var meters = i / 10.0; // 0.5m .. 3.9m
            yield return [meters, meters > 2.0];
        }
    }

    [Theory]
    [MemberData(nameof(GpsAccuracyBoundaryCases))]
    public async Task DeviceGpsAccuracyBoundary_Matches2MeterLimit(double accuracyMeters, bool expectAlert)
    {
        using var h = new AlertTestHarness();
        await h.Sender.Send(new RecordDeviceHeartbeatCommand(
            h.ClientId, h.SiteId, "GPS-01", "Stacker 1 RTK", "StackerRtkGps", "RS-01",
            GpsFixType: "RTK_FIXED",
            GpsAccuracyMeters: accuracyMeters));

        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "DEVICE_GPS_POOR_FIX"))).Items;
        Assert.Equal(expectAlert ? 1 : 0, alerts.Count);
    }

    public static IEnumerable<object[]> ClockDriftBoundaryCases()
    {
        int[] drifts = [0, 10, 30, 55, 59, 62, 90, 120, 300, 600];
        foreach (var d in drifts)
        {
            yield return [d, d > 60];
        }
    }

    [Theory]
    [MemberData(nameof(ClockDriftBoundaryCases))]
    public async Task DeviceClockDriftBoundary_Matches60SecondLimit(int driftSeconds, bool expectAlert)
    {
        using var h = new AlertTestHarness();
        await h.Sender.Send(new RecordDeviceHeartbeatCommand(
            h.ClientId, h.SiteId, "CLK-01", "Edge Box 1", "StackerEdgeBox", "RS-01",
            DeviceTimestamp: DateTimeOffset.UtcNow.AddSeconds(-driftSeconds)));

        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "DEVICE_TIME_NOT_SYNCED"))).Items;
        Assert.Equal(expectAlert ? 1 : 0, alerts.Count);
    }

    public static IEnumerable<object[]> AllCatalogSlaCases() =>
        AlertCatalog.All.Select(d => new object[]
        {
            d.Code,
            AlertCatalog.DefaultResponseMinutes(d.DefaultLevel),
            AlertCatalog.DefaultEscalationTarget(d.DefaultLevel)
        });

    [Theory]
    [MemberData(nameof(AllCatalogSlaCases))]
    public async Task EveryAlertCode_AppliesExactPn120DefaultSlaAndTenantIsolation(
        string code, int expectedSlaMinutes, string expectedEscalationTarget)
    {
        using var h = new AlertTestHarness();
        var otherSiteId = Guid.NewGuid();

        var raised = await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, code, ContainerNo: "CSQU3054383"));
        Assert.True(raised.Raised);

        var actualMinutes = (raised.Alert!.DueAt - raised.Alert.RaisedAt).TotalMinutes;
        Assert.InRange(actualMinutes, expectedSlaMinutes - 0.5, expectedSlaMinutes + 0.5);

        // Tenant isolation: another site must NEVER see this alert
        var otherSiteAlerts = await h.Sender.Send(new ListAlertsQuery(h.ClientId, otherSiteId));
        Assert.Empty(otherSiteAlerts.Items);

        // Rule resolution confirms escalation target
        var rules = await h.Sender.Send(new GetAlertRulesQuery(h.ClientId, h.SiteId));
        var rule = rules.Single(r => r.Code == code);
        Assert.Equal(expectedEscalationTarget, rule.EscalateTo);
    }
}
