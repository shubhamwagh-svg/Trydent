using System.Net;
using System.Net.Http;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Gate;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class HighRiskActivityTriggerTests
{
    private static readonly Guid ClientId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SiteId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Fact]
    public async Task TaskService_PublishesTaskCreatedAndTaskCompleted_WithForwardedAuthHeader()
    {
        var db = new TaskBulkAndYardMapApiTests.FakeYardOpsDbContext();
        db.SpotsList.Add(new ParkingSpot
        {
            Id = Guid.NewGuid(),
            ClientId = ClientId,
            SiteId = SiteId,
            Bay = "B",
            StackNumber = 11,
            RowCode = "A",
            Name = "B-11-A",
            MaxTier = 4,
            IsActive = true
        });
        var hrSpy = new RecordingHighRiskClient();
        var ctx = new FakeContextAccessor("Bearer yardops-jwt-123");
        var svc = new TaskService(db, gateHighRiskClient: hrSpy, requestContext: ctx);

        var (created, _) = await svc.CreateTaskAsync(
            ClientId,
            SiteId,
            "yard.planner",
            TaskType.PICKUP,
            TaskPriority.HIGH,
            YardTaskStatus.UNASSIGNED,
            "MSCU1234567",
            "B-11-A-G",
            aiScore: null,
            overrideSlot: null,
            overrideReason: null,
            equipmentId: "RS-01",
            operatorId: null,
            due: null,
            notes: null,
            source: "GATE",
            ct: CancellationToken.None,
            containerSize: "20FT");

        var createdEvent = Assert.Single(hrSpy.Events);
        Assert.Equal("TASK_CREATED", createdEvent.EventType);
        Assert.Equal("MSCU1234567", createdEvent.ContainerNo);
        Assert.Equal("B-11-A-G", createdEvent.Location);
        Assert.Equal("Bearer yardops-jwt-123", createdEvent.AuthorizationHeader);

        await svc.CompleteTaskAsync(
            ClientId,
            SiteId,
            created.Id,
            "stacker.op",
            stepNo: null,
            CancellationToken.None);

        Assert.Equal(2, hrSpy.Events.Count);
        Assert.Equal("TASK_COMPLETED", hrSpy.Events[1].EventType);
        Assert.Equal("MSCU1234567", hrSpy.Events[1].ContainerNo);
    }

    [Fact]
    public async Task GateHighRiskClient_NeverThrows_WhenGateEndpointFailsOrTimesOut()
    {
        var options = Options.Create(new GateOptions
        {
            Enabled = true,
            BaseUrl = "http://localhost:65500",
            TimeoutSeconds = 1
        });

        using var failingHttp = new HttpClient(new FailingHttpMessageHandler());
        var client = new GateHighRiskClient(options, NullLogger<GateHighRiskClient>.Instance, failingHttp);

        // Must be completely non-blocking even when HttpClient throws
        await client.NotifyActivitySafeAsync(
            new HighRiskActivityPublishRequest(
                ClientId,
                SiteId,
                "MSCU1234567",
                "YARD_MOVE",
                "Drop at B-10-A-1",
                "RS-01",
                DateTimeOffset.UtcNow,
                "B-10-A-1",
                "Bearer token"),
            CancellationToken.None);

        // Must skip UNKNOWN container numbers cleanly
        await client.NotifyActivitySafeAsync(
            new HighRiskActivityPublishRequest(
                ClientId,
                SiteId,
                "UNKNOWN",
                "YARD_MOVE",
                "Drop at B-10-A-1",
                "RS-01"),
            CancellationToken.None);
    }

    private sealed class RecordingHighRiskClient : IGateHighRiskClient
    {
        public List<HighRiskActivityPublishRequest> Events { get; } = [];

        public Task NotifyActivitySafeAsync(HighRiskActivityPublishRequest request, CancellationToken ct = default)
        {
            Events.Add(request);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeContextAccessor(string? authHeader) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext() => new(Guid.NewGuid(), ClientId, SiteId, "yard.planner");
        public string? GetAuthorizationHeader() => authHeader;
    }

    private sealed class FailingHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("Connection refused");
    }
}
