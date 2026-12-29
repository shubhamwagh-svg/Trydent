using CFS.Alerts.Api.Endpoints.Alerts;
using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts.Commands;
using CFS.Alerts.Application.Common;
using CFS.Alerts.Domain.Catalog;
using CFS.Alerts.Domain.Enums;
using CFS.Alerts.Test.TestHelpers;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CFS.Alerts.Test;

public sealed class HighRiskInternalEmailTests
{
    [Fact]
    public void AlertCatalog_ContainsHighRiskContainerActivityCode()
    {
        Assert.True(AlertCatalog.TryGet("HIGH_RISK_CONTAINER_ACTIVITY", out var def));
        Assert.NotNull(def);
        Assert.Equal(AlertModule.INVENTORY, def!.Module);
        Assert.Equal(AlertLevel.HIGH, def.DefaultLevel);
        Assert.Equal("NOTIFY_RECIPIENTS", def.SystemAction);
    }

    [Fact]
    public async Task RaiseAlertCommand_AcceptsHighRiskContainerActivity()
    {
        using var h = new AlertTestHarness();

        var result = await h.Sender.Send(new RaiseAlertCommand(
            h.ClientId,
            h.SiteId,
            "HIGH_RISK_CONTAINER_ACTIVITY",
            Title: "High Risk Container GATE_IN: MSCU1234567",
            Description: "High risk container gated in.",
            LevelOverride: AlertLevel.HIGH,
            ContainerNo: "MSCU1234567",
            SourceService: "CFS.Gate"));

        Assert.True(result.Raised);
        Assert.NotNull(result.Alert);
        Assert.Equal("HIGH_RISK_CONTAINER_ACTIVITY", result.Alert!.Code);
        Assert.Equal("HIGH", result.Alert.Level);
        Assert.Equal("MSCU1234567", result.Alert.ContainerNo);
    }

    [Fact]
    public async Task SendInternalEmailsEndpoint_DeduplicatesRecipientsAndReportsMixedOutcomes()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var sender = new MixedOutcomeNotificationSender("fail@cfs.test");
        var ctxAccessor = new FakeRequestContextAccessor
        {
            Current = new RequestContext(userId, "gate-op", clientId, siteId, ["SystemAdmin"], ["alerts.manage"])
        };

        var endpoint = Factory.Create<SendInternalEmailsEndpoint>(ctx =>
        {
            ctx.Response.Body = new MemoryStream();
        }, sender, ctxAccessor);

        await endpoint.HandleAsync(new SendInternalEmailsRequest
        {
            AlertNumber = "ALT-00999",
            Subject = "[HIGH RISK CONTAINER] MSCU1234567 - GATE_IN",
            Body = "<p>Test Alert</p>",
            Recipients = ["ops@cfs.test", "fail@cfs.test", "OPS@cfs.test", "  "]
        }, CancellationToken.None);

        Assert.Equal(2, sender.Calls.Count);
        Assert.Equal(200, endpoint.HttpContext.Response.StatusCode);

        endpoint.HttpContext.Response.Body.Position = 0;
        var payload = await System.Text.Json.JsonSerializer.DeserializeAsync<SendInternalEmailsResponse>(
            endpoint.HttpContext.Response.Body,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(payload);
        Assert.Equal(2, payload!.Recipients.Count);
        Assert.Contains(payload.Recipients, r => r.Email == "ops@cfs.test" && r.Status == "SENT" && r.SentAt != null && r.ErrorMessage == null);
        Assert.Contains(payload.Recipients, r => r.Email == "fail@cfs.test" && r.Status == "FAILED" && r.SentAt == null && r.ErrorMessage == "SMTP 550");
    }

    private sealed class MixedOutcomeNotificationSender(string failingEmail) : INotificationSender
    {
        public List<NotificationRequest> Calls { get; } = [];

        public Task<NotificationResult> SendAsync(NotificationRequest request, CancellationToken ct = default)
        {
            Calls.Add(request);
            if (string.Equals(request.Recipient, failingEmail, StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new NotificationResult(false, "FAILED", "SMTP 550"));
            }

            return Task.FromResult(new NotificationResult(true, "SENT"));
        }
    }
}
