using System.Linq.Expressions;
using System.Text.Json;
using CFS.YardOps.Api.Endpoints.Equipment;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.Equipment.DTOs;
using CFS.YardOps.Application.Equipment.Services;
using CFS.YardOps.Application.Tasks.DTOs;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Query;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class EquipmentSensorHealthTests
{
    private static readonly Guid ClientId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SiteA = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid SiteB = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task EquipmentMaster_IsScopedPerSite_AllowsSameEquipmentIdAcrossSites_RejectsWithinSameSite()
    {
        var db = new FakeEquipmentDbContext();
        var taskService = new TaskService(db);

        var createdA = await taskService.CreateEquipmentAsync(
            ClientId,
            SiteA,
            new EquipmentDto("RS-01", "Reach Stacker", "Kalmar DRG450", "Active", "SN-A1", null, EdgeDeviceId: "EDGE-01"),
            "admin",
            CancellationToken.None);

        var createdB = await taskService.CreateEquipmentAsync(
            ClientId,
            SiteB,
            new EquipmentDto("RS-01", "Reach Stacker", "Sany SRSC45", "Active", "SN-B1", null, EdgeDeviceId: "EDGE-01"),
            "admin",
            CancellationToken.None);

        Assert.Equal("RS-01", createdA.EquipmentId);
        Assert.Equal("RS-01", createdB.EquipmentId);
        Assert.Equal(2, db.EquipmentList.Count);

        await Assert.ThrowsAsync<ConflictException>(() =>
            taskService.CreateEquipmentAsync(
                ClientId,
                SiteA,
                new EquipmentDto("rs-01", "Reach Stacker", "Duplicate", "Active", null, null),
                "admin",
                CancellationToken.None));

        await Assert.ThrowsAsync<ConflictException>(() =>
            taskService.CreateEquipmentAsync(
                ClientId,
                SiteA,
                new EquipmentDto("RS-02", "Reach Stacker", "Kalmar", "Active", null, null, EdgeDeviceId: "EDGE-01"),
                "admin",
                CancellationToken.None));

        var listA = await taskService.GetEquipmentAsync(ClientId, SiteA, 1, 25, null, null, CancellationToken.None);
        var itemA = Assert.Single(listA.Items);
        Assert.Equal("Kalmar DRG450", itemA.MakeModel);

        var listB = await taskService.GetEquipmentAsync(ClientId, SiteB, 1, 25, null, null, CancellationToken.None);
        var itemB = Assert.Single(listB.Items);
        Assert.Equal("Sany SRSC45", itemB.MakeModel);
    }

    [Fact]
    public async Task RecordDeviceEvent_IsIdempotent_UpdatesHeartbeatWithoutDuplicateHistory_AndDetectsTransitions()
    {
        var db = new FakeEquipmentDbContext();
        var notifier = new RecordingNotifier();
        var taskService = new TaskService(db);
        var sensorService = new EquipmentSensorService(db, notifier);

        await taskService.CreateEquipmentAsync(
            ClientId,
            SiteA,
            new EquipmentDto("RS-01", "Reach Stacker", "Sany Reach Stacker", "Active", "SN-1", null, EdgeDeviceId: "EDGE-STACKER-01", HeartbeatTimeoutSeconds: 90),
            "admin",
            CancellationToken.None);

        await sensorService.UpsertSensorsAsync(
            ClientId,
            SiteA,
            "RS-01",
            new UpsertEquipmentSensorsRequest
            {
                Sensors =
                [
                    new EquipmentSensorInput { SensorId = "INCL-01", SensorType = "INCLINATION", SensorName = "Inclination Sensor", Enabled = true, IsCritical = true },
                    new EquipmentSensorInput { SensorId = "EDGE-01", SensorType = "EDGE_BOX", SensorName = "Edge Box", IpOrAddress = "10.10.0.15", Enabled = true, IsCritical = true },
                    new EquipmentSensorInput { SensorId = "CAM-BULLET-01", SensorType = "BULLET_CAMERA", SensorName = "Bullet Camera", Enabled = true },
                    new EquipmentSensorInput { SensorId = "RTK-01", SensorType = "RTK_GPS", SensorName = "RTK GPS", Enabled = true, IsCritical = true }
                ]
            },
            "admin",
            CancellationToken.None);

        var t1 = DateTimeOffset.UtcNow.AddSeconds(-20);
        // Report using EdgeDeviceId without EquipmentId
        var ev1 = await sensorService.RecordDeviceEventAsync(
            ClientId,
            SiteA,
            new RecordEquipmentDeviceEventCommand(
                "evt-100",
                EquipmentId: null,
                DeviceId: "EDGE-STACKER-01",
                TotalSensors: 4,
                SensorsOn: 4,
                SensorsOff: 0,
                Sensors:
                [
                    new() { SensorId = "INCL-01", Status = "ONLINE", Enabled = true },
                    new() { SensorId = "EDGE-01", Status = "ONLINE", Enabled = true },
                    new() { SensorId = "CAM-BULLET-01", Status = "ONLINE", Enabled = true },
                    new() { SensorId = "RTK-01", Status = "ONLINE", Enabled = true }
                ],
                Timestamp: t1),
            CancellationToken.None);

        Assert.Equal("RS-01", ev1.EquipmentId);
        Assert.Equal("ONLINE", ev1.ConnectivityStatus);
        Assert.Single(db.EquipmentSensorEventsList);
        Assert.Single(notifier.Notifications);

        // Retry with same EventId -> idempotent return
        var ev1Retry = await sensorService.RecordDeviceEventAsync(
            ClientId,
            SiteA,
            new RecordEquipmentDeviceEventCommand("evt-100", "RS-01", "EDGE-STACKER-01", 4, 4, 0, [], t1),
            CancellationToken.None);
        Assert.Equal(ev1.Id, ev1Retry.Id);
        Assert.Single(db.EquipmentSensorEventsList);

        // Identical heartbeat with new EventId -> updates LastHeartbeatAt but does NOT insert duplicate transition event
        var t2 = DateTimeOffset.UtcNow.AddSeconds(-10);
        await sensorService.RecordDeviceEventAsync(
            ClientId,
            SiteA,
            new RecordEquipmentDeviceEventCommand(
                "evt-101",
                "RS-01",
                "EDGE-STACKER-01",
                TotalSensors: 4,
                SensorsOn: 4,
                SensorsOff: 0,
                Sensors:
                [
                    new() { SensorId = "INCL-01", Status = "ONLINE", Enabled = true },
                    new() { SensorId = "EDGE-01", Status = "ONLINE", Enabled = true },
                    new() { SensorId = "CAM-BULLET-01", Status = "ONLINE", Enabled = true },
                    new() { SensorId = "RTK-01", Status = "ONLINE", Enabled = true }
                ],
                Timestamp: t2),
            CancellationToken.None);

        Assert.Single(db.EquipmentSensorEventsList);
        Assert.Single(notifier.Notifications);
        Assert.Equal(t2, db.EquipmentDevicesList[0].LastHeartbeatAt);

        // Partial fault: Bullet Camera goes OFFLINE -> DEGRADED transition logged + SignalR fired
        var t3 = DateTimeOffset.UtcNow.AddSeconds(-2);
        var ev3 = await sensorService.RecordDeviceEventAsync(
            ClientId,
            SiteA,
            new RecordEquipmentDeviceEventCommand(
                "evt-102",
                "RS-01",
                "EDGE-STACKER-01",
                TotalSensors: null,
                SensorsOn: null,
                SensorsOff: null,
                Sensors:
                [
                    new() { SensorId = "CAM-BULLET-01", Status = "OFFLINE", Enabled = true, StatusReason = "RTSP timeout" }
                ],
                Timestamp: t3),
            CancellationToken.None);

        Assert.Equal("DEGRADED", ev3.ConnectivityStatus);
        Assert.Equal(3, ev3.SensorsOn);
        Assert.Equal(1, ev3.SensorsOff);
        Assert.Equal(2, db.EquipmentSensorEventsList.Count);
        Assert.Equal(2, notifier.Notifications.Count);
        Assert.Equal("DEGRADED", notifier.Notifications[1].ConnectivityStatus);

        // Grouped UI read reflects live summary and per-sensor detail
        var uiResponse = await sensorService.GetLatestDeviceEventsAsync(
            ClientId,
            SiteA,
            new EquipmentDeviceEventsQuery(),
            CancellationToken.None);

        Assert.Equal(1, uiResponse.Summary.TotalEquipment);
        Assert.Equal(1, uiResponse.Summary.DegradedCount);
        var uiItem = Assert.Single(uiResponse.Items);
        Assert.Equal("DEGRADED", uiItem.ConnectivityStatus);
        Assert.Equal(4, uiItem.Sensors.Count);
        Assert.Contains(uiItem.Sensors, s => s.SensorId == "CAM-BULLET-01" && s.EffectiveStatus == "OFFLINE" && s.StatusReason == "RTSP timeout");
    }

    [Fact]
    public async Task StalenessMonitor_MarksTimedOutEquipmentOffline_AndNotifiesClients()
    {
        var db = new FakeEquipmentDbContext();
        var notifier = new RecordingNotifier();
        var sensorService = new EquipmentSensorService(db, notifier);

        var staleTime = DateTimeOffset.UtcNow.AddMinutes(-5);
        var eq = new YardEquipment
        {
            ClientId = ClientId,
            SiteId = SiteA,
            EquipmentId = "RS-02",
            Type = "Reach Stacker",
            MakeModel = "Konecranes",
            Status = "Active"
        };
        db.EquipmentList.Add(eq);
        var dev = new YardEquipmentDevice
        {
            ClientId = ClientId,
            SiteId = SiteA,
            EquipmentPk = eq.Id,
            EquipmentId = "RS-02",
            EdgeDeviceId = "EDGE-STACKER-02",
            ConnectivityStatus = "ONLINE",
            LastHeartbeatAt = staleTime,
            HeartbeatTimeoutSeconds = 60,
            IsActive = true
        };
        db.EquipmentDevicesList.Add(dev);
        db.EquipmentSensorsList.Add(new YardEquipmentSensor
        {
            ClientId = ClientId,
            SiteId = SiteA,
            EquipmentPk = eq.Id,
            EquipmentId = "RS-02",
            SensorId = "RTK-01",
            SensorType = "RTK_GPS",
            SensorName = "RTK GPS",
            Enabled = true,
            Status = "ONLINE",
            LastHeartbeatAt = staleTime
        });

        // Read path immediately sees stale equipment as OFFLINE
        var beforeSweep = await sensorService.GetLatestDeviceEventsAsync(ClientId, SiteA, new(), CancellationToken.None);
        Assert.Equal("OFFLINE", Assert.Single(beforeSweep.Items).ConnectivityStatus);

        // Background sweeper transitions DB state and broadcasts notification
        var transitioned = await sensorService.MarkStaleEquipmentOfflineAsync(CancellationToken.None);
        Assert.Equal(1, transitioned);
        Assert.Equal("OFFLINE", dev.ConnectivityStatus);
        Assert.Equal("OFFLINE", db.EquipmentSensorsList[0].Status);
        Assert.Single(db.EquipmentSensorEventsList);
        var note = Assert.Single(notifier.Notifications);
        Assert.Equal("HEARTBEAT_TIMEOUT", note.Trigger);
        Assert.Equal("OFFLINE", note.ConnectivityStatus);
    }

    [Fact]
    public void RecordEquipmentDeviceEventEndpointRequest_DeserializesSnakeCaseGateStylePayload()
    {
        const string json = """
        {
          "event_id": "edge-evt-99",
          "device_id": "EDGE-STACKER-01",
          "equipment_id": "RS-01",
          "total_sensors": 2,
          "sensors_on": 2,
          "sensors_off": 0,
          "timestamp": "2026-12-24T06:00:00Z",
          "sensors": [
            {
              "sensor_id": "RTK-01",
              "sensor_type": "RTK_GPS",
              "sensor_name": "RTK GPS",
              "sensor_ip": "192.168.10.20",
              "status": "ONLINE",
              "enabled": true,
              "last_successful_check": "2026-12-24T06:00:00Z",
              "last_heartbeat_at": "2026-12-24T06:00:00Z"
            }
          ]
        }
        """;

        var req = JsonSerializer.Deserialize<RecordEquipmentDeviceEventEndpointRequest>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        Assert.NotNull(req);
        Assert.Equal("edge-evt-99", req.EventId);
        Assert.Equal("EDGE-STACKER-01", req.DeviceId);
        Assert.Equal("RS-01", req.EquipmentId);
        Assert.Equal(2, req.TotalSensors);
        Assert.Equal(2, req.SensorsOn);
        Assert.Equal(0, req.SensorsOff);
        var sensor = Assert.Single(req.Sensors);
        Assert.Equal("RTK-01", sensor.SensorId);
        Assert.Equal("RTK_GPS", sensor.SensorType);
        Assert.Equal("RTK GPS", sensor.SensorName);
        Assert.Equal("192.168.10.20", sensor.IpOrAddress);
    }

    private sealed class RecordingNotifier : ITaskEventNotifier
    {
        public List<EquipmentHealthNotificationDto> Notifications { get; } = [];

        public Task NotifyTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task NotifyEquipmentHealthChangedAsync(EquipmentHealthNotificationDto notification, CancellationToken ct = default)
        {
            Notifications.Add(notification);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeEquipmentDbContext : IYardOpsDbContext
    {
        public List<YardEquipment> EquipmentList { get; } = [];
        public List<YardEquipmentDevice> EquipmentDevicesList { get; } = [];
        public List<YardEquipmentSensor> EquipmentSensorsList { get; } = [];
        public List<YardEquipmentSensorEvent> EquipmentSensorEventsList { get; } = [];
        public List<TaskAuditLog> AuditLogsList { get; } = [];
        public List<YardTask> TasksList { get; } = [];

        public FakeEquipmentDbContext()
        {
            Equipment = new TestAsyncDbSet<YardEquipment>(EquipmentList);
            EquipmentDevices = new TestAsyncDbSet<YardEquipmentDevice>(EquipmentDevicesList);
            EquipmentSensors = new TestAsyncDbSet<YardEquipmentSensor>(EquipmentSensorsList);
            EquipmentSensorEvents = new TestAsyncDbSet<YardEquipmentSensorEvent>(EquipmentSensorEventsList);
            AuditLogs = new TestAsyncDbSet<TaskAuditLog>(AuditLogsList);
            Tasks = new TestAsyncDbSet<YardTask>(TasksList);
        }

        public DbSet<YardEquipment> Equipment { get; }
        public DbSet<YardEquipmentDevice> EquipmentDevices { get; }
        public DbSet<YardEquipmentSensor> EquipmentSensors { get; }
        public DbSet<YardEquipmentSensorEvent> EquipmentSensorEvents { get; }
        public DbSet<TaskAuditLog> AuditLogs { get; }
        public DbSet<YardTask> Tasks { get; }

        public DbSet<ParkingSpot> ParkingSpots => throw new NotImplementedException();
        public DbSet<ContainerPlacement> ContainerPlacements => throw new NotImplementedException();
        public DbSet<PlacementCell> PlacementCells => throw new NotImplementedException();
        public DbSet<YardEvent> YardEvents => throw new NotImplementedException();
        public DbSet<YardEventImage> YardEventImages => throw new NotImplementedException();
        public DbSet<OutboxMessage> OutboxMessages => throw new NotImplementedException();
        public DbSet<YardTaskStep> TaskSteps => throw new NotImplementedException();
        public DbSet<YardTaskValidation> TaskValidations => throw new NotImplementedException();
        public DbSet<YardOperator> Operators => throw new NotImplementedException();
        public DbSet<TaskApproval> Approvals => throw new NotImplementedException();
        public DbSet<RehandleSettings> RehandleSettings => throw new NotImplementedException();
        public DbSet<YardTaskBulkUpload> TaskBulkUploads => throw new NotImplementedException();
        public DbSet<ContainerHoldRecord> ContainerHolds => throw new NotImplementedException();
        public DbSet<TaskRule> TaskRules => throw new NotImplementedException();
        public DbSet<UserTaskDisplaySettings> UserDisplaySettings => throw new NotImplementedException();
        public DbSet<UserDisplaySettings> DisplaySettings => throw new NotImplementedException();
        public DbSet<Geofence> Geofences => throw new NotImplementedException();
        public DbSet<ZoneCategory> ZoneCategories => throw new NotImplementedException();
        public DbSet<Zone> Zones => throw new NotImplementedException();
        public DbSet<OperatorShift> OperatorShifts => throw new NotImplementedException();
        public DbSet<OperatorShiftBreak> OperatorShiftBreaks => throw new NotImplementedException();
        public DbSet<TaskIdempotencyRecord> TaskIdempotencyRecords => throw new NotImplementedException();

        public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(1);
    }

    private sealed class TestAsyncDbSet<TEntity>(List<TEntity> data) : DbSet<TEntity>, IQueryable<TEntity>, IAsyncEnumerable<TEntity>
        where TEntity : class
    {
        private readonly IQueryable<TEntity> _queryable = data.AsQueryable();
        public override Microsoft.EntityFrameworkCore.Metadata.IEntityType EntityType => throw new NotImplementedException();
        public Type ElementType => typeof(TEntity);
        public Expression Expression => _queryable.Expression;
        public IQueryProvider Provider => new TestAsyncQueryProvider<TEntity>(_queryable.Provider);
        public IEnumerator<TEntity> GetEnumerator() => data.GetEnumerator();
        public IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<TEntity>(data.GetEnumerator());

        public override EntityEntry<TEntity> Add(TEntity entity)
        {
            data.Add(entity);
            return null!;
        }

        public override ValueTask<EntityEntry<TEntity>> AddAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            data.Add(entity);
            return ValueTask.FromResult<EntityEntry<TEntity>>(null!);
        }

        public override EntityEntry<TEntity> Remove(TEntity entity)
        {
            data.Remove(entity);
            return null!;
        }
    }

    private sealed class TestAsyncQueryProvider<TEntity>(IQueryProvider inner) : IAsyncQueryProvider
    {
        public IQueryable CreateQuery(Expression expression) => new TestAsyncEnumerable<TEntity>(expression);
        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new TestAsyncEnumerable<TElement>(expression);
        public object? Execute(Expression expression) => inner.Execute(expression);
        public TResult Execute<TResult>(Expression expression) => inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            var resultType = typeof(TResult).GetGenericArguments()[0];
            var executeMethod = typeof(IQueryProvider).GetMethods()
                .First(m => m.Name == nameof(IQueryProvider.Execute) && m.IsGenericMethod)
                .MakeGenericMethod(resultType);
            var executionResult = executeMethod.Invoke(inner, [expression]);
            return (TResult)typeof(Task).GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(resultType)
                .Invoke(null, [executionResult])!;
        }
    }

    private sealed class TestAsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
    {
        public TestAsyncEnumerable(IEnumerable<T> enumerable) : base(enumerable) { }
        public TestAsyncEnumerable(Expression expression) : base(expression) { }
        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());
        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);
    }

    private sealed class TestAsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;
        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
        public ValueTask DisposeAsync()
        {
            inner.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
