using CFS.Alerts.Application.Alerts.Queries;
using CFS.Alerts.Application.Devices;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Enums;
using CFS.Alerts.Test.TestHelpers;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.Alerts.Test;

public sealed class DeviceMonitoringTests
{
    [Fact]
    public async Task Heartbeat_HealthBreaches_ShutdownDuringTask_RecoveryAutoClosesOfflineAndRecordsDowntime()
    {
        using var h = new AlertTestHarness();
        var now = DateTimeOffset.UtcNow;

        // 1. Register online device with health issues (low fps, camera blocked, high CPU, clock skew)
        var status = await h.Sender.Send(new RecordDeviceHeartbeatCommand(
            h.ClientId, h.SiteId, "STACKER-CAM-01", "Stacker 1 Bullet Cam", "StackerBulletCamera", "RS-01",
            DeviceTimestamp: now.AddMinutes(-5),
            FrameRateFps: 8,
            CameraBlocked: true,
            CpuPercent: 95,
            StorageRetentionDays: 120,
            RecorderFailed: true,
            GpsFixType: "NO_FIX",
            GpsAccuracyMeters: 4.5,
            SensorReadingBad: true));

        Assert.Equal("Degraded", status.Status);
        var healthCodes = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Module: "DEVICES", PageSize: 50)))
            .Items.Select(x => x.Code).ToHashSet();

        Assert.Contains("DEVICE_CAMERA_BLOCKED", healthCodes);
        Assert.Contains("DEVICE_RECORDER_FAILED", healthCodes);
        Assert.Contains("DEVICE_STORAGE_LOW", healthCodes);
        Assert.Contains("DEVICE_LOW_FRAME_RATE", healthCodes);
        Assert.Contains("DEVICE_EDGE_BOX_HEALTH", healthCodes);
        Assert.Contains("DEVICE_GPS_POOR_FIX", healthCodes);
        Assert.Contains("DEVICE_SENSOR_BAD_READING", healthCodes);
        Assert.Contains("DEVICE_TIME_NOT_SYNCED", healthCodes);

        // 2. Explicit shutdown while task is in progress -> DEVICE_SWITCHED_OFF + DEVICE_OFF_DURING_TASK (CRITICAL)
        var off = await h.Sender.Send(new RecordDeviceHeartbeatCommand(
            h.ClientId, h.SiteId, "STACKER-CAM-01", "Stacker 1 Bullet Cam", "StackerBulletCamera", "RS-01",
            ReportedStatus: "SwitchedOff",
            Reason: "Power cut",
            HasActiveTaskOnEquipment: true));

        Assert.Equal("SwitchedOff", off.Status);
        var alertsAfterOff = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Module: "DEVICES", PageSize: 50))).Items;
        Assert.Contains(alertsAfterOff, a => a.Code == "DEVICE_SWITCHED_OFF" && a.Status == "OPEN");
        Assert.Contains(alertsAfterOff, a => a.Code == "DEVICE_OFF_DURING_TASK" && a.Level == "CRITICAL");

        // 3. Recovery heartbeat -> auto-closes DEVICE_SWITCHED_OFF, raises DEVICE_BACK_ONLINE, saves downtime
        var back = await h.Sender.Send(new RecordDeviceHeartbeatCommand(
            h.ClientId, h.SiteId, "STACKER-CAM-01", "Stacker 1 Bullet Cam", "StackerBulletCamera", "RS-01",
            ReportedStatus: "Online"));

        Assert.Equal("Online", back.Status);
        var alertsAfterRecovery = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Module: "DEVICES", PageSize: 50))).Items;
        Assert.Contains(alertsAfterRecovery, a => a.Code == "DEVICE_SWITCHED_OFF" && a.Status == "RESOLVED");
        Assert.Contains(alertsAfterRecovery, a => a.Code == "DEVICE_BACK_ONLINE");

        var history = await h.Sender.Send(new GetDeviceStatusHistoryQuery(h.ClientId, h.SiteId, "STACKER-CAM-01"));
        Assert.True(history.Count >= 3);
        Assert.Contains(history, x => x.NewStatus == "SwitchedOff" && x.TotalDowntimeSeconds.HasValue);
    }

    [Fact]
    public async Task MultipleOfflineDevicesAtSameGate_GroupIntoSingleNetworkDownAlert_AndDetectFlappingAndMaintenanceOverdue()
    {
        using var h = new AlertTestHarness();
        var now = DateTimeOffset.UtcNow;

        // Seed 2 stale devices at GATE-1 + 1 overdue maintenance device at GATE-2
        await h.Sender.Send(new RecordDeviceHeartbeatCommand(h.ClientId, h.SiteId, "G1-ANPR", "Gate 1 ANPR", "GateAnprCamera", "GATE-1"));
        await h.Sender.Send(new RecordDeviceHeartbeatCommand(h.ClientId, h.SiteId, "G1-OCR", "Gate 1 OCR", "GateOcrCamera", "GATE-1"));
        await h.Sender.Send(new RecordDeviceHeartbeatCommand(h.ClientId, h.SiteId, "G2-CCTV", "Gate 2 CCTV", "CctvCamera", "GATE-2"));

        // Put G2-CCTV into expired maintenance window
        await h.Sender.Send(new SetDeviceMaintenanceCommand(
            h.ClientId, h.SiteId, "G2-CCTV", true, now.AddMinutes(-15), "Lens swap", "tech.1"));

        // Make GATE-1 devices stale past 120s timeout
        var g1Devices = await h.Db.DeviceStatuses.Where(d => d.GateOrEquipment == "GATE-1").ToListAsync();
        foreach (var d in g1Devices) d.LastSeenAt = now.AddMinutes(-5);
        await h.Db.SaveChangesAsync();

        await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);

        var alerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Module: "DEVICES", PageSize: 50))).Items;
        Assert.Single(alerts, a => a.Code == "DEVICE_NETWORK_DOWN");
        Assert.DoesNotContain(alerts, a => a.Code == "DEVICE_GATE_CAMERA_OFFLINE"); // grouped into NETWORK_DOWN!
        Assert.Contains(alerts, a => a.Code == "DEVICE_MAINTENANCE_OVERDUE" && a.DeviceId == "G2-CCTV");

        // Flapping test: 3 cycles of SwitchedOff -> Online in 30m raises ONE DEVICE_FLAPPING alert
        for (var i = 0; i < 3; i++)
        {
            await h.Sender.Send(new RecordDeviceHeartbeatCommand(h.ClientId, h.SiteId, "FLAP-01", "Flap Box", "StackerEdgeBox", "RS-05", ReportedStatus: "SwitchedOff"));
            await h.Sender.Send(new RecordDeviceHeartbeatCommand(h.ClientId, h.SiteId, "FLAP-01", "Flap Box", "StackerEdgeBox", "RS-05", ReportedStatus: "Online"));
        }

        var flapAlerts = (await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "DEVICE_FLAPPING"))).Items;
        Assert.Single(flapAlerts);
    }
}
