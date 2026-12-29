using System.Text;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Alerts.Queries;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.DTOs;
using CFS.Alerts.Domain.Entities;
using CFS.Alerts.Domain.Enums;
using CFS.Alerts.Infrastructure.Notifications;
using CFS.Alerts.Test.TestHelpers;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CFS.Alerts.Test;

public sealed class AlertLifecycleAndRulesTests
{
    [Fact]
    public async Task FullLifecycle_Open_Acknowledge_Assign_Note_Resolve_CreatesImmutableHistoryAndPreservesHold()
    {
        using var h = new AlertTestHarness();

        // 1. Raise Critical alert that triggers System Security Hold
        var raised = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "TASK_WRONG_DESTINATION",
            ContainerNo: "CSQU3054383",
            TaskId: "TSK-001248",
            ExpectedValue: "B-5-A-1",
            ActualValue: "C-3-A-G",
            OperatorId: "OP-01",
            EquipmentId: "RS-01",
            Images: ["https://blob/img1.jpg"]));

        Assert.True(raised.Raised);
        var alertId = raised.Alert!.Id;
        Assert.StartsWith("ALT-", alertId);
        Assert.NotNull(raised.Alert.SecurityHoldId);
        Assert.Single(h.Realtime.Raised);

        // 2. Acknowledge
        var ack = await h.Sender.Send(new AcknowledgeAlertCommand(
            h.ClientId, h.SiteId, alertId, h.UserId, "ops.supervisor", "Checking yard slot now"));
        Assert.Equal("ACKNOWLEDGED", ack.Status);
        Assert.Equal("ops.supervisor", ack.AcknowledgedBy);

        // 3. Assign
        var assigned = await h.Sender.Send(new AssignAlertCommand(
            h.ClientId, h.SiteId, alertId, "yard.lead", h.UserId, "ops.supervisor"));
        Assert.Equal("yard.lead", assigned.AssignedTo);

        // 4. Add Note & Evidence -> moves to IN_PROGRESS
        var detail = await h.Sender.Send(new AddAlertNoteCommand(
            h.ClientId, h.SiteId, alertId,
            "Physical inspection verified container at C-3-A-G",
            ["https://blob/img2.jpg"],
            ["https://blob/report.pdf"],
            h.UserId, "yard.lead"));
        Assert.Equal("IN_PROGRESS", detail.Alert.Status);
        Assert.Equal(2, detail.Alert.Images.Count);
        Assert.Single(detail.Alert.Documents);
        Assert.Single(detail.Notes);

        // 5. Resolve without ActionTaken must fail validation
        await Assert.ThrowsAsync<ValidationException>(() =>
            h.Sender.Send(new ResolveAlertCommand(
                h.ClientId, h.SiteId, alertId, "", null, null, null, h.UserId, "yard.lead")));

        // 6. Resolve with mandatory ActionTaken
        var resolved = await h.Sender.Send(new ResolveAlertCommand(
            h.ClientId, h.SiteId, alertId,
            "Verified slot and scheduled re-stacking task",
            "Physical verification completed",
            null, null, h.UserId, "yard.lead"));

        Assert.Equal("RESOLVED", resolved.Status);
        Assert.Equal("Verified slot and scheduled re-stacking task", resolved.ActionTaken);
        Assert.Equal("yard.lead", resolved.ClosedBy);

        // 7. Rule check: Closing alert MUST NOT release the System Security Hold
        var holds = await h.Sender.Send(new ListSecurityHoldsQuery(h.ClientId, h.SiteId, "CSQU3054383"));
        Assert.Single(holds);
        Assert.Equal("ACTIVE", holds[0].Status);

        // 8. Unauthorized non-senior release attempt raises HOLD_RELEASE_DENIED and throws Forbidden
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            h.Sender.Send(new ReleaseSecurityHoldCommand(
                h.ClientId, h.SiteId, holds[0].Id, "REF-01", "Trying release",
                h.UserId, "junior.clerk", IsSeniorCfsStaff: false)));

        var deniedAlerts = await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Code: "HOLD_RELEASE_DENIED"));
        Assert.Single(deniedAlerts.Items);

        // 9. Authorized senior CFS staff releases System Security Hold -> raises HOLD_RELEASED
        var releasedHold = await h.Sender.Send(new ReleaseSecurityHoldCommand(
            h.ClientId, h.SiteId, holds[0].Id, "CFS-SR-2026-99", "Senior verification complete",
            h.UserId, "senior.manager", IsSeniorCfsStaff: true));
        Assert.Equal("RELEASED", releasedHold.Status);

        // 10. Immutable history contains all 5 lifecycle rows
        var history = await h.Sender.Send(new GetAlertHistoryQuery(h.ClientId, h.SiteId, alertId));
        Assert.Equal(5, history.Count);
        Assert.Contains(history, x => x.Action == "RAISED");
        Assert.Contains(history, x => x.Action == "ACKNOWLEDGED");
        Assert.Contains(history, x => x.Action == "ASSIGNED");
        Assert.Contains(history, x => x.Action == "NOTE_ADDED");
        Assert.Contains(history, x => x.Action == "RESOLVED");
    }

    [Fact]
    public async Task SiteRules_CanOverrideLevelThresholdResponseTimeAndDisableRule()
    {
        using var h = new AlertTestHarness();

        var updated = await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [
                new UpdateAlertRuleItem("GATE_OCR_LOW_CONFIDENCE", "HIGH", true, 0.85, "ratio", 10, "Gate Manager", ["portal", "email"], ["gate@cfs.local"]),
                new UpdateAlertRuleItem("TASK_DUE_SOON", null, false, null, null, null, null, null, null)
            ],
            "site.admin"));

        Assert.Equal(2, updated.Count);
        Assert.Equal("HIGH", updated[0].Level);
        Assert.Equal(0.85, updated[0].ThresholdValue);
        Assert.Equal(10, updated[0].ResponseTimeMinutes);
        Assert.False(updated[1].Enabled);

        // Disabled rule must be skipped cleanly
        var skipped = await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "TASK_DUE_SOON", TaskId: "TSK-1"));
        Assert.True(skipped.SkippedDisabled);
        Assert.False(skipped.Raised);
        Assert.Null(skipped.Alert);

        // Overridden rule uses new level & SLA
        var raised = await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "GATE_OCR_LOW_CONFIDENCE", ContainerNo: "CSQU3054383"));
        Assert.True(raised.Raised);
        Assert.Equal("HIGH", raised.Alert!.Level);
        Assert.InRange((raised.Alert.DueAt - raised.Alert.RaisedAt).TotalMinutes, 9.5, 10.5);
    }

    [Fact]
    public async Task Summary_ListFiltering_And_CsvJsonExport_WorkAccurately()
    {
        using var h = new AlertTestHarness();

        await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "TASK_WRONG_DESTINATION", ContainerNo: "CSQU3054383", TaskId: "TSK-1"));
        await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "GATE_MANUAL_ENTRY", ContainerNo: "MSCU6639870", VisitId: "VIS-1"));
        await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "DWELL_NEAR_30_DAYS", ContainerNo: "TGHU1111111"));

        var summary = await h.Sender.Send(new GetAlertSummaryQuery(h.ClientId, h.SiteId));
        Assert.Equal(3, summary.TotalOpen);
        Assert.Equal(1, summary.CriticalOpen);
        Assert.Equal(1, summary.ByModule["TASKS"]);
        Assert.Equal(1, summary.ByModule["GATE_IN"]);
        Assert.Equal(1, summary.ByModule["INVENTORY"]);

        var filtered = await h.Sender.Send(new ListAlertsQuery(h.ClientId, h.SiteId, Module: "TASKS", Level: "CRITICAL", ContainerNo: "CSQU3054383"));
        Assert.Single(filtered.Items);

        var csv = await h.Sender.Send(new ExportAlertsQuery(h.ClientId, h.SiteId, "csv"));
        var csvText = Encoding.UTF8.GetString(csv.Content);
        Assert.Contains("TASK_WRONG_DESTINATION", csvText);
        Assert.Contains("GATE_MANUAL_ENTRY", csvText);
        Assert.Equal("text/csv", csv.ContentType);

        var json = await h.Sender.Send(new ExportAlertsQuery(h.ClientId, h.SiteId, "json"));
        Assert.Equal("application/json", json.ContentType);
        Assert.Contains("TASK_WRONG_DESTINATION", Encoding.UTF8.GetString(json.Content));
    }

    [Fact]
    public async Task EscalationProcessor_EscalatesOverdueAlertsThroughManagementLadder()
    {
        using var h = new AlertTestHarness();

        var raised = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "TASK_OVERDUE", ContainerNo: "CSQU3054383", TaskId: "TSK-99"));
        Assert.NotNull(raised.Alert);

        // Simulate SLA breach (2 hours + 1 minute later)
        var afterFirstSla = raised.Alert!.DueAt.AddMinutes(1);
        var count1 = await h.Escalation.ProcessOverdueEscalationsAsync(afterFirstSla);
        Assert.Equal(1, count1);

        var detail1 = await h.Sender.Send(new GetAlertDetailQuery(h.ClientId, h.SiteId, raised.Alert.Id));
        Assert.Equal(1, detail1.Alert.EscalationLevel);
        Assert.Equal("Shift supervisor", detail1.Alert.EscalatedTo);

        // Simulate second SLA breach -> escalates to Operations manager
        var afterSecondSla = detail1.Alert.DueAt.AddMinutes(1);
        var count2 = await h.Escalation.ProcessOverdueEscalationsAsync(afterSecondSla);
        Assert.Equal(1, count2);

        var detail2 = await h.Sender.Send(new GetAlertDetailQuery(h.ClientId, h.SiteId, raised.Alert.Id));
        Assert.Equal(2, detail2.Alert.EscalationLevel);
        Assert.Equal("Operations manager", detail2.Alert.EscalatedTo);
        Assert.Contains(detail2.History, x => x.Action == "ESCALATED");

        // Simulate third SLA breach -> reaches top level (Senior CFS management)
        var count3 = await h.Escalation.ProcessOverdueEscalationsAsync(detail2.Alert.DueAt.AddMinutes(1));
        Assert.Equal(1, count3);
        var detail3 = await h.Sender.Send(new GetAlertDetailQuery(h.ClientId, h.SiteId, raised.Alert.Id));
        Assert.Equal("Senior CFS management", detail3.Alert.EscalatedTo);

        // Simulate fourth SLA breach -> MUST NOT spam indefinitely past Senior CFS management
        var count4 = await h.Escalation.ProcessOverdueEscalationsAsync(detail3.Alert.DueAt.AddMinutes(1));
        Assert.Equal(0, count4);
    }

    [Fact]
    public async Task EscalationProcessor_DoesNotEscalateOrSendMail_OnceAlertIsAcknowledged()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Notifications:Email:DefaultRecipients:0"] = "ops@prosperinfotech.com"
            })
            .Build();

        using var h = new AlertTestHarness(config);

        var raised = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "TASK_OVERDUE", ContainerNo: "CSQU3054383", TaskId: "TSK-101"));
        Assert.NotNull(raised.Alert);

        // 1. Not acknowledged yet -> SLA breach triggers L1 escalation and sends escalation email
        h.Notifications.Sent.Clear();
        var countOpen = await h.Escalation.ProcessOverdueEscalationsAsync(raised.Alert!.DueAt.AddMinutes(1));
        Assert.Equal(1, countOpen);
        Assert.Contains(h.Notifications.Sent, n => n.Channel == "email" && n.Subject.StartsWith("[ESCALATED L1]"));

        // 2. Operator clicks Acknowledge -> subsequent SLA breaches must NOT escalate or send escalation mail
        await h.Sender.Send(new AcknowledgeAlertCommand(h.ClientId, h.SiteId, raised.Alert.Id, h.UserId, "Operator 1"));
        h.Notifications.Sent.Clear();

        var afterAckDetail = await h.Sender.Send(new GetAlertDetailQuery(h.ClientId, h.SiteId, raised.Alert.Id));
        var countAfterAck = await h.Escalation.ProcessOverdueEscalationsAsync(afterAckDetail.Alert.DueAt.AddMinutes(1));
        Assert.Equal(0, countAfterAck);
        Assert.Empty(h.Notifications.Sent);
    }

    [Fact]
    public async Task NotifyRoles_False_SendsOnlyToRuleRecipientsAndDefaults_IgnoresLoggedInAndCurrentUser()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Notifications:Email:DefaultRecipients:0"] = "default@prosperinfotech.com"
            })
            .Build();

        using var h = new AlertTestHarness(config);

        h.RequestContextAccessor.Current = new RequestContext(
            h.UserId, "current.user", h.ClientId, h.SiteId, ["SiteAdmin"], ["alerts.manage"], "current.user@prosperinfotech.com");
        h.Admin.LoggedInUserEmails.Add("userA@prosperinfotech.com");
        h.Admin.LoggedInUserEmails.Add("userB@prosperinfotech.com");
        h.Admin.LoggedInUserEmails.Add("userC@prosperinfotech.com");
        h.Admin.RoleContactsByScope[(h.ClientId, h.SiteId, AlertModule.GATE_IN)] =
            new RoleUserContacts(["userA@prosperinfotech.com", "userC@prosperinfotech.com"], ["+919999999991"]);

        // Rule defaults to NotifyRoles = false when never saved
        var defaultRules = await h.Sender.Send(new GetAlertRulesQuery(h.ClientId, h.SiteId, Module: "GATE_IN"));
        var gateMismatch = defaultRules.Single(r => r.Code == "GATE_IN_CONTAINER_MISMATCH");
        Assert.False(gateMismatch.NotifyRoles);

        // Save explicit recipient with NotifyRoles omitted -> remains false
        await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("GATE_IN_CONTAINER_MISMATCH", null, true, null, null, null, null, ["portal", "email"], ["ops@x.com"])],
            "Site Admin", h.UserId));

        var raised = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "GATE_IN_CONTAINER_MISMATCH",
            ContainerNo: "CSQU3054383"));

        Assert.True(raised.Raised);
        var emailSends = h.Notifications.Sent.Where(n => n.Channel == "email").Select(n => n.Recipient).ToList();
        Assert.Equal(2, emailSends.Count);
        Assert.Contains("ops@x.com", emailSends);
        Assert.Contains("default@prosperinfotech.com", emailSends);
        Assert.DoesNotContain("current.user@prosperinfotech.com", emailSends);
        Assert.DoesNotContain("userA@prosperinfotech.com", emailSends);
        Assert.DoesNotContain("userB@prosperinfotech.com", emailSends);
        Assert.DoesNotContain("userC@prosperinfotech.com", emailSends);
        Assert.All(h.Notifications.Sent.Where(n => n.Channel == "email"), n =>
        {
            Assert.Contains(raised.Alert!.Id, n.Subject);
            Assert.Contains("CSQU3054383", n.Body);
            Assert.Contains("<html", n.Body);
        });
    }

    [Fact]
    public async Task NotifyRoles_True_EmailsAndSmsModuleRoleUsers_DeduplicatedCaseInsensitively()
    {
        using var h = new AlertTestHarness();

        // Simulate role contacts per module:
        // Gate In: user A (gate-events.view) + user C (FullAccess); plus duplicate of ops@x.com with different casing
        h.Admin.RoleContactsByScope[(h.ClientId, h.SiteId, AlertModule.GATE_IN)] =
            new RoleUserContacts(
                ["userA@prosperinfotech.com", "userC@prosperinfotech.com", "OPS@X.COM"],
                ["+919999999991", "+919999999993"]);
        // Tasks: user B (tasks.view) + user C (FullAccess)
        h.Admin.RoleContactsByScope[(h.ClientId, h.SiteId, AlertModule.TASKS)] =
            new RoleUserContacts(
                ["userB@prosperinfotech.com", "userC@prosperinfotech.com"],
                ["+919999999992", "+919999999993"]);

        // Enable NotifyRoles on Gate In and Tasks (also tests bulk PUT)
        var updated = await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [
                new UpdateAlertRuleItem("GATE_IN_CONTAINER_MISMATCH", null, true, null, null, null, null, ["portal", "email", "sms"], ["ops@x.com"], NotifyRoles: true),
                new UpdateAlertRuleItem("TASK_WRONG_DESTINATION", null, true, null, null, null, null, ["portal", "email", "sms"], [], NotifyRoles: true)
            ],
            "Site Admin", h.UserId));
        Assert.All(updated, r => Assert.True(r.NotifyRoles));

        // Omitting NotifyRoles on subsequent update MUST preserve true
        var preserved = await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("GATE_IN_CONTAINER_MISMATCH", null, true, null, null, null, null, null, null)],
            "Site Admin", h.UserId));
        Assert.True(preserved[0].NotifyRoles);

        var loadedRules = await h.Sender.Send(new GetAlertRulesQuery(h.ClientId, h.SiteId, IncludeFutureModules: false));
        Assert.True(loadedRules.Single(r => r.Code == "GATE_IN_CONTAINER_MISMATCH").NotifyRoles);
        Assert.True(loadedRules.Single(r => r.Code == "TASK_WRONG_DESTINATION").NotifyRoles);

        // Raise Gate In alert -> ops@x.com (once), userA, userC; NOT userB
        await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "GATE_IN_CONTAINER_MISMATCH", ContainerNo: "CSQU3054383"));
        var gateEmails = h.Notifications.Sent.Where(n => n.Channel == "email").Select(n => n.Recipient).ToList();
        Assert.Equal(3, gateEmails.Count);
        Assert.Contains(gateEmails, e => string.Equals(e, "ops@x.com", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("userA@prosperinfotech.com", gateEmails);
        Assert.Contains("userC@prosperinfotech.com", gateEmails);
        Assert.DoesNotContain("userB@prosperinfotech.com", gateEmails);

        var gateSms = h.Notifications.Sent.Where(n => n.Channel == "sms").Select(n => n.Recipient).ToList();
        Assert.Contains("+919999999991", gateSms);
        Assert.Contains("+919999999993", gateSms);
        Assert.Contains(gateSms, s => string.Equals(s, "ops@x.com", StringComparison.OrdinalIgnoreCase));

        // SignalR bell still dispatches to site
        Assert.Single(h.Realtime.Raised);

        // Raise Tasks alert -> userB and userC; NOT userA
        h.Notifications.Sent.Clear();
        await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "TASK_WRONG_DESTINATION", ContainerNo: "MSCU6639870", TaskId: "T-1"));
        var taskEmails = h.Notifications.Sent.Where(n => n.Channel == "email").Select(n => n.Recipient).ToList();
        Assert.Equal(2, taskEmails.Count);
        Assert.Contains("userB@prosperinfotech.com", taskEmails);
        Assert.Contains("userC@prosperinfotech.com", taskEmails);
        Assert.DoesNotContain("userA@prosperinfotech.com", taskEmails);

        // Disabled rule sends nothing even with NotifyRoles = true
        h.Notifications.Sent.Clear();
        await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("GATE_IN_CONTAINER_MISMATCH", null, false, null, null, null, null, null, null)],
            "Site Admin", h.UserId));
        var skipped = await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "GATE_IN_CONTAINER_MISMATCH", ContainerNo: "CSQU3054384"));
        Assert.True(skipped.SkippedDisabled);
        Assert.Empty(h.Notifications.Sent);
    }

    [Fact]
    public async Task EscalationProcessor_UsesRoleWiseRule_IgnoresLoggedInUsers()
    {
        using var h = new AlertTestHarness();

        h.Admin.LoggedInUserEmails.Add("random.loggedin@prosperinfotech.com");
        h.Admin.RoleContactsByScope[(h.ClientId, h.SiteId, AlertModule.GATE_IN)] =
            new RoleUserContacts(["userA@prosperinfotech.com"], ["+919888888881"]);

        // Switch off: only explicit Recipients emailed on escalation
        await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("GATE_IN_CONTAINER_MISMATCH", "CRITICAL", true, null, null, 5, null, ["portal", "email", "sms"], ["ops@x.com"], NotifyRoles: false)],
            "Site Admin"));

        var raised = await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "GATE_IN_CONTAINER_MISMATCH", ContainerNo: "CSQU3054383"));
        h.Notifications.Sent.Clear();

        var count1 = await h.Escalation.ProcessOverdueEscalationsAsync(raised.Alert!.DueAt.AddMinutes(1));
        Assert.Equal(1, count1);
        Assert.DoesNotContain(h.Notifications.Sent, n => n.Recipient == "random.loggedin@prosperinfotech.com");
        Assert.DoesNotContain(h.Notifications.Sent, n => n.Recipient == "userA@prosperinfotech.com");
        Assert.Contains(h.Notifications.Sent, n => n.Channel == "email" && n.Recipient == "ops@x.com");

        // Switch on: role user email + mobile added on escalation, still no random logged-in users
        await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("GATE_IN_CONTAINER_MISMATCH", null, null, null, null, null, null, null, null, NotifyRoles: true)],
            "Site Admin"));
        h.Notifications.Sent.Clear();

        var detail1 = await h.Sender.Send(new GetAlertDetailQuery(h.ClientId, h.SiteId, raised.Alert.Id));
        // Reset EscalatedTo if needed so second escalation runs
        var count2 = await h.Escalation.ProcessOverdueEscalationsAsync(detail1.Alert.DueAt.AddMinutes(1));
        if (count2 == 0)
        {
            // Alert was already CRITICAL/top escalation target; raise a second lower-level overdue alert to verify NotifyRoles: true
            var raised2 = await h.Sender.Send(new RaiseAlertCommand(h.ClientId, h.SiteId, "GATE_OCR_LOW_CONFIDENCE", ContainerNo: "CSQU3054385"));
            await h.Sender.Send(new UpdateAlertRulesCommand(
                h.ClientId, h.SiteId,
                [new UpdateAlertRuleItem("GATE_OCR_LOW_CONFIDENCE", "HIGH", true, null, null, 5, null, ["portal", "email", "sms"], ["ops@x.com"], NotifyRoles: true)],
                "Site Admin"));
            h.Notifications.Sent.Clear();
            var count3 = await h.Escalation.ProcessOverdueEscalationsAsync(raised2.Alert!.DueAt.AddMinutes(1));
            Assert.Equal(1, count3);
        }

        Assert.Contains(h.Notifications.Sent, n => n.Channel == "email" && n.Recipient == "userA@prosperinfotech.com");
        Assert.Contains(h.Notifications.Sent, n => n.Channel == "email" && n.Recipient == "ops@x.com");
        Assert.DoesNotContain(h.Notifications.Sent, n => n.Recipient == "random.loggedin@prosperinfotech.com");
    }

    [Fact]
    public async Task RuleHistory_RecordsChanges_SkipsNoOps_AndFiltersByModuleNewestFirst()
    {
        using var h = new AlertTestHarness();

        // 1st save: add recipient + turn Role-wise mail on (GATE_IN)
        await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("GATE_IN_CONTAINER_MISMATCH", null, true, null, null, null, null, null, ["ops@x.com"], NotifyRoles: true)],
            "Site Admin", h.UserId));

        // No-op save (same values, different email casing): must NOT create a history row
        await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("GATE_IN_CONTAINER_MISMATCH", null, true, null, null, null, null, null, ["OPS@X.COM"], NotifyRoles: true)],
            "Site Admin", h.UserId));

        // 2nd save: remove recipient + turn alert off (GATE_IN)
        await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("GATE_IN_CONTAINER_MISMATCH", null, false, null, null, null, null, null, [])],
            "Ops Lead", h.UserId));

        // 3rd save: different module (TASKS)
        await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("TASK_OVERDUE", null, null, null, null, null, null, null, null, NotifyRoles: true)],
            "Site Admin", h.UserId));

        var gateHistory = await h.Sender.Send(new GetAlertRuleHistoryQuery(h.ClientId, h.SiteId, Module: "GATE_IN", Page: 1, PageSize: 50));
        Assert.Equal(2, gateHistory.TotalCount);
        Assert.Equal("Ops Lead", gateHistory.Items[0].By);
        Assert.Contains("removed ops@x.com", gateHistory.Items[0].Changes);
        Assert.Contains("Alert turned off", gateHistory.Items[0].Changes);
        Assert.Equal("Site Admin", gateHistory.Items[1].By);
        Assert.Contains("added ops@x.com", gateHistory.Items[1].Changes);
        Assert.Contains("Role-wise mail turned on", gateHistory.Items[1].Changes);

        var allHistory = await h.Sender.Send(new GetAlertRuleHistoryQuery(h.ClientId, h.SiteId, Module: null, Page: 1, PageSize: 50));
        Assert.Equal(3, allHistory.TotalCount);
    }

    [Fact]
    public async Task AlertGeneration_AlwaysIncludesConfiguredDefaultRecipientEmail()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Notifications:Email:DefaultRecipients:0"] = "prosperinfotechadmin@gmail.com"
            })
            .Build();

        using var h = new AlertTestHarness(config);

        var raised = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "DWELL_OVER_30_DAYS",
            ContainerNo: "CSQU3054383",
            ActualValue: "35 days"));

        Assert.True(raised.Raised);
        Assert.Contains(h.Notifications.Sent, n => n.Channel == "email" && n.Recipient == "prosperinfotechadmin@gmail.com");
    }

    [Fact]
    public async Task AlertGeneration_SkipsExcludedRecipients_SuchAsAbhayAndPrajwal()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Notifications:Email:DefaultRecipients:0"] = "prosperinfotechadmin@gmail.com",
                ["Notifications:Email:ExcludedRecipients:0"] = "abhay@prosperinfotech.com",
                ["Notifications:Email:ExcludedRecipients:1"] = "prajwal@prosperinfotech.com"
            })
            .Build();

        using var h = new AlertTestHarness(config);
        h.Admin.RoleContactsByScope[(h.ClientId, h.SiteId, AlertModule.INVENTORY)] =
            new RoleUserContacts(
                ["abhay@prosperinfotech.com", "prajwal@prosperinfotech.com", "ops@prosperinfotech.com"],
                []);

        await h.Sender.Send(new UpdateAlertRulesCommand(
            h.ClientId, h.SiteId,
            [new UpdateAlertRuleItem("DWELL_OVER_30_DAYS", null, true, null, null, null, null, null, null, NotifyRoles: true)],
            "Site Admin"));

        var raised = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "DWELL_OVER_30_DAYS",
            ContainerNo: "CSQU3054383"));

        Assert.True(raised.Raised);
        Assert.DoesNotContain(h.Notifications.Sent, n => string.Equals(n.Recipient, "abhay@prosperinfotech.com", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(h.Notifications.Sent, n => string.Equals(n.Recipient, "prajwal@prosperinfotech.com", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(h.Notifications.Sent, n => n.Recipient == "ops@prosperinfotech.com");
        Assert.Contains(h.Notifications.Sent, n => n.Recipient == "prosperinfotechadmin@gmail.com");
    }

    [Fact]
    public void AlertEmailBody_FormatsOccurredAtAndDueAtInIst()
    {
        var alert = new Domain.Entities.AlertRecord
        {
            AlertNumber = "ALT-000123",
            Code = "DWELL_OVER_30_DAYS",
            Module = AlertModule.INVENTORY,
            Level = AlertLevel.HIGH,
            Title = "Container dwell exceeded 30 days",
            Description = "Container has been in yard over 30 days.",
            SystemAction = "SYSTEM_SECURITY_HOLD",
            ContainerNo = "TXGU7468326",
            RaisedAt = DateTimeOffset.Parse("2026-12-18T07:21:03Z"),
            OccurredAt = DateTimeOffset.Parse("2026-12-17T21:09:40Z"),
            DueAt = DateTimeOffset.Parse("2026-12-18T07:36:03Z")
        };

        var html = RaiseAlertCommandHandler.BuildAlertEmailHtml(alert);

        Assert.Contains("CFS SMARTYARD", html);
        Assert.Contains("HIGH PRIORITY", html);
        Assert.Contains("SYSTEM SECURITY HOLD", html);
        Assert.Contains("TXGU7468326", html);
        Assert.Contains("Inspect &amp; Resolve Alert", html);
        Assert.Contains("Acknowledge", html);
        Assert.Contains("View Visit / Container", html);
        Assert.Contains("Occurred At (IST)", html);
        Assert.Contains("2026-12-18 02:39:40 IST", html);
        Assert.Contains("Response SLA Due", html);
        Assert.Contains("2026-12-18 13:06:03 IST", html);
        Assert.DoesNotContain("PN 120", html);
        Assert.DoesNotContain("UTC", html);
    }

    [Fact]
    public async Task AlertsEnabledFalse_StopsAlertGenerationEvaluationEscalationAndNotificationSharing()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Alerts:Enabled"] = "false",
                ["Notifications:Email:DefaultRecipients:0"] = "prosperinfotechadmin@gmail.com"
            })
            .Build();

        using var h = new AlertTestHarness(config);

        // 1. Direct RaiseAlertCommand is suppressed and shares nothing
        var raised = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "GATE_MANUAL_ENTRY",
            ContainerNo: "PROS3434343",
            VisitId: "MAN-1797597250319",
            DeviceId: "MANUAL"));

        Assert.False(raised.Raised);
        Assert.True(raised.SkippedDisabled);
        Assert.Null(raised.Alert);
        Assert.Empty(h.Db.Alerts);
        Assert.Empty(h.Notifications.Sent);
        Assert.Empty(h.Realtime.Raised);

        // 2. Full site evaluation is skipped immediately (even when service probe fails)
        h.Gate.Health = new ServiceProbeResult("CFS.Gate", false, "down");
        var evalReport = await h.Engine.EvaluateSiteAsync(h.ClientId, h.SiteId);
        Assert.Equal(0, evalReport.AlertsRaised);
        Assert.Equal(0, evalReport.AlertsUpdated);
        Assert.Empty(evalReport.ModulesEvaluated);
        Assert.Contains(evalReport.InterfaceWarnings, w => w.Contains("Alerts:Enabled = false"));
        Assert.Empty(h.Db.Alerts);

        // 3. Existing overdue alert is NOT escalated or shared while Alerts:Enabled = false
        var seeded = new AlertRecord
        {
            AlertNumber = "ALT-000999",
            Code = "TASK_OVERDUE",
            Module = AlertModule.TASKS,
            Level = AlertLevel.MEDIUM,
            Status = AlertStatus.OPEN,
            Title = "Task overdue",
            Description = "Seeded test alert",
            ClientId = h.ClientId,
            SiteId = h.SiteId,
            DueAt = DateTimeOffset.UtcNow.AddHours(-2)
        };
        await h.Db.Alerts.AddAsync(seeded);
        await h.Db.SaveChangesAsync();

        var escalated = await h.Escalation.ProcessOverdueEscalationsAsync(DateTimeOffset.UtcNow);
        Assert.Equal(0, escalated);
        Assert.Equal(0, seeded.EscalationLevel);
        Assert.Empty(h.Notifications.Sent);
        Assert.Empty(h.Realtime.Updated);

        // 4. Transport-level NotificationSender also skips dispatch when Alerts:Enabled = false
        var sender = new NotificationSender(
            Options.Create(new NotificationOptions
            {
                Email = new SmtpNotificationOptions
                {
                    Enabled = true,
                    Host = "smtp.gmail.com",
                    FromAddress = "alerts@example.com"
                }
            }),
            new NoOpHttpClientFactory(),
            NullLogger<NotificationSender>.Instance,
            config);

        var notifyResult = await sender.SendAsync(new NotificationRequest(
            seeded.Id, seeded.AlertNumber, h.ClientId, h.SiteId,
            "email", "prosperinfotechadmin@gmail.com", "Test", "Body"));

        Assert.True(notifyResult.Succeeded);
        Assert.Equal("SKIPPED", notifyResult.Status);
    }

    [Fact]
    public async Task AlertsEnabledTrue_GeneratesAndSharesAlertsNormally()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Alerts:Enabled"] = "true",
                ["Notifications:Email:DefaultRecipients:0"] = "prosperinfotechadmin@gmail.com"
            })
            .Build();

        using var h = new AlertTestHarness(config);

        var raised = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "GATE_MANUAL_ENTRY",
            ContainerNo: "PROS3434343",
            VisitId: "MAN-1797597250319",
            DeviceId: "MANUAL"));

        Assert.True(raised.Raised);
        Assert.False(raised.SkippedDisabled);
        Assert.NotNull(raised.Alert);
        Assert.Single(h.Realtime.Raised);
        Assert.Contains(h.Notifications.Sent, n => n.Channel == "email" && n.Recipient == "prosperinfotechadmin@gmail.com");
    }

    [Fact]
    public async Task ListAlerts_WithOperatorAliasesFromMe_MatchesUserIdOrOperatorNameAndFiltersStatus()
    {
        using var h = new AlertTestHarness();

        await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "OPERATOR_WRONG_CONTAINER",
            ContainerNo: "CONT0000001",
            TaskId: "TSK-1",
            OperatorId: h.UserId.ToString("D")));

        await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "OPERATOR_MOVE_REQUEST",
            ContainerNo: "CONT0000002",
            OperatorId: "rajesh@cfs.local"));

        await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "OPERATOR_WRONG_EQUIPMENT",
            ContainerNo: "CONT0000003",
            OperatorId: "other-operator"));

        var res = await h.Sender.Send(new ListAlertsQuery(
            h.ClientId,
            h.SiteId,
            Module: "operator",
            Status: "open",
            OperatorId: "me",
            OperatorAliases: [h.UserId.ToString("D"), "rajesh@cfs.local", "Rajesh Kumar"]));

        Assert.Equal(2, res.TotalCount);
        Assert.All(res.Items, item => Assert.Equal("OPEN", item.Status));
        Assert.Contains(res.Items, x => x.ContainerNo == "CONT0000001");
        Assert.Contains(res.Items, x => x.ContainerNo == "CONT0000002");
        Assert.DoesNotContain(res.Items, x => x.ContainerNo == "CONT0000003");
    }

    private sealed class NoOpHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
