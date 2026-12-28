using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Alerts.Queries;
using CFS.Alerts.Test.TestHelpers;
using Xunit;

namespace CFS.Alerts.Test;

public sealed class AlertSummaryAndCodeCountTests
{
    [Fact]
    public async Task SummaryAndCodeCounts_AggregateByModuleCodeAndStatus()
    {
        using var h = new AlertTestHarness();

        var r1 = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "GATE_IN_CONTAINER_MISMATCH", ContainerNo: "MSCU1111111"));
        var r2 = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "GATE_IN_CONTAINER_MISMATCH", ContainerNo: "MSCU2222222"));
        var r3 = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId, h.SiteId, "TASK_WRONG_DESTINATION", ContainerNo: "MSCU3333333"));

        Assert.True(r1.Raised);
        Assert.True(r2.Raised);
        Assert.True(r3.Raised);

        await h.Sender.Send(new ResolveAlertCommand(
            h.ClientId, h.SiteId, r2.Alert!.Id,
            "Corrected container number", null, null, null, h.UserId, "gate.lead"));

        var allSummary = await h.Sender.Send(new GetAlertSummaryQuery(h.ClientId, h.SiteId));
        Assert.Equal(2, allSummary.TotalOpen);
        Assert.Equal(1, allSummary.TotalResolved);
        Assert.Equal(1, allSummary.CriticalOpen);

        var gateInSummary = await h.Sender.Send(new GetAlertSummaryQuery(h.ClientId, h.SiteId, Module: "GATE_IN"));
        Assert.Equal(1, gateInSummary.TotalOpen);
        Assert.Equal(1, gateInSummary.TotalResolved);
        Assert.Equal(0, gateInSummary.CriticalOpen);
        Assert.Equal(2, gateInSummary.ByModule.GetValueOrDefault("GATE_IN"));

        var codeCounts = await h.Sender.Send(new GetAlertCodeCountsQuery(h.ClientId, h.SiteId));
        var gateMismatch = Assert.Single(codeCounts, x => x.Code == "GATE_IN_CONTAINER_MISMATCH");
        Assert.Equal(2, gateMismatch.Total);
        Assert.Equal(1, gateMismatch.Open);
        Assert.Equal(1, gateMismatch.Resolved);

        var wrongDest = Assert.Single(codeCounts, x => x.Code == "TASK_WRONG_DESTINATION");
        Assert.Equal(1, wrongDest.Total);
        Assert.Equal(1, wrongDest.Open);
        Assert.Equal(0, wrongDest.Resolved);
    }
}
