using System.Linq.Expressions;
using System.Net;
using System.Text;
using System.Text.Json;
using CFS.YardOps.Api.Endpoints.Tasks;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Domain.Enums;
using CFS.YardOps.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class ParkingAiAutoSuggestTests
{
    private readonly Guid _clientId = Guid.NewGuid();
    private readonly Guid _siteId = Guid.NewGuid();

    [Fact]
    public async Task ParkingAiClient_WhenGateMetadataOmitted_SendsSafeDefaultsAndParsesCandidates()
    {
        string? capturedBody = null;
        string? capturedServiceKey = null;
        string? capturedClientId = null;
        string? capturedSiteId = null;
        string? capturedUrl = null;

        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedUrl = req.RequestUri?.ToString();
            capturedServiceKey = req.Headers.TryGetValues("X-Service-Key", out var sk) ? sk.FirstOrDefault() : null;
            capturedClientId = req.Headers.TryGetValues("X-Client-Id", out var c) ? c.FirstOrDefault() : null;
            capturedSiteId = req.Headers.TryGetValues("X-Site-Id", out var s) ? s.FirstOrDefault() : null;
            capturedBody = req.Content is not null ? await req.Content.ReadAsStringAsync(ct) : null;

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                {
                  "status": "SUCCESS",
                  "ai_rationale": "Selected optimal 40FT bay",
                  "recommended_slot": {
                    "parking_location": "B-2-F-G",
                    "ai_score": 94.5,
                    "matched_rule_id": "RL-1",
                    "matched_rule_name": "Import Heavy",
                    "explanation": "Closest feasible spot"
                  },
                  "candidates": [
                    {
                      "parking_location": "B-2-F-G",
                      "ai_score": 94.5,
                      "matched_rule_id": "RL-1",
                      "matched_rule_name": "Import Heavy"
                    },
                    {
                      "parking_location": "B-4-F-G",
                      "ai_score": 89.2
                    }
                  ]
                }
                """, Encoding.UTF8, "application/json")
            };
        });

        var options = Options.Create(new ParkingAiOptions
        {
            Enabled = true,
            BaseUrl = "http://cfs-parking-ai.cfs.svc.cluster.local/",
            ServiceKey = "secret-key-123",
            TimeoutMs = 3000,
            DefaultCargoType = "DRY",
            DefaultHoldType = "NONE",
            DefaultWeight40FtKg = 24000
        });

        var client = new ParkingAiClient(options, NullLogger<ParkingAiClient>.Instance, new HttpClient(handler));

        var result = await client.RecommendGateInLocationAsync(
            new ParkingAiRecommendRequest(
                _clientId,
                _siteId,
                " mscu1234567 ",
                SizeFeet: 40),
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("SUCCESS", result.Status);
        Assert.Equal("http://cfs-parking-ai.cfs.svc.cluster.local/api/v2/planning/locations/recommend", capturedUrl);
        Assert.Equal("secret-key-123", capturedServiceKey);
        Assert.Equal(_clientId.ToString(), capturedClientId);
        Assert.Equal(_siteId.ToString(), capturedSiteId);

        using var doc = JsonDocument.Parse(capturedBody!);
        var root = doc.RootElement;
        Assert.Equal("MSCU1234567", root.GetProperty("container_number").GetString());
        Assert.Equal(40, root.GetProperty("size").GetInt32());
        Assert.Equal("DRY", root.GetProperty("cargo_type").GetString());
        Assert.Equal("NONE", root.GetProperty("hold_type").GetString());
        Assert.Equal(24000, root.GetProperty("weight_kg").GetDouble());
        Assert.False(root.GetProperty("is_reefer").GetBoolean());

        Assert.Equal(2, result.Candidates.Count);
        Assert.Equal("B-2-F-G", result.Candidates[0].ParkingLocation);
        Assert.Equal(94.5, result.Candidates[0].AiScore);
        Assert.Equal("Import Heavy", result.Candidates[0].MatchedRuleName);
        Assert.Equal("B-4-F-G", result.Candidates[1].ParkingLocation);
    }

    [Fact]
    public async Task ParkingAiClient_WhenHttpFailsOrThrows_ReturnsNullWithoutThrowing()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
            {
                Content = new StringContent("""{"detail":"weight_kg is required"}""", Encoding.UTF8, "application/json")
            }));

        var options = Options.Create(new ParkingAiOptions
        {
            Enabled = true,
            BaseUrl = "http://cfs-parking-ai.cfs.svc.cluster.local",
            TimeoutMs = 1500
        });

        var client = new ParkingAiClient(options, NullLogger<ParkingAiClient>.Instance, new HttpClient(handler));

        var result = await client.RecommendGateInLocationAsync(
            new ParkingAiRecommendRequest(_clientId, _siteId, "MSCU1234567", 20),
            CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task ParkingAiClient_RecommendGateInLocation_ForwardsTopK25Without20Cap()
    {
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"status":"SUCCESS","candidates":[{"rank":1,"ai_score":95.0,"parking_location":"B-2-F-G"}]}""",
                    Encoding.UTF8,
                    "application/json")
            };
        });

        var options = Options.Create(new ParkingAiOptions
        {
            Enabled = true,
            BaseUrl = "http://cfs-parking-ai.cfs.svc.cluster.local",
            TimeoutMs = 4500
        });

        var client = new ParkingAiClient(options, NullLogger<ParkingAiClient>.Instance, new HttpClient(handler));

        var result = await client.RecommendGateInLocationAsync(
            new ParkingAiRecommendRequest(_clientId, _siteId, "MSCU1234567", 40, TopK: 25),
            CancellationToken.None);

        Assert.NotNull(result);
        using var doc = JsonDocument.Parse(capturedBody!);
        Assert.Equal(25, doc.RootElement.GetProperty("top_k").GetInt32());
        Assert.False(doc.RootElement.TryGetProperty("exclude_locations", out _));
    }

    [Fact]
    public async Task ParkingAiClient_RecommendGateInLocation_SerializesExcludeLocationsWhenProvided()
    {
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"status":"SUCCESS","candidates":[{"rank":1,"ai_score":95.0,"parking_location":"B-6-F-G"}]}""",
                    Encoding.UTF8,
                    "application/json")
            };
        });

        var options = Options.Create(new ParkingAiOptions
        {
            Enabled = true,
            BaseUrl = "http://cfs-parking-ai.cfs.svc.cluster.local",
            TimeoutMs = 4500
        });

        var client = new ParkingAiClient(options, NullLogger<ParkingAiClient>.Instance, new HttpClient(handler));

        var result = await client.RecommendGateInLocationAsync(
            new ParkingAiRecommendRequest(
                _clientId,
                _siteId,
                "MSCU1234567",
                40,
                TopK: 25,
                ExcludeLocations: ["D-4-J-G", "D-8-G-G"]),
            CancellationToken.None);

        Assert.NotNull(result);
        using var doc = JsonDocument.Parse(capturedBody!);
        var excluded = doc.RootElement.GetProperty("exclude_locations").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Equal(["D-4-J-G", "D-8-G-G"], excluded);
    }

    [Fact]
    public void CreateTaskRequest_SupportsOptionalAutoSuggestDestination()
    {
        var defaultReq = JsonSerializer.Deserialize<CreateTaskRequest>(
            """{"containerNo":"MSCU1234567"}""",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(defaultReq);
        Assert.False(defaultReq.AutoSuggestDestination);

        var autoReq = JsonSerializer.Deserialize<CreateTaskRequest>(
            """{"containerNo":"MSCU1234567","autoSuggestDestination":true,"cargoStatus":"EMPTY","weightKg":15000}""",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(autoReq);
        Assert.True(autoReq.AutoSuggestDestination);
        Assert.Equal("EMPTY", autoReq.CargoStatus);
        Assert.Equal(15000, autoReq.WeightKg);
    }

    [Fact]
    public async Task CreateTaskAsync_WithAutoSuggestDestination_PopulatesAiSlotAndSkipsConflictingOpenTasks()
    {
        var db = new FakeYardOpsDbContext();
        db.SpotsList.AddRange(
        [
            new ParkingSpot { Id = Guid.NewGuid(), ClientId = _clientId, SiteId = _siteId, Bay = "B", StackNumber = 1, RowCode = "F", Name = "B-1-F", MaxTier = 4, IsActive = true },
            new ParkingSpot { Id = Guid.NewGuid(), ClientId = _clientId, SiteId = _siteId, Bay = "B", StackNumber = 3, RowCode = "F", Name = "B-3-F", MaxTier = 4, IsActive = true },
            new ParkingSpot { Id = Guid.NewGuid(), ClientId = _clientId, SiteId = _siteId, Bay = "B", StackNumber = 5, RowCode = "F", Name = "B-5-F", MaxTier = 4, IsActive = true },
            new ParkingSpot { Id = Guid.NewGuid(), ClientId = _clientId, SiteId = _siteId, Bay = "B", StackNumber = 7, RowCode = "F", Name = "B-7-F", MaxTier = 4, IsActive = true }
        ]);
        // Existing active task already occupies B-1-F-G (which physically conflicts with 40FT stack B-2-F-G)
        db.TasksList.Add(new YardTask
        {
            Id = "TSK-000100",
            ClientId = _clientId,
            SiteId = _siteId,
            Type = TaskType.DROP,
            Priority = TaskPriority.MEDIUM,
            Status = YardTaskStatus.UNASSIGNED,
            ContainerNo = "OTHER123456",
            Source = "GATE",
            Destination = "B-1-F-G",
            Sla = SlaState.ON_TRACK,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = "tester",
            UpdatedAt = DateTimeOffset.UtcNow
        });

        var aiClient = new StubParkingAiClient(new ParkingAiRecommendResult(
            "SUCCESS",
            [
                new ParkingAiCandidateResult("B-2-F-G", 95.0, "RL-1", "Import Bay"),
                new ParkingAiCandidateResult("B-6-F-G", 91.4, "RL-1", "Import Bay")
            ],
            "Picked B-2-F-G first"));

        var service = new TaskService(db, parkingAiClient: aiClient);

        var (mainTask, _) = await service.CreateTaskAsync(
            _clientId,
            _siteId,
            "gate-user",
            TaskType.DROP,
            TaskPriority.MEDIUM,
            YardTaskStatus.UNASSIGNED,
            "MSCU1234567",
            destination: null,
            aiScore: null,
            overrideSlot: null,
            overrideReason: null,
            equipmentId: null,
            operatorId: null,
            due: null,
            notes: null,
            source: "GATE",
            CancellationToken.None,
            containerSize: "40FT",
            cycle: "IMPORT",
            containerType: "DRY",
            autoSuggestDestination: true,
            cargoStatus: "LOADED");

        Assert.Equal("B-6-F-G", mainTask.Destination);
        Assert.Equal(91.4, mainTask.AiScore);
        Assert.Single(aiClient.Requests);
        Assert.Equal(40, aiClient.Requests[0].SizeFeet);
        Assert.Equal("DRY", aiClient.Requests[0].CargoType);
        Assert.Equal("NONE", aiClient.Requests[0].HoldType);
        Assert.NotNull(aiClient.Requests[0].ExcludeLocations);
        Assert.Contains("B-1-F-G", aiClient.Requests[0].ExcludeLocations!);

        var createdEntity = Assert.Single(db.TasksList, t => t.Id == mainTask.Id);
        Assert.Contains(createdEntity.Steps, s => s.No == 2 && s.Label == "Move to destination B-6-F-G");
        Assert.Contains(db.AuditLogsList, a => a.TaskId == mainTask.Id && a.Details.Contains("AI auto-suggested", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CreateTaskAsync_WhenAutoSuggestDisabled_DoesNotCallParkingAiAndKeepsEmptyDestination()
    {
        var db = new FakeYardOpsDbContext();
        var aiClient = new StubParkingAiClient(new ParkingAiRecommendResult(
            "SUCCESS",
            [new ParkingAiCandidateResult("B-1-F-G", 95.0)]));

        var service = new TaskService(db, parkingAiClient: aiClient);

        var (mainTask, _) = await service.CreateTaskAsync(
            _clientId,
            _siteId,
            "manual-user",
            TaskType.DROP,
            TaskPriority.MEDIUM,
            YardTaskStatus.UNASSIGNED,
            "MSCU1234567",
            destination: null,
            aiScore: null,
            overrideSlot: null,
            overrideReason: null,
            equipmentId: null,
            operatorId: null,
            due: null,
            notes: null,
            source: "GATE",
            CancellationToken.None,
            containerSize: "20FT");

        Assert.Equal(string.Empty, mainTask.Destination);
        Assert.Empty(aiClient.Requests);
    }

    [Fact]
    public async Task CreateTaskAsync_WhenParkingAiReturnsNull_GracefullyCreatesTaskWithEmptyDestination()
    {
        var db = new FakeYardOpsDbContext();
        var aiClient = new StubParkingAiClient(result: null);

        var service = new TaskService(db, parkingAiClient: aiClient);

        var (mainTask, _) = await service.CreateTaskAsync(
            _clientId,
            _siteId,
            "gate-user",
            TaskType.DROP,
            TaskPriority.MEDIUM,
            YardTaskStatus.UNASSIGNED,
            "MSCU1234567",
            destination: null,
            aiScore: null,
            overrideSlot: null,
            overrideReason: null,
            equipmentId: null,
            operatorId: null,
            due: null,
            notes: null,
            source: "GATE",
            CancellationToken.None,
            containerSize: "20FT",
            autoSuggestDestination: true);

        Assert.Equal(string.Empty, mainTask.Destination);
        Assert.Null(mainTask.AiScore);
        Assert.Single(aiClient.Requests);
    }

    [Theory]
    [InlineData("REEFER", null, null, null, null, "REEFER")]
    [InlineData("RF", null, null, null, null, "REEFER")]
    [InlineData("DRY", "HAZMAT", null, null, null, "HAZMAT")]
    [InlineData("DRY", null, "EMPTY", null, null, "EMPTY")]
    [InlineData("DRY", null, "LOADED", "IMPORT", null, "DRY")]
    public void ResolveParkingAiCargoType_MapsKnownVariantsAndDefaultsToDry(
        string? containerType,
        string? specialHandling,
        string? cargoStatus,
        string? cycle,
        string? notes,
        string expected)
    {
        var actual = TaskService.ResolveParkingAiCargoType(containerType, specialHandling, cargoStatus, cycle, notes);
        Assert.Equal(expected, actual);
    }

    private sealed class StubParkingAiClient(ParkingAiRecommendResult? result) : IParkingAiClient
    {
        public List<ParkingAiRecommendRequest> Requests { get; } = [];

        public Task<ParkingAiRecommendResult?> RecommendGateInLocationAsync(ParkingAiRecommendRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(result);
        }
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => handler(request, cancellationToken);
    }

    private sealed class FakeYardOpsDbContext : IYardOpsDbContext
    {
        public List<ParkingSpot> SpotsList { get; } = [];
        public List<ContainerPlacement> PlacementsList { get; } = [];
        public List<PlacementCell> CellsList { get; } = [];
        public List<YardTask> TasksList { get; } = [];
        public List<YardTaskStep> TaskStepsList { get; } = [];
        public List<YardTaskValidation> TaskValidationsList { get; } = [];
        public List<YardEquipment> EquipmentList { get; } = [];
        public List<YardOperator> OperatorsList { get; } = [];
        public List<RehandleSettings> SettingsList { get; } = [];
        public List<TaskAuditLog> AuditLogsList { get; } = [];
        public List<YardTaskBulkUpload> BulkUploadsList { get; } = [];
        public List<ContainerHoldRecord> HoldsList { get; } = [];
        public List<YardEvent> EventsList { get; } = [];

        public FakeYardOpsDbContext()
        {
            ParkingSpots = new TestAsyncDbSet<ParkingSpot>(SpotsList);
            ContainerPlacements = new TestAsyncDbSet<ContainerPlacement>(PlacementsList);
            PlacementCells = new TestAsyncDbSet<PlacementCell>(CellsList);
            YardEvents = new TestAsyncDbSet<YardEvent>(EventsList);
            YardEventImages = new TestAsyncDbSet<YardEventImage>([]);
            OutboxMessages = new TestAsyncDbSet<OutboxMessage>([]);
            Tasks = new TestAsyncDbSet<YardTask>(TasksList);
            TaskSteps = new TestAsyncDbSet<YardTaskStep>(TaskStepsList);
            TaskValidations = new TestAsyncDbSet<YardTaskValidation>(TaskValidationsList);
            Equipment = new TestAsyncDbSet<YardEquipment>(EquipmentList);
            EquipmentDevices = new TestAsyncDbSet<YardEquipmentDevice>([]);
            EquipmentSensors = new TestAsyncDbSet<YardEquipmentSensor>([]);
            EquipmentSensorEvents = new TestAsyncDbSet<YardEquipmentSensorEvent>([]);
            Operators = new TestAsyncDbSet<YardOperator>(OperatorsList);
            Approvals = new TestAsyncDbSet<TaskApproval>([]);
            RehandleSettings = new TestAsyncDbSet<RehandleSettings>(SettingsList);
            AuditLogs = new TestAsyncDbSet<TaskAuditLog>(AuditLogsList);
            TaskBulkUploads = new TestAsyncDbSet<YardTaskBulkUpload>(BulkUploadsList);
            ContainerHolds = new TestAsyncDbSet<ContainerHoldRecord>(HoldsList);
            TaskRules = new TestAsyncDbSet<TaskRule>([]);
            UserDisplaySettings = new TestAsyncDbSet<UserTaskDisplaySettings>([]);
            DisplaySettings = new TestAsyncDbSet<UserDisplaySettings>([]);
            Geofences = new TestAsyncDbSet<Geofence>([]);
            ZoneCategories = new TestAsyncDbSet<ZoneCategory>([]);
            Zones = new TestAsyncDbSet<Zone>([]);
            OperatorShifts = new TestAsyncDbSet<OperatorShift>([]);
            OperatorShiftBreaks = new TestAsyncDbSet<OperatorShiftBreak>([]);
            TaskIdempotencyRecords = new TestAsyncDbSet<TaskIdempotencyRecord>([]);
        }

        public DbSet<ParkingSpot> ParkingSpots { get; }
        public DbSet<ContainerPlacement> ContainerPlacements { get; }
        public DbSet<PlacementCell> PlacementCells { get; }
        public DbSet<YardEvent> YardEvents { get; }
        public DbSet<YardEventImage> YardEventImages { get; }
        public DbSet<OutboxMessage> OutboxMessages { get; }
        public DbSet<YardTask> Tasks { get; }
        public DbSet<YardTaskStep> TaskSteps { get; }
        public DbSet<YardTaskValidation> TaskValidations { get; }
        public DbSet<YardEquipment> Equipment { get; }
        public DbSet<YardEquipmentDevice> EquipmentDevices { get; }
        public DbSet<YardEquipmentSensor> EquipmentSensors { get; }
        public DbSet<YardEquipmentSensorEvent> EquipmentSensorEvents { get; }
        public DbSet<YardOperator> Operators { get; }
        public DbSet<TaskApproval> Approvals { get; }
        public DbSet<RehandleSettings> RehandleSettings { get; }
        public DbSet<TaskAuditLog> AuditLogs { get; }
        public DbSet<YardTaskBulkUpload> TaskBulkUploads { get; }
        public DbSet<ContainerHoldRecord> ContainerHolds { get; }
        public DbSet<TaskRule> TaskRules { get; }
        public DbSet<UserTaskDisplaySettings> UserDisplaySettings { get; }
        public DbSet<UserDisplaySettings> DisplaySettings { get; }
        public DbSet<Geofence> Geofences { get; }
        public DbSet<ZoneCategory> ZoneCategories { get; }
        public DbSet<Zone> Zones { get; }
        public DbSet<OperatorShift> OperatorShifts { get; }
        public DbSet<OperatorShiftBreak> OperatorShiftBreaks { get; }
        public DbSet<TaskIdempotencyRecord> TaskIdempotencyRecords { get; }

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
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => data.GetEnumerator();
        public override IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<TEntity>(data.GetEnumerator());

        public override ValueTask<EntityEntry<TEntity>> AddAsync(TEntity entity, CancellationToken cancellationToken = default)
        {
            data.Add(entity);
            return ValueTask.FromResult<EntityEntry<TEntity>>(null!);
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
