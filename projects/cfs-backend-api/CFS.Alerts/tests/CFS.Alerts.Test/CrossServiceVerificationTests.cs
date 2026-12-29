using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Alerts.Queries;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Test.TestHelpers;
using Xunit;

namespace CFS.Alerts.Test;

/// <summary>
/// Rigorous cross-service verification suite testing BOTH positive alert triggers AND
/// negative false-positive guards across Gate, YardOps, and Admin data snapshots.
/// </summary>
public sealed class CrossServiceVerificationTests
{
    [Fact]
    public async Task GateIn_VerifiedPositiveTriggers_RaiseExactAlerts()
    {
        using var h = new AlertTestHarness();
        var now = DateTimeOffset.UtcNow;
        var v1 = Guid.NewGuid();
        var v2 = Guid.NewGuid();
        var v3 = Guid.NewGuid();

        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits:
            [
                new GateVisitSnapshot(v1, "VIS-001", "CSQU3054383", 0.82, "MH12AB1234", 0.95, "OCR", "GP-001", "Approved", "Approved", "SL-1", null, now, null, now, DamageFlag: true, OnHold: false, TrailerNumber: "MH12AB9999"),
                new GateVisitSnapshot(v2, "VIS-002", "MSCU6639870", null, "MH12CD5678", null, "MANUAL", null, "Pending", "Approved", null, null, now, null, now, DamageFlag: false, OnHold: true, TrailerNumber: null),
                new GateVisitSnapshot(v3, "VIS-003", "UNKNOWN", 0.0, "UNKNOWN", 0.0, "OCR", null, "Pending", "Pending", null, null, now, null, now, DamageFlag: false, OnHold: false, TrailerNumber: null)
            ],
            Events:
            [
                new GateEventSnapshot(Guid.NewGuid(), v1, "VIS-001", "GATE_IN", "EDGE-01", now, now, null, "CSQU3054383", 0.82, "MH12AB1234", 0.95, ["https://img/1.jpg"]),
                new GateEventSnapshot(Guid.NewGuid(), v2, "VIS-002", "GATE_IN", "MANUAL", now, now, h.UserId, "MSCU6639870", null, "MH12CD5678", null, []),
                new GateEventSnapshot(Guid.NewGuid(), v3, "VIS-003", "GATE_IN", "EDGE-01", now, now, null, "UNKNOWN", null, "UNKNOWN", null, [])
            ],
            GatePasses:
            [
                new GatePassSnapshot(Guid.NewGuid(), "GP-001", "TGHU7654321", "GATE_IN", "ACTIVE", now)
            ],
            InventoryContainers: [],
            Holds: [],
            Customs: [],
            InventoryMoves: [],
            InventoryAudits: [],
            Documents: [],
            DeviceTelemetry: [],
            RegisteredGateDevices: ["EDGE-01"]);

        var report = await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        Assert.True(report.AlertsRaised >= 7);

        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, PageSize: 50))).Items;
        Assert.Contains(alerts, a => a.Code == "GATE_IN_CONTAINER_MISMATCH");
        Assert.Contains(alerts, a => a.Code == "GATE_IN_TRUCK_MISMATCH");
        Assert.Contains(alerts, a => a.Code == "GATE_OCR_LOW_CONFIDENCE");
        Assert.Contains(alerts, a => a.Code == "GATE_CONTAINER_DAMAGED");
        Assert.Contains(alerts, a => a.Code == "GATE_MANUAL_ENTRY");
        Assert.Contains(alerts, a => a.Code == "GATE_IN_HOLD_OR_SCAN");
        Assert.Contains(alerts, a => a.Code == "GATE_OCR_NOT_READ");
    }

    [Fact]
    public async Task GateIn_CleanVerifiedVisit_RaisesZeroFalsePositiveAlerts()
    {
        using var h = new AlertTestHarness();
        var now = DateTimeOffset.UtcNow;
        var v1 = Guid.NewGuid();

        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits: [new GateVisitSnapshot(v1, "VIS-CLEAN", "CSQU3054383", 0.98, "MH12AB1234", 0.99, "OCR", "GP-CLEAN", "Approved", "Approved", "SL-1", null, now, null, now, DamageFlag: false, OnHold: false, TrailerNumber: "MH12AB1234")],
            Events: [new GateEventSnapshot(Guid.NewGuid(), v1, "VIS-CLEAN", "GATE_IN", "EDGE-01", now, now, null, "CSQU3054383", 0.98, "MH12AB1234", 0.99, [])],
            GatePasses: [new GatePassSnapshot(Guid.NewGuid(), "GP-CLEAN", "CSQU3054383", "GATE_IN", "ACTIVE", now)],
            InventoryContainers: [], Holds: [], Customs: [], InventoryMoves: [], InventoryAudits: [], Documents: [], DeviceTelemetry: [], RegisteredGateDevices: ["EDGE-01"]);

        var report = await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        Assert.Equal(0, report.AlertsRaised);
    }

    [Fact]
    public async Task GateOut_VerifiedViolations_RaiseAllGateOutAlerts()
    {
        using var h = new AlertTestHarness();
        var now = DateTimeOffset.UtcNow;
        var v1 = Guid.NewGuid();

        // Pre-existing unresolved critical alert on container
        await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "TASK_WRONG_DESTINATION", ContainerNo: "CSQU3054383"));

        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits: [new GateVisitSnapshot(v1, "VIS-OUT", "CSQU3054383", 0.98, "MH12ZZ9999", 0.98, "OCR", null, "Pending", "Approved", "SEAL-WRONG", null, now.AddHours(-2), now, now.AddHours(-2), false, false, null)],
            Events:
            [
                new GateEventSnapshot(Guid.NewGuid(), v1, "VIS-OUT", "GATE_IN", "EDGE-01", now.AddHours(-2), now.AddHours(-2), null, "CSQU3054383", 0.98, "MH12AA1111", 0.98, []),
                new GateEventSnapshot(Guid.NewGuid(), v1, "VIS-OUT", "GATE_OUT", "EDGE-02", now, now, null, "CSQU3054383", 0.98, "MH12ZZ9999", 0.98, [])
            ],
            GatePasses: [],
            InventoryContainers: [new GateInventoryContainerSnapshot(Guid.NewGuid(), "CSQU3054383", "In Yard", "In Yard", "A", "A", "1", "1", null, "SEAL-ORIG", "ACME", false, false, now.AddDays(-5), null, now.AddDays(-5))],
            Holds: [new GateHoldSnapshot(Guid.NewGuid(), "CSQU3054383", "CH-100", "Customs Hold", "Inspection", "Active", "customs.officer", now.AddHours(-1), null, null)],
            Customs: [], InventoryMoves: [], InventoryAudits: [], Documents: [], DeviceTelemetry: [], RegisteredGateDevices: ["EDGE-01", "EDGE-02"]);

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Module: "GATE_OUT", PageSize: 50))).Items;

        Assert.Contains(alerts, a => a.Code == "GATE_OUT_MISMATCH");
        Assert.Contains(alerts, a => a.Code == "GATE_OUT_SEAL_MISMATCH");
        Assert.Contains(alerts, a => a.Code == "GATE_OUT_ACTIVE_HOLD");
        Assert.Contains(alerts, a => a.Code == "GATE_OUT_TASK_MISSING");
        Assert.Contains(alerts, a => a.Code == "GATE_OUT_DOCUMENT_MISSING");
        Assert.Contains(alerts, a => a.Code == "GATE_OUT_OPEN_ALERT");
    }

    [Fact]
    public async Task Tasks_Yard_Operator_Holds_Inventory_Security_AllVerified()
    {
        using var h = new AlertTestHarness();
        var now = DateTimeOffset.UtcNow;

        // Configure restricted & hold zones
        await h.Sender.Send(new UpdateSiteAlertSettingsCommand(
            h.ClientId, h.SiteId, "UTC", 6, 22, [], ["Z"], ["H"], 120, null, "admin"));

        var afterHoursTimestamp = new DateTimeOffset(now.Year, now.Month, now.Day, 2, 0, 0, TimeSpan.Zero); // 02:00 UTC (outside 06-22)

        // Gate snapshot: held container, 35-day dwell, 27-day dwell, duplicate active container, manual move without task, edited audit
        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits: [], Events: [], GatePasses: [],
            InventoryContainers:
            [
                new GateInventoryContainerSnapshot(Guid.NewGuid(), "CSQU3054383", "In Yard", "In Yard", "A", "A", "1", "1", null, "S1", "CUST-1", false, true, now.AddDays(-35), null, now.AddDays(-35)),
                new GateInventoryContainerSnapshot(Guid.NewGuid(), "MSCU6639870", "In Yard", "In Yard", "B", "B", "1", "1", null, "S2", "CUST-1", false, false, now.AddDays(-27), null, now.AddDays(-27)),
                new GateInventoryContainerSnapshot(Guid.NewGuid(), "MSCU6639870", "In Yard", "In Yard", "C", "C", "1", "1", null, "S2", "CUST-1", false, false, now.AddDays(-1), null, now.AddDays(-1))
            ],
            Holds:
            [
                new GateHoldSnapshot(Guid.NewGuid(), "CSQU3054383", "CH-999", "Seized Customs", "Seized cargo", "Active", "customs", afterHoursTimestamp.AddHours(-1), null, null),
                new GateHoldSnapshot(Guid.NewGuid(), "MSCU6639870", "CH-888", "Customs", "Cleared", "Released", "customs", now.AddDays(-2), "customs", now.AddHours(-1))
            ],
            Customs: [],
            InventoryMoves: [new GateInventoryMoveSnapshot(Guid.NewGuid(), "MSCU6639870", "", "B", "C", "Manual shift", "OP-1", "RS-1", now.AddMinutes(-10))],
            InventoryAudits: [new GateAuditSnapshot(Guid.NewGuid(), "MSCU6639870", now.AddMinutes(-5), "clerk", "EDIT_SEAL", "Seal updated", null, "Correction")],
            Documents: [],
            DeviceTelemetry: [new GateDeviceTelemetrySnapshot("GATE-CAM-1", "GATE_IN", 2, 1, 1, "[]", now, now)],
            RegisteredGateDevices: ["GATE-CAM-1"]);

        h.YardOps.Snapshot = new YardOpsEvaluationSnapshot(
            Tasks:
            [
                new YardTaskSnapshot("TSK-WRONG", "DROP", "HIGH", "COMPLETED", "CSQU3054383", "GATE", "C-3-A-1", "RS-01", "OP-01", "Raj", now.AddHours(-1), "ON_TRACK", now.AddHours(-2), "planner", now, now, "Planner override", null, null),
                new YardTaskSnapshot("TSK-HELD", "PICKUP", "HIGH", "ASSIGNED", "CSQU3054383", "A-1-A-1", "GATE", "RS-01", "OP-01", "Raj", afterHoursTimestamp.AddMinutes(-30), "OVERDUE", afterHoursTimestamp.AddHours(-2), "planner", now, null, null, null, null),
                new YardTaskSnapshot("TSK-PENDING", "DROP", "MEDIUM", "UNASSIGNED", "MSCU6639870", "GATE", "PENDING", null, null, null, now.AddMinutes(15), "AT_RISK", now.AddMinutes(-30), "system", now, null, null, null, null)
            ],
            YardEvents:
            [
                // Drop on expired task with wrong equipment & wrong container & after hours & restricted block Z & poor GPS & clock drift
                new YardEventSnapshot(Guid.NewGuid(), "VIS-1", "STACKER", 2, "RS-99", now.AddMinutes(-10), afterHoursTimestamp, now, "CSQU3054383", 0.72, 5.5, "SINGLE", 3.1, null, null, null, Guid.NewGuid(), "Z-1-A", "1", "TSK-HELD", false, 18.9, 73.0, ["https://img/y1.jpg"]),
                // Unlinked unknown drop (no task, no parking spot)
                new YardEventSnapshot(Guid.NewGuid(), "VIS-2", "STACKER", 2, "RS-02", now, now.AddMinutes(-5), now, "BAD12345678", 0.95, 0.2, "RTK_FIXED", 0.8, null, null, null, null, "UNKNOWN", null, null, false, 18.9, 73.0, []),
                // Unmatched pick older than 30 min
                new YardEventSnapshot(Guid.NewGuid(), "VIS-3", "STACKER", 1, "RS-02", now.AddMinutes(-45), now.AddMinutes(-45), now.AddMinutes(-45), "MSCU6639870", 0.99, 0.2, "RTK_FIXED", 0.8, null, null, null, Guid.NewGuid(), "B-1-A", "1", "TSK-PENDING", false, 18.9, 73.0, [])
            ],
            ActivePlacements:
            [
                new YardPlacementSnapshot(Guid.NewGuid(), "CSQU3054383", "C", "A", 3, 2, "C-3-A-2", now)
            ],
            Approvals:
            [
                new YardTaskApprovalSnapshot(Guid.NewGuid(), null, "MSCU6639870", "B-1-A", "D-1-A", "Manual re-spot", "PENDING", "OP-02", now.AddMinutes(-5), null)
            ],
            TaskAudits:
            [
                new YardTaskAuditSnapshot(Guid.NewGuid(), "TSK-WRONG", "task", "HARDWARE_DROP_COMPLETED",
                    "Task auto-completed from hardware drop event. Destination updated from 'B-5-A-1' to 'C-3-A-1'.", "hardware:RS-01", now)
            ],
            Zones: [],
            YardHolds: [],
            ActiveEquipmentIds: ["RS-01", "RS-02"]);

        h.Admin.Snapshot = new AdminEvaluationSnapshot(
            AuditLogs:
            [
                new AdminAuditLogSnapshot(1, h.UserId, "SiteRoleAssigned", "User", h.UserId.ToString(), h.ClientId, h.SiteId, "SiteAdmin", now.AddMinutes(-5)),
                new AdminAuditLogSnapshot(2, h.UserId, "ForbiddenAction", "Alert", "1", h.ClientId, h.SiteId, "Denied", now.AddMinutes(-4)),
                new AdminAuditLogSnapshot(3, h.UserId, "ForbiddenAction", "Alert", "2", h.ClientId, h.SiteId, "Denied", now.AddMinutes(-3)),
                new AdminAuditLogSnapshot(4, h.UserId, "ForbiddenAction", "Alert", "3", h.ClientId, h.SiteId, "Denied", now.AddMinutes(-2))
            ],
            UsersWithFailures:
            [
                new AdminUserLockoutSnapshot(h.UserId, "bad.actor", "bad@cfs.local", 5, now.AddMinutes(10))
            ]);

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var codes = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, PageSize: 100))).Items
            .Select(x => x.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Tasks
        Assert.Contains("TASK_WRONG_DESTINATION", codes);
        Assert.Contains("TASK_EXPIRED_USED", codes);
        Assert.Contains("TASK_HELD_CONTAINER", codes);
        Assert.Contains("TASK_DESTINATION_PENDING", codes);
        Assert.Contains("TASK_OVERDUE", codes);
        Assert.Contains("TASK_DUE_SOON", codes);
        Assert.Contains("TASK_DESTINATION_OVERRIDDEN", codes);

        // Yard
        Assert.Contains("YARD_MOVE_WITHOUT_TASK", codes);
        Assert.Contains("YARD_POSITION_MISMATCH", codes);
        Assert.Contains("YARD_RESTRICTED_AREA", codes);
        Assert.Contains("YARD_AFTER_HOURS_MOVE", codes);
        Assert.Contains("YARD_PICK_NOT_DROPPED", codes);
        Assert.Contains("YARD_UNKNOWN_LOCATION", codes);
        Assert.Contains("YARD_CONTAINER_UNVERIFIED", codes);

        // Operator
        Assert.Contains("OPERATOR_HELD_CONTAINER", codes);
        Assert.Contains("OPERATOR_MOVE_REQUEST", codes);
        Assert.Contains("OPERATOR_WRONG_EQUIPMENT", codes);

        // Holds
        Assert.Contains("HOLD_PLACED", codes);
        Assert.Contains("HOLD_RELEASED", codes);
        Assert.Contains("HOLD_NOT_IN_ZONE", codes);

        // Inventory & Dwell
        Assert.Contains("DWELL_OVER_30_DAYS", codes);
        Assert.Contains("DWELL_NEAR_30_DAYS", codes);
        Assert.Contains("INVENTORY_MOVE_NO_TASK", codes);
        Assert.Contains("INVENTORY_DUPLICATE", codes);
        Assert.Contains("INVENTORY_RECORD_EDITED", codes);

        // Devices (from Gate telemetry & YardOps GPS/clock)
        Assert.Contains("DEVICE_GATE_CAMERA_OFFLINE", codes);
        Assert.Contains("DEVICE_GPS_POOR_FIX", codes);
        Assert.Contains("DEVICE_TIME_NOT_SYNCED", codes);

        // Security & Roles
        Assert.Contains("AUTH_REPEATED_FAILURE", codes);
        Assert.Contains("AUTH_BLOCKED_ACTION", codes);
        Assert.Contains("ROLE_CHANGED", codes);
    }

    [Fact]
    public async Task RepeatedPatternAnalysis_DetectsOperatorAppearingIn5Exceptions()
    {
        using var h = new AlertTestHarness();

        string[] codes = ["TASK_OVERDUE", "OPERATOR_WRONG_EQUIPMENT", "YARD_UNKNOWN_LOCATION", "YARD_PICK_NOT_DROPPED", "YARD_CONTAINER_UNVERIFIED"];
        for (var i = 0; i < codes.Length; i++)
        {
            await h.Sender.Send(new RaiseAlertCommand(
                h.ClientId, h.SiteId, codes[i],
                ContainerNo: $"CSQU30543{i}3",
                OperatorId: "OP-REPEAT-01"));
        }

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var pattern = await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "PATTERN_REPEATED_EXCEPTION"));
        Assert.Single(pattern.Items);
        Assert.Equal("OP-REPEAT-01", pattern.Items[0].OperatorId);
    }

    [Fact]
    public async Task UnhealthyGateOrYardOpsInterface_RaisesSystemInterfaceDownAndGateOutUnknown()
    {
        using var h = new AlertTestHarness();
        h.Gate.Health = new ServiceProbeResult("CFS.Gate", false, "Connection refused");
        h.YardOps.Health = new ServiceProbeResult("CFS.YardOps", false, "Timeout");

        var report = await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        Assert.Equal(2, report.InterfaceWarnings.Count);

        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, PageSize: 20))).Items;
        Assert.Equal(2, alerts.Count(a => a.Code == "SYSTEM_INTERFACE_DOWN"));
        Assert.Contains(alerts, a => a.Code == "GATE_OUT_STATUS_UNKNOWN");
    }

    [Fact]
    public async Task Repeated200PassIdempotencyVerification_ProducesZeroDuplicateAlerts()
    {
        using var h = new AlertTestHarness();
        var now = DateTimeOffset.UtcNow;

        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits: [], Events: [], GatePasses: [],
            InventoryContainers:
            [
                new GateInventoryContainerSnapshot(Guid.NewGuid(), "CSQU3054383", "In Yard", "In Yard", "A", "A", "1", "1", null, "S1", "CUST", false, false, now.AddDays(-35), null, now.AddDays(-35))
            ],
            Holds: [], Customs: [], InventoryMoves: [], InventoryAudits: [], Documents: [], DeviceTelemetry: [], RegisteredGateDevices: []);

        // Verify across 200 consecutive evaluation passes that exactly ONE alert exists with occurrenceCount == 200
        for (var i = 0; i < 200; i++)
        {
            await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        }

        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "DWELL_OVER_30_DAYS"))).Items;
        Assert.Single(alerts);
        Assert.Equal(200, alerts[0].OccurrenceCount);

        var holds = await h.Sender.Send(new ListSecurityHoldsQuery(h.ClientId, h.SiteId, "CSQU3054383"));
        Assert.Single(holds);
    }

    [Fact]
    public async Task GateDeviceTelemetry_NewStatusEventGeneratesNewRealTimeAlertRegardlessOfPreviousOpenOrResolvedStatus()
    {
        using var h = new AlertTestHarness();
        var t0 = DateTimeOffset.UtcNow.AddMinutes(-2);

        // 1. EVT-1: GATE_IN goes offline while GATE_OUT on same device_id is healthy -> raises Alert #1
        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits: [], Events: [], GatePasses: [], InventoryContainers: [],
            Holds: [], Customs: [], InventoryMoves: [], InventoryAudits: [], Documents: [],
            DeviceTelemetry:
            [
                new GateDeviceTelemetrySnapshot("EDGE-GATE-01", "GATE_OUT", 2, 2, 0, "[]", t0.AddSeconds(5), t0.AddSeconds(5), "EVT-OUT-1"),
                new GateDeviceTelemetrySnapshot("EDGE-GATE-01", "GATE_IN", 2, 1, 1, "[]", t0, t0, "EVT-IN-1")
            ],
            RegisteredGateDevices: []);

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var alerts1 = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "DEVICE_GATE_CAMERA_OFFLINE"))).Items;
        var alert1 = Assert.Single(alerts1);
        Assert.Equal("OPEN", alert1.Status);
        Assert.Equal("GATE_IN", alert1.Location);
        Assert.Single(h.Realtime.Raised);

        // 2. Re-evaluating same EVT-1 does NOT create duplicate alerts
        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var alertsAfterRepeat = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "DEVICE_GATE_CAMERA_OFFLINE"))).Items;
        Assert.Single(alertsAfterRepeat);

        // 3. New status-change data arrives (EVT-IN-2, cameras_off=2) while Alert #1 is still OPEN (unsolved) -> raises NEW Alert #2
        var t1 = t0.AddSeconds(30);
        h.Gate.Snapshot = h.Gate.Snapshot with
        {
            DeviceTelemetry =
            [
                new GateDeviceTelemetrySnapshot("EDGE-GATE-01", "GATE_OUT", 2, 2, 0, "[]", t0.AddSeconds(5), t0.AddSeconds(5), "EVT-OUT-1"),
                new GateDeviceTelemetrySnapshot("EDGE-GATE-01", "GATE_IN", 2, 0, 2, "[]", t1, t1, "EVT-IN-2")
            ]
        };

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var alerts2 = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "DEVICE_GATE_CAMERA_OFFLINE"))).Items;
        Assert.Equal(2, alerts2.Count);
        Assert.Equal(2, h.Realtime.Raised.Count);

        // 4. Resolving Alert #2 and re-evaluating same EVT-IN-2 does NOT re-raise old EVT-IN-2
        var newestAlert = alerts2.First(a => a.Id != alert1.Id);
        await h.Sender.Send(new ResolveAlertCommand(
            h.ClientId, h.SiteId, newestAlert.Id, "Fixed camera", null, null, null, h.UserId, "op.1"));
        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var alertsAfterResolve = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "DEVICE_GATE_CAMERA_OFFLINE"))).Items;
        Assert.Equal(2, alertsAfterResolve.Count);
    }

    private sealed class DictConfiguration(Dictionary<string, string?> values) : Microsoft.Extensions.Configuration.IConfiguration
    {
        public string? this[string key]
        {
            get => values.TryGetValue(key, out var v) ? v : null;
            set => values[key] = value;
        }

        public IEnumerable<Microsoft.Extensions.Configuration.IConfigurationSection> GetChildren() => [];
        public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() =>
            throw new NotSupportedException();
        public Microsoft.Extensions.Configuration.IConfigurationSection GetSection(string key) =>
            new DictSection(this, key);

        private sealed class DictSection(DictConfiguration root, string key) : Microsoft.Extensions.Configuration.IConfigurationSection
        {
            public string? this[string k]
            {
                get => root[$"{key}:{k}"];
                set => root[$"{key}:{k}"] = value;
            }
            public string Key => key.Split(':').Last();
            public string Path => key;
            public string? Value { get => root[key]; set => root[key] = value; }
            public IEnumerable<Microsoft.Extensions.Configuration.IConfigurationSection> GetChildren() => [];
            public Microsoft.Extensions.Primitives.IChangeToken GetReloadToken() => throw new NotSupportedException();
            public Microsoft.Extensions.Configuration.IConfigurationSection GetSection(string k) => new DictSection(root, $"{key}:{k}");
        }
    }

    [Fact]
    public async Task RealTimeOnly_SkipsOld24hEvents_AndRaisesNewEventsWithGateInCorrelation()
    {
        var now = DateTimeOffset.UtcNow;
        var cutoff = now.AddMinutes(-5);
        var config = new DictConfiguration(new Dictionary<string, string?>
        {
            ["Alerts:Enabled"] = "true",
            ["Alerts:RealTimeOnly"] = "true",
            ["Alerts:RealTimeSinceUtc"] = cutoff.ToString("O")
        });

        using var h = new AlertTestHarness(config);
        var oldVisitId = Guid.NewGuid();
        var oldGateInTime = now.AddHours(-3);
        var newGateOutTime = now.AddMinutes(-1);

        // Old GATE_IN (3h ago, low OCR) and old pending task (6h ago) must be skipped,
        // while new GATE_OUT (1m ago) whose container differs from that old GATE_IN must raise GATE_OUT_MISMATCH!
        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits:
            [
                new GateVisitSnapshot(oldVisitId, "VIS-OLD", "CSQU3054383", 0.50, "MH12AB1234", 0.99, "OCR", "GP-1", "Approved", "Approved", null, null, oldGateInTime, newGateOutTime, oldGateInTime, false, false, null)
            ],
            Events:
            [
                new GateEventSnapshot(Guid.NewGuid(), oldVisitId, "VIS-OLD", "GATE_IN", "EDGE-01", oldGateInTime, oldGateInTime, null, "CSQU3054383", 0.50, "MH12AB1234", 0.99, []),
                new GateEventSnapshot(Guid.NewGuid(), oldVisitId, "VIS-OLD", "GATE_OUT", "EDGE-02", newGateOutTime, newGateOutTime, null, "MSCU6639870", 0.98, "MH12AB1234", 0.99, [])
            ],
            GatePasses:
            [
                new GatePassSnapshot(Guid.NewGuid(), "GP-1", "MSCU6639870", "GATE_OUT", "ACTIVE", oldGateInTime)
            ],
            InventoryContainers: [],
            Holds: [],
            Customs: [],
            InventoryMoves: [],
            InventoryAudits: [],
            Documents: [],
            DeviceTelemetry: [],
            RegisteredGateDevices: ["EDGE-01", "EDGE-02"]);

        h.YardOps.Snapshot = FakeYardOpsDataReader.EmptyYardSnapshot() with
        {
            Tasks =
            [
                new YardTaskSnapshot("TSK-OLD-PENDING", "DROP", "NORMAL", "UNASSIGNED", "CSQU3054383", "GATE", "", null, null, null, null, "ON_TIME", now.AddHours(-6), "sys", now.AddHours(-6), null, null, null, null),
                new YardTaskSnapshot("TSK-DONE", "DELIVERY", "NORMAL", "COMPLETED", "MSCU6639870", "A-1-1-1", "GATE", null, null, null, null, "ON_TIME", oldGateInTime, "sys", newGateOutTime, newGateOutTime, null, null, null)
            ]
        };

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, PageSize: 50))).Items;

        Assert.DoesNotContain(alerts, a => a.Code == "GATE_OCR_LOW_CONFIDENCE");
        Assert.DoesNotContain(alerts, a => a.Code == "TASK_DESTINATION_PENDING");
        var mismatch = Assert.Single(alerts, a => a.Code == "GATE_OUT_MISMATCH");
        Assert.Equal("MSCU6639870", mismatch.ContainerNo);
    }

    [Fact]
    public async Task RealTimeOnly_ResolvedAlertForProcessedEventDoesNotReRaise_NewEventRaises()
    {
        var now = DateTimeOffset.UtcNow;
        var cutoff = now.AddMinutes(-10);
        var config = new DictConfiguration(new Dictionary<string, string?>
        {
            ["Alerts:Enabled"] = "true",
            ["Alerts:RealTimeOnly"] = "true",
            ["Alerts:RealTimeSinceUtc"] = cutoff.ToString("O")
        });

        using var h = new AlertTestHarness(config);
        var visit1 = Guid.NewGuid();
        var t1 = now.AddMinutes(-2);

        h.Gate.Snapshot = new GateEvaluationSnapshot(
            Visits: [new GateVisitSnapshot(visit1, "VIS-RT-1", "CSQU3054383", 0.72, "MH12AB1234", 0.99, "OCR", null, "Approved", "Approved", null, null, t1, null, t1, false, false, null)],
            Events: [new GateEventSnapshot(Guid.NewGuid(), visit1, "VIS-RT-1", "GATE_IN", "EDGE-01", t1, t1, null, "CSQU3054383", 0.72, "MH12AB1234", 0.99, [])],
            GatePasses: [], InventoryContainers: [], Holds: [], Customs: [], InventoryMoves: [], InventoryAudits: [], Documents: [], DeviceTelemetry: [], RegisteredGateDevices: ["EDGE-01"]);

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var first = Assert.Single((await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "GATE_OCR_LOW_CONFIDENCE"))).Items);

        // Resolve first alert and re-run evaluation with the same event -> must not re-raise
        await h.Sender.Send(new ResolveAlertCommand(h.ClientId, h.SiteId, first.Id, "Reviewed", null, null, null, h.UserId, "op.1"));
        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var afterResolve = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "GATE_OCR_LOW_CONFIDENCE"))).Items;
        Assert.Single(afterResolve);

        // New event arrives with a newer timestamp -> raises a new alert
        var visit2 = Guid.NewGuid();
        var t2 = now.AddMinutes(-1);
        h.Gate.Snapshot = h.Gate.Snapshot with
        {
            Visits = [.. h.Gate.Snapshot.Visits, new GateVisitSnapshot(visit2, "VIS-RT-2", "CSQU3054383", 0.65, "MH12AB1234", 0.99, "OCR", null, "Approved", "Approved", null, null, t2, null, t2, false, false, null)],
            Events = [.. h.Gate.Snapshot.Events, new GateEventSnapshot(Guid.NewGuid(), visit2, "VIS-RT-2", "GATE_IN", "EDGE-01", t2, t2, null, "CSQU3054383", 0.65, "MH12AB1234", 0.99, [])]
        };

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        var afterNew = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "GATE_OCR_LOW_CONFIDENCE"))).Items;
        Assert.Equal(2, afterNew.Count);
    }
}
