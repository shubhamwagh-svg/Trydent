using System.Linq.Expressions;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CFS.YardOps.Api.Endpoints.DisplaySettings;
using CFS.YardOps.Api.Endpoints.Tasks;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.DisplaySettings;
using CFS.YardOps.Domain.Entities;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class DisplaySettingsTests
{
    [Theory]
    [InlineData("yard-map", "yard-map")]
    [InlineData("tasks", "tasks")]
    [InlineData("operator", "operator")]
    [InlineData("YARD-MAP", "yard-map")]
    public void NormalizeOrThrow_AcceptsValidModules(string input, string expected)
    {
        Assert.Equal(expected, DisplaySettingsModules.NormalizeOrThrow(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("gate")]
    [InlineData("inventory")]
    [InlineData("yard_map")]
    public void NormalizeOrThrow_RejectsUnknownModuleWithBadRequest(string input)
    {
        Assert.Throws<BadRequestException>(() => DisplaySettingsModules.NormalizeOrThrow(input));
    }

    [Fact]
    public void TryGetAuthenticatedUserId_RequiresAuthenticatedPrincipal_AndExtractsSubOrNameIdentifier()
    {
        var anon = new ClaimsPrincipal(new ClaimsIdentity());
        Assert.Null(DisplaySettingsHttpHelper.TryGetAuthenticatedUserId(anon));

        var userId = Guid.NewGuid();
        var withSub = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId.ToString())], "Bearer"));
        Assert.Equal(userId.ToString("D"), DisplaySettingsHttpHelper.TryGetAuthenticatedUserId(withSub));

        var withNameId = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "Bearer"));
        Assert.Equal(userId.ToString("D"), DisplaySettingsHttpHelper.TryGetAuthenticatedUserId(withNameId));
    }

    [Fact]
    public async Task ReadJsonObjectBodyAndParsePayload_RejectsInvalidJsonAndMissingSettings()
    {
        var invalidCtx = new DefaultHttpContext();
        invalidCtx.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{not-valid-json"));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            DisplaySettingsHttpHelper.ReadJsonObjectBodyAsync(invalidCtx.Request, CancellationToken.None));

        var arrayCtx = new DefaultHttpContext();
        arrayCtx.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("[\"occupied\"]"));
        await Assert.ThrowsAsync<BadRequestException>(() =>
            DisplaySettingsHttpHelper.ReadJsonObjectBodyAsync(arrayCtx.Request, CancellationToken.None));

        using var missingSettingsDoc = JsonDocument.Parse("{\"savedAt\":\"2026-12-09T10:15:00.000Z\"}");
        Assert.Throws<BadRequestException>(() =>
            DisplaySettingsHttpHelper.ParseModulePutPayload(missingSettingsDoc.RootElement));

        using var badDateDoc = JsonDocument.Parse("{\"settings\":[\"occupied\"],\"savedAt\":\"not-a-date\"}");
        Assert.Throws<BadRequestException>(() =>
            DisplaySettingsHttpHelper.ParseModulePutPayload(badDateDoc.RootElement));

        // Ensure seekable body already read to end is rewound before parsing
        var rewoundCtx = new DefaultHttpContext();
        var payloadBytes = Encoding.UTF8.GetBytes("{\"settings\":{\"kpis\":[],\"tiles\":[]},\"savedAt\":\"2026-12-10T08:00:00.000Z\"}");
        rewoundCtx.Request.Body = new MemoryStream(payloadBytes);
        rewoundCtx.Request.Body.Position = payloadBytes.Length;
        using var rewoundDoc = await DisplaySettingsHttpHelper.ReadJsonObjectBodyAsync(rewoundCtx.Request, CancellationToken.None);
        var (parsedSettings, parsedSavedAt) = DisplaySettingsHttpHelper.ParseModulePutPayload(rewoundDoc.RootElement);
        Assert.Equal(JsonValueKind.Object, parsedSettings.ValueKind);
        Assert.Equal(DateTimeOffset.Parse("2026-12-10T08:00:00.000Z"), parsedSavedAt);

        // Verify PutDisplaySettingsBodyRequest preserves array and object opaque settings
        var arrayReq = JsonSerializer.Deserialize<PutDisplaySettingsBodyRequest>(
            "{\"settings\":[\"occupied\"],\"savedAt\":\"2026-12-09T10:15:00.000Z\"}",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(JsonValueKind.Array, arrayReq.Settings.ValueKind);
        Assert.Equal("[\"occupied\"]", arrayReq.Settings.GetRawText());
        Assert.Equal("2026-12-09T10:15:00.000Z", arrayReq.SavedAt.GetString());
    }

    [Fact]
    public async Task DisplaySettingsService_GetNeverSaved_ReturnsSettingsNull()
    {
        var db = new InMemoryDisplaySettingsDbContext();
        var service = new DisplaySettingsService(db);

        var res = await service.GetAsync(Guid.NewGuid().ToString(), "yard-map", CancellationToken.None);

        Assert.Equal("yard-map", res.Module);
        Assert.Null(res.Settings);
        Assert.Null(res.SavedAt);
        Assert.Null(res.UpdatedAt);
    }

    [Fact]
    public async Task DisplaySettingsService_PutThenGet_PersistsArraySettingsAndSavedAt_AndIsolatesUsers()
    {
        var db = new InMemoryDisplaySettingsDbContext();
        var service = new DisplaySettingsService(db);

        var userA = Guid.NewGuid().ToString();
        var userB = Guid.NewGuid().ToString();
        var savedAt = DateTimeOffset.Parse("2026-12-09T10:15:00.000Z");

        using var putDoc = JsonDocument.Parse("[\"occupied\"]");
        var putRes = await service.SaveAsync(userA, "yard-map", putDoc.RootElement, savedAt, CancellationToken.None);

        Assert.Equal("yard-map", putRes.Module);
        Assert.NotNull(putRes.Settings);
        Assert.Equal("[\"occupied\"]", putRes.Settings.Value.GetRawText());
        Assert.Equal("2026-12-09T10:15:00.000Z", putRes.SavedAt);
        Assert.NotNull(putRes.UpdatedAt);

        // User A reading from another browser/device gets the exact same array and savedAt
        var getA = await service.GetAsync(userA, "yard-map", CancellationToken.None);
        Assert.NotNull(getA.Settings);
        Assert.Equal("[\"occupied\"]", getA.Settings.Value.GetRawText());
        Assert.Equal("2026-12-09T10:15:00.000Z", getA.SavedAt);

        // User B never sees User A's settings
        var getB = await service.GetAsync(userB, "yard-map", CancellationToken.None);
        Assert.Null(getB.Settings);
        Assert.Null(getB.SavedAt);
    }

    [Fact]
    public async Task DisplaySettingsService_PreservesUnknownFieldsUnchanged_AndReplacesInsteadOfMerging()
    {
        var db = new InMemoryDisplaySettingsDbContext();
        var service = new DisplaySettingsService(db);
        var userId = Guid.NewGuid().ToString();

        var initialJson = """
        {
          "hidden": { "visuals": ["chart1"], "columns": ["created", "updated"], "fields": ["notes"], "detail": ["audit"] },
          "unknownSwitch": true,
          "customNested": { "density": "compact" }
        }
        """;
        using (var doc1 = JsonDocument.Parse(initialJson))
        {
            await service.SaveAsync(userId, "tasks", doc1.RootElement, DateTimeOffset.Parse("2026-12-09T10:15:00.000Z"), CancellationToken.None);
        }

        var loaded1 = await service.GetAsync(userId, "tasks", CancellationToken.None);
        Assert.NotNull(loaded1.Settings);
        Assert.True(loaded1.Settings.Value.GetProperty("unknownSwitch").GetBoolean());
        Assert.Equal("compact", loaded1.Settings.Value.GetProperty("customNested").GetProperty("density").GetString());
        Assert.Equal("created", loaded1.Settings.Value.GetProperty("hidden").GetProperty("columns")[0].GetString());

        // Replace with a payload without unknownSwitch -> unknownSwitch must NOT remain from a merge
        var replaceJson = """{"hidden":{"visuals":[],"columns":[],"fields":[],"detail":[]}}""";
        using (var doc2 = JsonDocument.Parse(replaceJson))
        {
            await service.SaveAsync(userId, "tasks", doc2.RootElement, DateTimeOffset.Parse("2026-12-09T10:20:00.000Z"), CancellationToken.None);
        }

        var loaded2 = await service.GetAsync(userId, "tasks", CancellationToken.None);
        Assert.NotNull(loaded2.Settings);
        Assert.False(loaded2.Settings.Value.TryGetProperty("unknownSwitch", out _));
        Assert.Equal("2026-12-09T10:20:00.000Z", loaded2.SavedAt);
    }

    [Fact]
    public async Task DisplaySettingsService_RejectsPayloadOver16KbWithBadRequest()
    {
        var db = new InMemoryDisplaySettingsDbContext();
        var service = new DisplaySettingsService(db);
        var userId = Guid.NewGuid().ToString();

        var oversized = new string('x', (16 * 1024) + 10);
        using var doc = JsonDocument.Parse($"{{\"blob\":\"{oversized}\"}}");

        await Assert.ThrowsAsync<BadRequestException>(() =>
            service.SaveAsync(userId, "operator", doc.RootElement, DateTimeOffset.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task LegacyTaskAlias_PreservesHiddenAndSavedAt_AndSharesStoreWithTasksModule()
    {
        var db = new InMemoryDisplaySettingsDbContext();
        var service = new DisplaySettingsService(db);
        var userId = Guid.NewGuid().ToString();

        var legacyBody = """
        {
          "hidden": { "visuals": [], "columns": ["created", "updated"], "fields": [], "detail": [] },
          "columns": ["type", "priority", "status"],
          "visibleCards": ["kpis", "byType"],
          "savedAt": "2026-12-09T10:15:00.000Z"
        }
        """;

        using var doc = JsonDocument.Parse(legacyBody);
        var clone = System.Text.Json.Nodes.JsonNode.Parse(doc.RootElement.GetRawText())!.AsObject();
        var savedAtStr = clone["savedAt"]!.GetValue<string>();
        clone.Remove("savedAt");
        using var settingsDoc = JsonDocument.Parse(clone.ToJsonString());

        var saved = await service.SaveAsync(
            userId,
            DisplaySettingsModules.Tasks,
            settingsDoc.RootElement,
            DateTimeOffset.Parse(savedAtStr),
            CancellationToken.None);

        var legacyResponseJson = JsonSerializer.Serialize(GetDisplaySettingsEndpoint.FormatLegacyResponse(saved));
        using var respDoc = JsonDocument.Parse(legacyResponseJson);
        var root = respDoc.RootElement;

        Assert.Equal("2026-12-09T10:15:00.000Z", root.GetProperty("savedAt").GetString());
        Assert.Equal("created", root.GetProperty("hidden").GetProperty("columns")[0].GetString());
        Assert.Equal("type", root.GetProperty("columns")[0].GetString());
        Assert.Equal("kpis", root.GetProperty("visibleCards")[0].GetString());

        // Reading via /display-settings/tasks sees the exact same saved data
        var viaNewEndpoint = await service.GetAsync(userId, "tasks", CancellationToken.None);
        Assert.Equal("2026-12-09T10:15:00.000Z", viaNewEndpoint.SavedAt);
        Assert.Equal("created", viaNewEndpoint.Settings!.Value.GetProperty("hidden").GetProperty("columns")[0].GetString());
    }

    [Fact]
    public async Task LiveDb_VerifyPerUserDisplaySettingsPersistence_WhenDbAvailable()
    {
        const string connectionString =
            "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require;Trust Server Certificate=true";

        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(connectionString, o => o.UseNetTopologySuite())
            .Options;

        await using var db = new YardOpsDbContext(options);
        try
        {
            if (!await db.Database.CanConnectAsync())
            {
                return;
            }

            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE IF NOT EXISTS public.user_display_settings (
                    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                    user_id VARCHAR(150) NOT NULL,
                    module VARCHAR(50) NOT NULL,
                    settings_json TEXT NOT NULL,
                    saved_at TIMESTAMPTZ NULL,
                    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
                );
                CREATE UNIQUE INDEX IF NOT EXISTS uq_user_display_settings_user_module
                    ON public.user_display_settings(user_id, module);
            ");
        }
        catch
        {
            return;
        }

        var userA = Guid.NewGuid().ToString();
        var userB = Guid.NewGuid().ToString();
        var service = new DisplaySettingsService(db);
        var ct = CancellationToken.None;

        try
        {
            using var doc = JsonDocument.Parse("[\"occupied\"]");
            await service.SaveAsync(userA, "yard-map", doc.RootElement, DateTimeOffset.Parse("2026-12-09T10:15:00.000Z"), ct);

            var readA = await service.GetAsync(userA, "yard-map", ct);
            var readB = await service.GetAsync(userB, "yard-map", ct);

            Assert.NotNull(readA.Settings);
            Assert.Equal("[\"occupied\"]", readA.Settings.Value.GetRawText());
            Assert.Equal("2026-12-09T10:15:00.000Z", readA.SavedAt);
            Assert.Null(readB.Settings);
        }
        finally
        {
            var rows = await db.DisplaySettings.Where(x => x.UserId == userA || x.UserId == userB).ToListAsync(ct);
            db.DisplaySettings.RemoveRange(rows);
            await db.SaveChangesAsync(ct);
        }
    }

    private sealed class InMemoryDisplaySettingsDbContext : IYardOpsDbContext
    {
        private readonly List<UserDisplaySettings> _store = [];

        public InMemoryDisplaySettingsDbContext()
        {
            DisplaySettings = new TestAsyncDbSet<UserDisplaySettings>(_store);
        }

        public DbSet<UserDisplaySettings> DisplaySettings { get; }
        public DbSet<ParkingSpot> ParkingSpots => throw new NotImplementedException();
        public DbSet<ContainerPlacement> ContainerPlacements => throw new NotImplementedException();
        public DbSet<PlacementCell> PlacementCells => throw new NotImplementedException();
        public DbSet<YardEvent> YardEvents => throw new NotImplementedException();
        public DbSet<YardEventImage> YardEventImages => throw new NotImplementedException();
        public DbSet<OutboxMessage> OutboxMessages => throw new NotImplementedException();
        public DbSet<YardTask> Tasks => throw new NotImplementedException();
        public DbSet<YardTaskStep> TaskSteps => throw new NotImplementedException();
        public DbSet<YardTaskValidation> TaskValidations => throw new NotImplementedException();
        public DbSet<YardEquipment> Equipment => throw new NotImplementedException();
        public DbSet<YardEquipmentDevice> EquipmentDevices => throw new NotImplementedException();
        public DbSet<YardEquipmentSensor> EquipmentSensors => throw new NotImplementedException();
        public DbSet<YardEquipmentSensorEvent> EquipmentSensorEvents => throw new NotImplementedException();
        public DbSet<YardOperator> Operators => throw new NotImplementedException();
        public DbSet<TaskApproval> Approvals => throw new NotImplementedException();
        public DbSet<RehandleSettings> RehandleSettings => throw new NotImplementedException();
        public DbSet<TaskAuditLog> AuditLogs => throw new NotImplementedException();
        public DbSet<YardTaskBulkUpload> TaskBulkUploads => throw new NotImplementedException();
        public DbSet<ContainerHoldRecord> ContainerHolds => throw new NotImplementedException();
        public DbSet<TaskRule> TaskRules => throw new NotImplementedException();
        public DbSet<UserTaskDisplaySettings> UserDisplaySettings => throw new NotImplementedException();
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

        public override ValueTask<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity>> AddAsync(
            TEntity entity,
            CancellationToken cancellationToken = default)
        {
            data.Add(entity);
            return ValueTask.FromResult<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity>>(null!);
        }

        public Type ElementType => typeof(TEntity);
        public Expression Expression => _queryable.Expression;
        public IQueryProvider Provider => new TestAsyncQueryProvider<TEntity>(_queryable.Provider);
        public IEnumerator<TEntity> GetEnumerator() => data.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => data.GetEnumerator();

        public override IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<TEntity>(data.GetEnumerator());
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
            var executed = typeof(IQueryProvider)
                .GetMethod(nameof(IQueryProvider.Execute), 1, [typeof(Expression)])!
                .MakeGenericMethod(resultType)
                .Invoke(inner, [expression]);

            return (TResult)typeof(Task)
                .GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(resultType)
                .Invoke(null, [executed])!;
        }
    }

    private sealed class TestAsyncEnumerable<T>(Expression expression) : EnumerableQuery<T>(expression), IAsyncEnumerable<T>, IQueryable<T>
    {
        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());

        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);
    }

    private sealed class TestAsyncEnumerator<T>(IEnumerator<T> inner) : IAsyncEnumerator<T>
    {
        public T Current => inner.Current;
        public ValueTask DisposeAsync() { inner.Dispose(); return ValueTask.CompletedTask; }
        public ValueTask<bool> MoveNextAsync() => ValueTask.FromResult(inner.MoveNext());
    }
}
