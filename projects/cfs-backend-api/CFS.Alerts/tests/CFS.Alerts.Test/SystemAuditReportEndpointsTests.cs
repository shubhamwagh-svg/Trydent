using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Alerts.Queries;
using CFS.Alerts.Application.Devices;
using CFS.Alerts.Domain.Entities;
using CFS.Alerts.Domain.Enums;
using CFS.Alerts.Test.TestHelpers;
using Xunit;

namespace CFS.Alerts.Test;

public sealed class SystemAuditReportEndpointsTests
{
    [Fact]
    public async Task SiteAlertHistory_And_NotificationLogs_And_RuleHistory_And_DeviceHistory_FilterAndPageCorrectly()
    {
        using var h = new AlertTestHarness();
        var otherSiteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var alert = new AlertRecord
        {
            Id = Guid.NewGuid(),
            AlertNumber = "ALT-00412",
            Code = "GATE_IN_CONTAINER_MISMATCH",
            Module = AlertModule.GATE_IN,
            Level = AlertLevel.HIGH,
            Status = AlertStatus.ACKNOWLEDGED,
            Basis = AlertBasis.PN_120,
            Title = "Gate In Container Mismatch",
            Description = "Mismatch",
            SystemAction = "HOLD",
            ClientId = h.ClientId,
            SiteId = h.SiteId,
            DeduplicationKey = "DEDUP-412",
            OccurredAt = now.AddMinutes(-30),
            RaisedAt = now.AddMinutes(-30),
            DueAt = now.AddMinutes(30)
        };
        var otherAlert = new AlertRecord
        {
            Id = Guid.NewGuid(),
            AlertNumber = "ALT-99999",
            Code = "GATE_IN_CONTAINER_MISMATCH",
            Module = AlertModule.GATE_IN,
            Level = AlertLevel.HIGH,
            Status = AlertStatus.OPEN,
            Basis = AlertBasis.PN_120,
            Title = "Other Site",
            Description = "Other",
            SystemAction = "HOLD",
            ClientId = h.ClientId,
            SiteId = otherSiteId,
            DeduplicationKey = "DEDUP-999",
            OccurredAt = now.AddMinutes(-10),
            RaisedAt = now.AddMinutes(-10),
            DueAt = now.AddMinutes(30)
        };

        await h.Db.Alerts.AddRangeAsync(alert, otherAlert);
        await h.Db.AlertHistory.AddRangeAsync(
            new AlertHistoryEntry
            {
                AlertId = alert.Id,
                ClientId = h.ClientId,
                SiteId = h.SiteId,
                Action = "RAISED",
                ToStatus = "OPEN",
                Details = "Auto raised",
                PerformedBy = "system",
                PerformedAt = now.AddMinutes(-30)
            },
            new AlertHistoryEntry
            {
                AlertId = alert.Id,
                ClientId = h.ClientId,
                SiteId = h.SiteId,
                Action = "ACKNOWLEDGED",
                FromStatus = "OPEN",
                ToStatus = "ACKNOWLEDGED",
                Details = "Assigned to operator Ravi",
                PerformedBy = "Site Admin",
                PerformedAt = now.AddMinutes(-5)
            },
            new AlertHistoryEntry
            {
                AlertId = otherAlert.Id,
                ClientId = h.ClientId,
                SiteId = otherSiteId,
                Action = "ACKNOWLEDGED",
                FromStatus = "OPEN",
                ToStatus = "ACKNOWLEDGED",
                Details = "Wrong site",
                PerformedBy = "Other Admin",
                PerformedAt = now.AddMinutes(-2)
            });

        await h.Db.NotificationDispatchLogs.AddRangeAsync(
            new NotificationDispatchLog
            {
                AlertId = alert.Id,
                ClientId = h.ClientId,
                SiteId = h.SiteId,
                Channel = "email",
                Recipient = "ops@company.com",
                Subject = "[HIGH] Gate In Container Mismatch",
                Status = "SENT",
                DispatchedAt = now.AddMinutes(-20)
            },
            new NotificationDispatchLog
            {
                AlertId = alert.Id,
                ClientId = h.ClientId,
                SiteId = h.SiteId,
                Channel = "sms",
                Recipient = "+919999999999",
                Subject = "SMS Alert",
                Status = "FAILED",
                ErrorMessage = "Gateway timeout",
                DispatchedAt = now.AddMinutes(-3)
            });

        await h.Db.AlertRuleHistory.AddRangeAsync(
            new AlertRuleHistoryEntry
            {
                ClientId = h.ClientId,
                SiteId = h.SiteId,
                Code = "GATE_IN_CONTAINER_MISMATCH",
                Module = AlertModule.GATE_IN,
                ChangedBy = "Site Admin",
                ChangedAt = now.AddHours(-2),
                ChangesJson = "[\"added ops@x.com\"]"
            },
            new AlertRuleHistoryEntry
            {
                ClientId = h.ClientId,
                SiteId = h.SiteId,
                Code = "DWELL_OVER_30_DAYS",
                Module = AlertModule.INVENTORY,
                ChangedBy = "Ops Lead",
                ChangedAt = now.AddMinutes(-15),
                ChangesJson = "[\"enabled\"]"
            });

        await h.Db.DeviceStatuses.AddAsync(new DeviceStatusRecord
        {
            ClientId = h.ClientId,
            SiteId = h.SiteId,
            DeviceId = "CAM-GATE-1",
            Name = "Gate 1 ANPR Camera",
            Type = DeviceType.GateOcrCamera,
            GateOrEquipment = "Gate In 1",
            Status = DeviceStatus.Offline,
            Health = DeviceHealth.Critical
        });
        await h.Db.DeviceStatusHistory.AddRangeAsync(
            new DeviceStatusHistory
            {
                ClientId = h.ClientId,
                SiteId = h.SiteId,
                DeviceId = "CAM-GATE-1",
                PreviousStatus = DeviceStatus.Online,
                NewStatus = DeviceStatus.Offline,
                Health = DeviceHealth.Critical,
                StartedAt = now.AddMinutes(-12),
                Reason = "No heartbeat received for 5 min",
                ChangedBy = "HeartbeatMonitor"
            },
            new DeviceStatusHistory
            {
                ClientId = h.ClientId,
                SiteId = otherSiteId,
                DeviceId = "CAM-OTHER",
                PreviousStatus = DeviceStatus.Online,
                NewStatus = DeviceStatus.Offline,
                Health = DeviceHealth.Critical,
                StartedAt = now.AddMinutes(-1),
                Reason = "Other site"
            });
        await h.Db.SaveChangesAsync();

        // Tab 6: GET /api/alerts/history
        var hist = await h.Sender.Send(new ListSiteAlertHistoryQuery(
            h.ClientId, h.SiteId, From: now.AddMinutes(-10), To: now, Action: "ACKNOWLEDGED", Page: 1, PageSize: 25, Q: "Ravi"));
        var histItem = Assert.Single(hist.Items);
        Assert.Equal("ALT-00412", histItem.AlertNo);
        Assert.Equal("OPEN", histItem.FromStatus);
        Assert.Equal("ACKNOWLEDGED", histItem.ToStatus);
        Assert.Equal("Site Admin", histItem.By);

        // Tab 7: GET /api/alerts/notifications/log
        var notifFailed = await h.Sender.Send(new ListNotificationLogsQuery(
            h.ClientId, h.SiteId, Channel: "SMS", Status: "FAILED", Q: "timeout"));
        var notifItem = Assert.Single(notifFailed.Items);
        Assert.Equal("ALT-00412", notifItem.AlertNo);
        Assert.Equal("SMS", notifItem.Channel);
        Assert.Equal("Gateway timeout", notifItem.Error);

        // Tab 8: GET /api/alerts/rules/history with From/To
        var ruleHist = await h.Sender.Send(new GetAlertRuleHistoryQuery(
            h.ClientId, h.SiteId, Module: null, Page: 1, PageSize: 50, From: now.AddMinutes(-30), To: now));
        var ruleItem = Assert.Single(ruleHist.Items);
        Assert.Equal("DWELL_OVER_30_DAYS", ruleItem.Code);

        // Tab 9: GET /api/devices/status-history
        var devHist = await h.Sender.Send(new ListSiteDeviceStatusHistoryQuery(
            h.ClientId, h.SiteId, From: now.AddMinutes(-20), To: now, Q: "ANPR"));
        var devItem = Assert.Single(devHist.Items);
        Assert.Equal("Gate 1 ANPR Camera", devItem.DeviceName);
        Assert.Equal("OFFLINE", devItem.Status);
        Assert.Equal("ONLINE", devItem.PreviousStatus);
    }
}

