using System.Text.Json;
using CFS.Gate.Api.Endpoints.Devices;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Devices.Command;
using CFS.Gate.Application.Devices.Dto;
using CFS.Gate.Application.Devices.Query;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.Gate.Test.Features.Devices;

public sealed class RecordDeviceEventTests
{
    [Fact]
    public void RequestDeserialization_SupportsExactExternalDeviceJsonPayload()
    {
        const string json = """
        {
          "event_id": "11111111-2222-3333-4444-555555555555",
          "device_id": "EDGE-GATE-01",
          "location": "GATE_IN",
          "total_cameras": 3,
          "cameras_on": 3,
          "cameras_off": 0,
          "cameras": [
            {
              "camera_id": "gate-in-1",
              "camera_name": "Gate IN 1 (Front/Top)",
              "camera_ip": "192.168.1.204",
              "status": "ON",
              "enabled": true,
              "last_successful_check": "2026-12-15T06:43:00Z",
              "last_status_change_at": "2026-12-15T06:43:00Z",
              "last_heartbeat_at": "2026-12-15T06:43:00Z"
            }
          ],
          "timestamp": "2026-12-15T06:43:00Z"
        }
        """;

        var req = JsonSerializer.Deserialize<RecordDeviceEventRequest>(json)!;
        Assert.Equal("11111111-2222-3333-4444-555555555555", req.EventId);
        Assert.Equal("EDGE-GATE-01", req.DeviceId);
        Assert.Equal("GATE_IN", req.Location);
        Assert.Equal(3, req.TotalCameras);
        Assert.Equal(3, req.CamerasOn);
        Assert.Equal(0, req.CamerasOff);
        Assert.Single(req.Cameras);
        Assert.Equal("gate-in-1", req.Cameras[0].CameraId);
        Assert.Equal("ON", req.Cameras[0].Status);
        Assert.True(req.Cameras[0].Enabled);
        Assert.Equal(DateTimeOffset.Parse("2026-12-15T06:43:00Z"), req.Cameras[0].LastHeartbeatAt);
        Assert.Equal(DateTimeOffset.Parse("2026-12-15T06:43:00Z"), req.Timestamp);
    }

    [Fact]
    public void Validator_ValidatesPayloadRules()
    {
        var validator = new RecordDeviceEventValidator();
        var camera = new DeviceCameraInput(
            "gate-out-1",
            "Gate OUT 1 (Front/Top)",
            "192.168.1.207",
            "OFF",
            true,
            DateTimeOffset.UtcNow.AddSeconds(-30),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        var valid = new RecordDeviceEventCommand(
            Guid.NewGuid().ToString("D"),
            "EDGE-GATE-01",
            "GATE_OUT",
            3,
            2,
            1,
            [camera],
            DateTimeOffset.UtcNow);

        Assert.True(validator.Validate(valid).IsValid);

        var invalidCamStatus = valid with { Cameras = [camera with { Status = "UNKNOWN" }] };
        Assert.False(validator.Validate(invalidCamStatus).IsValid);

        var emptyCameras = valid with { Cameras = [] };
        Assert.False(validator.Validate(emptyCameras).IsValid);
    }

    [Fact]
    public async Task Handler_PersistsDeviceRecord_AndEnforcesIdempotencyOnDuplicateEventId()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var eventId = Guid.NewGuid().ToString("D");

        var repo = new FakeDeviceEventRepo();
        var devices = new FakeGateDeviceRepo([GateDevice.Create(clientId, siteId, "EDGE-GATE-01", "Edge Gate 01", DateTimeOffset.UtcNow)]);
        var uow = new FakeUnitOfWork();
        var ctxAccessor = new FakeContextAccessor([new RequestContext(userId, clientId, siteId)]);

        var handler = new RecordDeviceEventHandler(repo, devices, uow, ctxAccessor);

        var command = new RecordDeviceEventCommand(
            eventId,
            "EDGE-GATE-01",
            "GATE_OUT",
            3,
            2,
            1,
            [
                new DeviceCameraInput("gate-out-1", "Gate OUT 1 (Front/Top)", "192.168.1.207", "OFF", true, DateTimeOffset.Parse("2026-12-15T06:42:30Z"), DateTimeOffset.Parse("2026-12-15T06:43:10Z"), DateTimeOffset.Parse("2026-12-15T06:43:10Z")),
                new DeviceCameraInput("gate-out-2", "Gate OUT 2 (Left)", "192.168.1.208", "ON", true, DateTimeOffset.Parse("2026-12-15T06:43:10Z"), DateTimeOffset.Parse("2026-12-15T06:40:00Z"), DateTimeOffset.Parse("2026-12-15T06:43:10Z"))
            ],
            DateTimeOffset.Parse("2026-12-15T06:43:10Z"));

        var first = await handler.Handle(command, CancellationToken.None);
        Assert.Equal(1, uow.SaveCalls);
        Assert.Single(repo.Records);
        Assert.Equal(eventId, first.EventId);
        Assert.Equal("GATE_OUT", first.Location);
        Assert.Equal(2, first.Cameras.Count);

        // Retry with same event_id -> idempotent return without saving a second row
        var second = await handler.Handle(command, CancellationToken.None);
        Assert.Equal(1, uow.SaveCalls);
        Assert.Single(repo.Records);
        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public async Task Handler_SkipsPersistenceWhenStatusIsUnchanged_AndStoresWhenCameraStatusOrLocationChanges()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var repo = new FakeDeviceEventRepo();
        var devices = new FakeGateDeviceRepo([GateDevice.Create(clientId, siteId, "EDGE-GATE-01", "Edge Gate 01", DateTimeOffset.UtcNow)]);
        var uow = new FakeUnitOfWork();
        var ctxAccessor = new FakeContextAccessor([new RequestContext(userId, clientId, siteId)]);
        var handler = new RecordDeviceEventHandler(repo, devices, uow, ctxAccessor);

        var t0 = DateTimeOffset.Parse("2026-12-17T10:00:00Z");
        var initial = new RecordDeviceEventCommand(
            Guid.NewGuid().ToString("D"),
            "EDGE-GATE-01",
            "GATE_IN",
            2,
            2,
            0,
            [
                new DeviceCameraInput("cam-1", "Gate IN 1", "192.168.1.204", "ON", true, t0, t0, t0),
                new DeviceCameraInput("cam-2", "Gate IN 2", "192.168.1.205", "ON", true, t0, t0, t0)
            ],
            t0);

        var stored1 = await handler.Handle(initial, CancellationToken.None);
        Assert.Equal(1, uow.SaveCalls);
        Assert.Single(repo.Records);

        // 10 seconds later: new event_id + new heartbeat timestamps, same camera status -> DO NOT store
        var t1 = t0.AddSeconds(10);
        var heartbeatUnchanged = new RecordDeviceEventCommand(
            Guid.NewGuid().ToString("D"),
            "EDGE-GATE-01",
            "GATE_IN",
            2,
            2,
            0,
            [
                new DeviceCameraInput("cam-2", "Gate IN 2", "192.168.1.205", "ON", true, t1, t0, t1),
                new DeviceCameraInput("cam-1", "Gate IN 1", "192.168.1.204", "ON", true, t1, t0, t1)
            ],
            t1);

        var returnedUnchanged = await handler.Handle(heartbeatUnchanged, CancellationToken.None);
        Assert.Equal(1, uow.SaveCalls);
        Assert.Single(repo.Records);
        Assert.Equal(stored1.Id, returnedUnchanged.Id);

        // Different location on same device -> tracks separately and stores
        var otherLocation = heartbeatUnchanged with
        {
            EventId = Guid.NewGuid().ToString("D"),
            Location = "GATE_OUT"
        };
        var storedOtherLocation = await handler.Handle(otherLocation, CancellationToken.None);
        Assert.Equal(2, uow.SaveCalls);
        Assert.Equal(2, repo.Records.Count);
        Assert.NotEqual(stored1.Id, storedOtherLocation.Id);

        // 20 seconds later at GATE_IN: cam-2 turns OFF -> status changed -> MUST store new row
        var t2 = t0.AddSeconds(20);
        var statusChanged = new RecordDeviceEventCommand(
            Guid.NewGuid().ToString("D"),
            "EDGE-GATE-01",
            "GATE_IN",
            2,
            1,
            1,
            [
                new DeviceCameraInput("cam-1", "Gate IN 1", "192.168.1.204", "ON", true, t2, t0, t2),
                new DeviceCameraInput("cam-2", "Gate IN 2", "192.168.1.205", "OFF", true, t1, t2, t2)
            ],
            t2);

        var stored2 = await handler.Handle(statusChanged, CancellationToken.None);
        Assert.Equal(3, uow.SaveCalls);
        Assert.Equal(3, repo.Records.Count);
        Assert.NotEqual(stored1.Id, stored2.Id);
        Assert.Equal(1, stored2.CamerasOff);

        // 30 seconds later at GATE_IN: still 1 ON / 1 OFF -> DO NOT store again
        var t3 = t0.AddSeconds(30);
        var stillOffHeartbeat = statusChanged with
        {
            EventId = Guid.NewGuid().ToString("D"),
            Timestamp = t3,
            Cameras =
            [
                new DeviceCameraInput("cam-1", "Gate IN 1", "192.168.1.204", "ON", true, t3, t0, t3),
                new DeviceCameraInput("cam-2", "Gate IN 2", "192.168.1.205", "OFF", true, t1, t2, t3)
            ]
        };

        var returnedStillOff = await handler.Handle(stillOffHeartbeat, CancellationToken.None);
        Assert.Equal(3, uow.SaveCalls);
        Assert.Equal(3, repo.Records.Count);
        Assert.Equal(stored2.Id, returnedStillOff.Id);
    }

    [Fact]
    public async Task Handler_RejectsInactiveRegisteredDevice()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var device = GateDevice.Create(clientId, siteId, "EDGE-GATE-01", "Edge Gate 01", DateTimeOffset.UtcNow);
        device.Update("Edge Gate 01", false, DateTimeOffset.UtcNow);

        var handler = new RecordDeviceEventHandler(
            new FakeDeviceEventRepo(),
            new FakeGateDeviceRepo([device]),
            new FakeUnitOfWork(),
            new FakeContextAccessor([new RequestContext(Guid.NewGuid(), clientId, siteId)]));

        var command = new RecordDeviceEventCommand(
            Guid.NewGuid().ToString("D"),
            "EDGE-GATE-01",
            "GATE_IN",
            1,
            1,
            0,
            [new DeviceCameraInput("gate-in-1", "Gate IN 1", "192.168.1.204", "ON", true, null, null, null)],
            DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<ForbiddenException>(() => handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public void GateDbContext_MapsDeviceEventRecordToDeviceTableWithoutTopLevelCameraColumns()
    {
        var options = new DbContextOptionsBuilder<GateDbContext>()
            .UseNpgsql("Host=localhost;Database=cfs_gate;Username=postgres;Password=postgres")
            .Options;

        using var db = new GateDbContext(options);
        var entityType = db.Model.FindEntityType(typeof(DeviceEventRecord));

        Assert.NotNull(entityType);
        Assert.Equal("device", entityType!.GetTableName());
        Assert.Equal("jsonb", entityType.FindProperty(nameof(DeviceEventRecord.CamerasJson))!.GetColumnType());
        Assert.Equal("event_id", entityType.FindProperty(nameof(DeviceEventRecord.EventId))!.GetColumnName());
        Assert.Null(entityType.FindProperty("CameraId"));
        Assert.Null(entityType.FindProperty("CameraName"));
        Assert.Null(entityType.FindProperty("CameraIp"));
        Assert.Null(entityType.FindProperty("Status"));
        Assert.Null(entityType.FindProperty("Event"));
    }

    [Fact]
    public async Task GetDeviceEventsHandler_ReturnsLatestPerDeviceAndLocationOnlyWithoutPagination()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var repo = new FakeDeviceEventRepo();

        var olderGateIn = DeviceEventRecord.Create(
            clientId,
            siteId,
            "11111111-1111-1111-1111-111111111111",
            "EDGE-GATE-01",
            "GATE_IN",
            3,
            3,
            0,
            """[{"camera_id":"gate-in-1","camera_name":"Gate IN 1","camera_ip":"192.168.1.204","status":"ON","enabled":true}]""",
            DateTimeOffset.Parse("2026-12-15T06:43:00Z"),
            DateTimeOffset.Parse("2026-12-15T06:43:01Z"));

        var gateOut = DeviceEventRecord.Create(
            clientId,
            siteId,
            "22222222-2222-2222-2222-222222222222",
            "EDGE-GATE-01",
            "GATE_OUT",
            3,
            2,
            1,
            """[{"camera_id":"gate-out-1","camera_name":"Gate OUT 1","camera_ip":"192.168.1.207","status":"OFF","enabled":true}]""",
            DateTimeOffset.Parse("2026-12-15T06:43:10Z"),
            DateTimeOffset.Parse("2026-12-15T06:43:11Z"));

        repo.Add(olderGateIn);
        repo.Add(gateOut);

        var handler = new GetDeviceEventsHandler(
            repo,
            new FakeContextAccessor([new RequestContext(Guid.NewGuid(), clientId, siteId)]));

        var res = await handler.Handle(new GetDeviceEventsQuery(Location: "GATE_OUT"), CancellationToken.None);

        var onlyOut = Assert.Single(res);
        Assert.Equal("22222222-2222-2222-2222-222222222222", onlyOut.EventId);
        Assert.Equal("GATE_OUT", onlyOut.Location);
        Assert.Single(onlyOut.Cameras);
        Assert.Equal("gate-out-1", onlyOut.Cameras[0].CameraId);

        // Before a newer GATE_IN status arrives, GATE_IN continues returning 11111111-...
        var allResBeforeUpdate = await handler.Handle(new GetDeviceEventsQuery(), CancellationToken.None);
        Assert.Equal(2, allResBeforeUpdate.Count);
        Assert.Equal("22222222-2222-2222-2222-222222222222", allResBeforeUpdate[0].EventId);
        Assert.Equal("11111111-1111-1111-1111-111111111111", allResBeforeUpdate[1].EventId);

        // Once newer GATE_IN arrives, only the latest GATE_IN record is returned (not the old one)
        var newerGateIn = DeviceEventRecord.Create(
            clientId,
            siteId,
            "33333333-3333-3333-3333-333333333333",
            "EDGE-GATE-01",
            "GATE_IN",
            3,
            2,
            1,
            """[{"camera_id":"gate-in-1","camera_name":"Gate IN 1","camera_ip":"192.168.1.204","status":"OFF","enabled":true}]""",
            DateTimeOffset.Parse("2026-12-15T06:44:00Z"),
            DateTimeOffset.Parse("2026-12-15T06:44:01Z"));
        repo.Add(newerGateIn);

        var allResAfterUpdate = await handler.Handle(new GetDeviceEventsQuery(), CancellationToken.None);
        Assert.Equal(2, allResAfterUpdate.Count);
        Assert.Equal("33333333-3333-3333-3333-333333333333", allResAfterUpdate[0].EventId);
        Assert.Equal("22222222-2222-2222-2222-222222222222", allResAfterUpdate[1].EventId);
        Assert.DoesNotContain(allResAfterUpdate, x => x.EventId == "11111111-1111-1111-1111-111111111111");
    }

    private sealed class FakeDeviceEventRepo : IDeviceEventRepository
    {
        public List<DeviceEventRecord> Records { get; } = [];

        public Task<DeviceEventRecord?> GetByEventIdAsync(Guid clientId, Guid siteId, string eventId, CancellationToken cancellationToken) =>
            Task.FromResult(Records.FirstOrDefault(r => r.ClientId == clientId && r.SiteId == siteId && r.EventId == eventId));

        public Task<DeviceEventRecord?> GetLatestForDeviceLocationAsync(
            Guid clientId,
            Guid siteId,
            string deviceId,
            string location,
            CancellationToken cancellationToken) =>
            Task.FromResult(Records
                .Where(r => r.ClientId == clientId
                            && r.SiteId == siteId
                            && r.DeviceId == deviceId
                            && r.Location == location)
                .OrderByDescending(r => r.Timestamp)
                .ThenByDescending(r => r.ReceivedAt)
                .FirstOrDefault());

        public Task<IReadOnlyList<DeviceEventRecord>> GetLatestAsync(
            Guid clientId,
            Guid siteId,
            DeviceEventSearchCriteria criteria,
            CancellationToken cancellationToken)
        {
            var latest = Records
                .Where(r => r.ClientId == clientId && r.SiteId == siteId)
                .Where(r => string.IsNullOrWhiteSpace(criteria.DeviceId) || r.DeviceId == criteria.DeviceId.Trim())
                .Where(r => string.IsNullOrWhiteSpace(criteria.Location) || r.Location == criteria.Location.Trim().ToUpperInvariant())
                .Where(r => string.IsNullOrWhiteSpace(criteria.EventId) || r.EventId == criteria.EventId.Trim())
                .Where(r => !criteria.From.HasValue || r.Timestamp >= criteria.From.Value.ToUniversalTime())
                .Where(r => !criteria.To.HasValue || r.Timestamp <= criteria.To.Value.ToUniversalTime())
                .GroupBy(r => new { r.DeviceId, r.Location })
                .Select(g => g
                    .OrderByDescending(x => x.Timestamp)
                    .ThenByDescending(x => x.ReceivedAt)
                    .ThenByDescending(x => x.Id)
                    .First())
                .OrderByDescending(r => r.Timestamp)
                .ThenByDescending(r => r.ReceivedAt)
                .ToList();

            return Task.FromResult<IReadOnlyList<DeviceEventRecord>>(latest);
        }

        public void Add(DeviceEventRecord record) => Records.Add(record);
    }

    private sealed class FakeGateDeviceRepo(IReadOnlyList<GateDevice> devices) : IGateDeviceRepository
    {
        public Task<GateDevice?> GetAsync(Guid clientId, Guid siteId, string deviceId, CancellationToken cancellationToken) =>
            Task.FromResult(devices.FirstOrDefault(d => d.ClientId == clientId && d.SiteId == siteId && d.DeviceId == deviceId));

        public Task<IReadOnlyList<GateDevice>> FindByDeviceIdAsync(Guid clientId, IReadOnlyCollection<Guid> siteIds, string deviceId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<GateDevice>>(devices.Where(d => d.ClientId == clientId && siteIds.Contains(d.SiteId) && d.DeviceId == deviceId).ToList());

        public Task<IReadOnlyList<GateDevice>> ListAsync(Guid clientId, Guid siteId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<GateDevice>>(devices.Where(d => d.ClientId == clientId && d.SiteId == siteId).ToList());

        public void Add(GateDevice device) { }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveCalls { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCalls++;
            return Task.FromResult(1);
        }
        public void ClearTracking() { }
    }

    private sealed class FakeContextAccessor(IReadOnlyList<RequestContext> contexts) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext(string permission) => contexts[0];
        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) => contexts;
    }
}
