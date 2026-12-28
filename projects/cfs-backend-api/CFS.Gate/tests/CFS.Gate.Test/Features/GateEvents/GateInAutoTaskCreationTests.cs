using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;
using CFS.Gate.Application.GateEvents.Command;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Reports.Dto;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CFS.Gate.Test.Features.GateEvents;

public sealed class GateInAutoTaskCreationTests
{
    private readonly Guid _clientId = Guid.NewGuid();
    private readonly Guid _siteId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    [Fact]
    public async Task GateInEvent_WhenCompleted_CreatesUnassignedImportDropTaskFromGate()
    {
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId, "Gate Operator", "Bearer jwt-token-123");
        var taskCreator = new RecordingTaskCreator();

        var services = new ServiceCollection()
            .AddSingleton<IYardOpsTaskCreator>(taskCreator)
            .BuildServiceProvider();

        var handler = new CreateGateEventHandler(
            visitRepo,
            deviceRepo,
            gatePassRepo,
            uow,
            storage,
            context,
            services);

        var capturedAt = DateTimeOffset.UtcNow;
        var command = new CreateGateEventCommand(
            VisitId: "VISIT-GATEIN-01",
            EventType: "Gate_IN",
            DeviceId: "DEV-01",
            CapturedAt: capturedAt,
            Containers:
            [
                new ContainerInput(
                    "MSCU1234567",
                    0.99m,
                    "40",
                    "A",
                    [],
                    ContainerType: "DRY",
                    Machine: "RS-01",
                    Notes: "Gate arrival")
            ],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        var response = await handler.Handle(command, CancellationToken.None);

        Assert.Equal("GATE_IN", response.EventType);
        Assert.True(uow.Saved);
        Assert.True(response.IsTaskCreated);
        Assert.Null(response.TaskCreationError);
        var taskStatus = Assert.Single(response.TaskStatuses!);
        Assert.Equal("MSCU1234567", taskStatus.ContainerNumber);
        Assert.True(taskStatus.IsTaskCreated);
        Assert.Equal("TSK-000001", taskStatus.TaskId);
        Assert.Null(taskStatus.ErrorMessage);

        var created = Assert.Single(taskCreator.Requests);
        Assert.Equal(_clientId, created.ClientId);
        Assert.Equal(_siteId, created.SiteId);
        Assert.Equal("Gate Operator", created.CreatedBy);
        Assert.Equal("Bearer jwt-token-123", created.AuthorizationHeader);
        Assert.Equal("VISIT-GATEIN-01", created.VisitNumber);
        Assert.Equal("MSCU1234567", created.ContainerNumber);
        Assert.Equal("40", created.ContainerSize);
        Assert.Equal("DRY", created.ContainerType);
        Assert.Equal("IMPORT", created.Cycle);
        Assert.Equal("RS-01", created.EquipmentId);
        Assert.Equal("Gate arrival", created.Notes);
    }

    [Fact]
    public async Task GateInEvent_IdempotentReplay_DoesNotCreateDuplicateTask()
    {
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId, "Gate Operator", "Bearer jwt-token-123");
        var taskCreator = new RecordingTaskCreator();

        var services = new ServiceCollection()
            .AddSingleton<IYardOpsTaskCreator>(taskCreator)
            .BuildServiceProvider();

        var handler = new CreateGateEventHandler(
            visitRepo,
            deviceRepo,
            gatePassRepo,
            uow,
            storage,
            context,
            services);

        var capturedAt = DateTimeOffset.UtcNow;
        var command = new CreateGateEventCommand(
            VisitId: "VISIT-REPLAY-01",
            EventType: "Gate_IN",
            DeviceId: "DEV-01",
            CapturedAt: capturedAt,
            Containers: [new ContainerInput("MSCU1234567", 0.99m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        await handler.Handle(command, CancellationToken.None);
        await handler.Handle(command, CancellationToken.None);

        Assert.Single(taskCreator.Requests);
    }

    [Fact]
    public async Task GateOutEvent_DoesNotTriggerGateInAutoTaskCreation()
    {
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-02");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId, "Gate Operator", "Bearer jwt-token-123");
        var taskCreator = new RecordingTaskCreator();

        var services = new ServiceCollection()
            .AddSingleton<IYardOpsTaskCreator>(taskCreator)
            .BuildServiceProvider();

        var handler = new CreateGateEventHandler(
            visitRepo,
            deviceRepo,
            gatePassRepo,
            uow,
            storage,
            context,
            services);

        var command = new CreateGateEventCommand(
            VisitId: "VISIT-GATEOUT-01",
            EventType: "GATE_OUT",
            DeviceId: "DEV-02",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("MSCU1234567", 0.99m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        await handler.Handle(command, CancellationToken.None);

        Assert.Empty(taskCreator.Requests);
    }

    [Fact]
    public async Task GateInEvent_WhenTaskCreatorThrows_DoesNotBreakGateIn()
    {
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId, "Gate Operator", "Bearer jwt-token-123");
        var taskCreator = new ThrowingTaskCreator();

        var services = new ServiceCollection()
            .AddSingleton<IYardOpsTaskCreator>(taskCreator)
            .BuildServiceProvider();

        var handler = new CreateGateEventHandler(
            visitRepo,
            deviceRepo,
            gatePassRepo,
            uow,
            storage,
            context,
            services);

        var command = new CreateGateEventCommand(
            VisitId: "VISIT-ERR-01",
            EventType: "Gate_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("MSCU1234567", 0.99m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        var response = await handler.Handle(command, CancellationToken.None);

        Assert.Equal("GATE_IN", response.EventType);
        Assert.True(uow.Saved);
        Assert.False(response.IsTaskCreated);
        Assert.Contains("Simulated task creator failure", response.TaskCreationError);
        var taskStatus = Assert.Single(response.TaskStatuses!);
        Assert.False(taskStatus.IsTaskCreated);
        Assert.Contains("Simulated task creator failure", taskStatus.ErrorMessage);
    }

    [Fact]
    public async Task GateInEvent_WhenTaskCreatorReturnsFailure_CompletesGateInAndSurfacesTaskError()
    {
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId, "Gate Operator", "Bearer jwt-token-123");
        var taskCreator = new FailingTaskCreator("YardOps rejected task (422): Container is on hold.");

        var services = new ServiceCollection()
            .AddSingleton<IYardOpsTaskCreator>(taskCreator)
            .BuildServiceProvider();

        var handler = new CreateGateEventHandler(
            visitRepo,
            deviceRepo,
            gatePassRepo,
            uow,
            storage,
            context,
            services);

        var command = new CreateGateEventCommand(
            VisitId: "VISIT-FAIL-01",
            EventType: "Gate_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("MSCU1234567", 0.99m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        var response = await handler.Handle(command, CancellationToken.None);

        Assert.Equal("GATE_IN", response.EventType);
        Assert.True(uow.Saved);
        Assert.Single(visitRepo.Visits);
        Assert.False(response.IsTaskCreated);
        Assert.Contains("MSCU1234567", response.TaskCreationError);
        Assert.Contains("Container is on hold", response.TaskCreationError);
        var taskStatus = Assert.Single(response.TaskStatuses!);
        Assert.False(taskStatus.IsTaskCreated);
        Assert.Null(taskStatus.TaskId);
        Assert.Contains("Container is on hold", taskStatus.ErrorMessage);
    }

    [Fact]
    public async Task YardOpsTaskCreator_PrimaryHttpSuccess_SendsExpectedPayloadAndSkipsFallback()
    {
        string? capturedBody = null;
        string? capturedAuth = null;
        string? capturedClientId = null;
        string? capturedSiteId = null;
        string? capturedPath = null;

        var httpHandler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedPath = req.RequestUri?.ToString();
            capturedAuth = req.Headers.TryGetValues("Authorization", out var a) ? a.FirstOrDefault() : null;
            capturedClientId = req.Headers.TryGetValues("X-Client-Id", out var c) ? c.FirstOrDefault() : null;
            capturedSiteId = req.Headers.TryGetValues("X-Site-Id", out var s) ? s.FirstOrDefault() : null;
            capturedBody = req.Content is not null ? await req.Content.ReadAsStringAsync(ct) : null;

            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"id":"TSK-001055"}""", Encoding.UTF8, "application/json")
            };
        });

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["YardOps:BaseUrl"] = "http://cfs-yardops/",
                ["YardOps:TimeoutSeconds"] = "5"
            })
            .Build();

        var creator = new TestableYardOpsTaskCreator(config, new HttpClient(httpHandler));

        var result = await creator.CreateGateInDropTaskAsync(
            new GateInTaskRequest(
                _clientId,
                _siteId,
                "Gate Operator",
                "VISIT-1",
                " mscu1234567 ",
                "40",
                "DRY",
                "IMPORT",
                "RS-01",
                "Arrival note",
                DateTimeOffset.UtcNow,
                "src-1",
                "Bearer user-jwt"),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.False(result.UsedFallback);
        Assert.Equal("TSK-001055", result.TaskId);
        Assert.Equal(0, creator.FallbackCallCount);

        Assert.Equal("http://cfs-yardops/api/tasks", capturedPath);
        Assert.Equal("Bearer user-jwt", capturedAuth);
        Assert.Equal(_clientId.ToString(), capturedClientId);
        Assert.Equal(_siteId.ToString(), capturedSiteId);

        using var doc = JsonDocument.Parse(capturedBody!);
        var root = doc.RootElement;
        Assert.Equal("DROP", root.GetProperty("type").GetString());
        Assert.Equal("UNASSIGNED", root.GetProperty("status").GetString());
        Assert.Equal("GATE", root.GetProperty("source").GetString());
        Assert.Equal("IMPORT", root.GetProperty("cycle").GetString());
        Assert.Equal("MSCU1234567", root.GetProperty("containerNo").GetString());
        Assert.Equal("40FT", root.GetProperty("containerSize").GetString());
        Assert.Equal("DRY", root.GetProperty("containerType").GetString());
        Assert.Equal("RS-01", root.GetProperty("equipmentId").GetString());
        Assert.True(root.GetProperty("autoSuggestDestination").GetBoolean());
        Assert.False(root.TryGetProperty("destination", out var destProp) && destProp.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task GateInEvent_WithMatchingGatePass_ForwardsMetadataAndAutoSuggestFlag()
    {
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var matchedPass = GatePass.Create(
            _clientId,
            _siteId,
            "GP-2026-001",
            "MSCU1234567",
            "40",
            "EMPTY",
            "EXPORT",
            "GATE_IN",
            "GATEPASS_CREATED",
            "PARTNER-1",
            "SENDER-1",
            "RECEIVER-1",
            DateTimeOffset.UtcNow);
        // Set optional metadata fields via constructor factory overload
        matchedPass = GatePass.Create(
            _clientId,
            _siteId,
            "GP-2026-001",
            "MSCU1234567",
            "40",
            "EMPTY",
            "EXPORT",
            "GATE_IN",
            "GATEPASS_CREATED",
            partnerId: null,
            partnerCode: "PARTNER-1",
            sender: "SENDER-1",
            receiver: "RECEIVER-1",
            now: DateTimeOffset.UtcNow,
            containerType: "REEFER",
            movementCategory: "EMPTY_IN",
            specialHandling: "PLUG_IN");

        var gatePassRepo = new FakeGatePassRepo(matchedPass);
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId, "Gate Operator", "Bearer jwt-token-123");
        var taskCreator = new RecordingTaskCreator();

        var services = new ServiceCollection()
            .AddSingleton<IYardOpsTaskCreator>(taskCreator)
            .BuildServiceProvider();

        var handler = new CreateGateEventHandler(
            visitRepo,
            deviceRepo,
            gatePassRepo,
            uow,
            storage,
            context,
            services);

        var command = new CreateGateEventCommand(
            VisitId: "VISIT-PASS-META-01",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers:
            [
                new ContainerInput("MSCU1234567", 0.99m, Size: null, Position: "A", Images: [])
            ],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        var response = await handler.Handle(command, CancellationToken.None);

        Assert.True(response.IsTaskCreated);
        var created = Assert.Single(taskCreator.Requests);
        Assert.Equal("40", created.ContainerSize);
        Assert.Equal("REEFER", created.ContainerType);
        Assert.Equal("EXPORT", created.Cycle);
        Assert.Equal("EMPTY", created.CargoStatus);
        Assert.Equal("EMPTY_IN", created.MovementCategory);
        Assert.Equal("PLUG_IN", created.SpecialHandling);
        Assert.True(created.AutoSuggestDestination);
    }

    [Fact]
    public async Task YardOpsTaskCreator_ForwardsAutoSuggestAndCargoMetadataInHttpPayload()
    {
        string? capturedBody = null;
        var httpHandler = new StubHttpMessageHandler(async (req, ct) =>
        {
            capturedBody = req.Content is not null ? await req.Content.ReadAsStringAsync(ct) : null;
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"id":"TSK-001099"}""", Encoding.UTF8, "application/json")
            };
        });

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["YardOps:BaseUrl"] = "http://cfs-yardops"
            })
            .Build();

        var creator = new TestableYardOpsTaskCreator(config, new HttpClient(httpHandler));

        var result = await creator.CreateGateInDropTaskAsync(
            new GateInTaskRequest(
                _clientId,
                _siteId,
                "Gate Operator",
                "VISIT-2",
                "MSCU7654321",
                "40",
                "REEFER",
                "IMPORT",
                null,
                null,
                DateTimeOffset.UtcNow,
                "src-2",
                "Bearer jwt",
                CargoStatus: "LOADED",
                MovementCategory: "IMPORT_LOADED",
                SpecialHandling: "REEFER_POWER",
                AutoSuggestDestination: true),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        using var doc = JsonDocument.Parse(capturedBody!);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("autoSuggestDestination").GetBoolean());
        Assert.Equal("LOADED", root.GetProperty("cargoStatus").GetString());
        Assert.Equal("IMPORT_LOADED", root.GetProperty("movementCategory").GetString());
        Assert.Equal("REEFER_POWER", root.GetProperty("specialHandling").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task YardOpsTaskCreator_WhenHttpFailsWithErrorStatus_InvokesLiveFallback(HttpStatusCode statusCode)
    {
        var httpHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent("Service unavailable", Encoding.UTF8, "text/plain")
            }));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["YardOps:BaseUrl"] = "http://cfs-yardops"
            })
            .Build();

        var creator = new TestableYardOpsTaskCreator(config, new HttpClient(httpHandler));

        var result = await creator.CreateGateInDropTaskAsync(
            new GateInTaskRequest(
                _clientId,
                _siteId,
                "Gate Operator",
                "VISIT-2",
                "MSCU7654321",
                "20",
                null,
                "IMPORT",
                null,
                null,
                DateTimeOffset.UtcNow,
                "src-2"),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.True(result.UsedFallback);
        Assert.Equal("TSK-FALLBACK", result.TaskId);
        Assert.Equal(1, creator.FallbackCallCount);
    }

    [Fact]
    public async Task YardOpsTaskCreator_WhenHttpThrowsNetworkException_InvokesLiveFallback()
    {
        var httpHandler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("Connection refused"));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["YardOps:BaseUrl"] = "http://cfs-yardops"
            })
            .Build();

        var creator = new TestableYardOpsTaskCreator(config, new HttpClient(httpHandler));

        var result = await creator.CreateGateInDropTaskAsync(
            new GateInTaskRequest(
                _clientId,
                _siteId,
                "Gate Operator",
                "VISIT-3",
                "MSCU7654321",
                "20",
                null,
                "IMPORT",
                null,
                null,
                DateTimeOffset.UtcNow,
                "src-3"),
            CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.True(result.UsedFallback);
        Assert.Equal(1, creator.FallbackCallCount);
    }

    [Fact]
    public async Task YardOpsTaskCreator_WhenHttpReturnsUnprocessableEntity_DoesNotBypassHoldViaFallback()
    {
        var httpHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
            {
                Content = new StringContent("""{"code":"CONTAINER_ON_HOLD"}""", Encoding.UTF8, "application/json")
            }));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["YardOps:BaseUrl"] = "http://cfs-yardops"
            })
            .Build();

        var creator = new TestableYardOpsTaskCreator(config, new HttpClient(httpHandler));

        var result = await creator.CreateGateInDropTaskAsync(
            new GateInTaskRequest(
                _clientId,
                _siteId,
                "Gate Operator",
                "VISIT-4",
                "MSCU7654321",
                "20",
                null,
                "IMPORT",
                null,
                null,
                DateTimeOffset.UtcNow,
                "src-4"),
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.False(result.UsedFallback);
        Assert.Equal(0, creator.FallbackCallCount);
    }

    [Fact]
    public async Task YardOpsTaskCreator_WhenHttpAndFallbackBothFail_ReturnsCombinedErrorMessage()
    {
        var httpHandler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("YardOps unreachable"));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["YardOps:BaseUrl"] = "http://cfs-yardops"
            })
            .Build();

        var creator = new YardOpsTaskCreator(config, NullLogger<YardOpsTaskCreator>.Instance, httpClient: new HttpClient(httpHandler));

        var result = await creator.CreateGateInDropTaskAsync(
            new GateInTaskRequest(
                _clientId,
                _siteId,
                "Gate Operator",
                "VISIT-5",
                "MSCU7654321",
                "20",
                null,
                "IMPORT",
                null,
                null,
                DateTimeOffset.UtcNow,
                "src-5"),
            CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.True(result.UsedFallback);
        Assert.Contains("YardOps unreachable", result.Error);
        Assert.Contains("Live fallback also failed", result.Error);
    }

    [Fact]
    public async Task SiteAutoTaskReader_ReadsAutoTaskCaseInsensitivelyFromSiteApi()
    {
        var responseJson = """{"AutoTasK":"ON"}""";
        var statusCode = HttpStatusCode.OK;
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            }));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Admin:BaseUrl"] = "http://cfs-admin"
            })
            .Build();

        var reader = new SiteAutoTaskReader(config, NullLogger<SiteAutoTaskReader>.Instance, new HttpClient(handler));

        Assert.True(await reader.IsAutoTaskEnabledAsync(_siteId, "Bearer jwt-1", CancellationToken.None));

        responseJson = """{"autoTask":"off"}""";
        Assert.False(await reader.IsAutoTaskEnabledAsync(_siteId, "Bearer jwt-1", CancellationToken.None));

        statusCode = HttpStatusCode.Forbidden;
        Assert.False(await reader.IsAutoTaskEnabledAsync(_siteId, "Bearer jwt-1", CancellationToken.None));
    }

    [Fact]
    public async Task GateInEvent_Post_RespectsSiteAutoTaskOnVsOff()
    {
        // AutoTask OFF -> does not create auto task
        var visitRepoOff = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uowOff = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId, "Gate Operator", "Bearer jwt-token-123");
        var creatorOff = new RecordingTaskCreator();
        var servicesOff = new ServiceCollection()
            .AddSingleton<ISiteAutoTaskReader>(new FakeSiteAutoTaskReader(false))
            .AddSingleton<IYardOpsTaskCreator>(creatorOff)
            .BuildServiceProvider();

        var handlerOff = new CreateGateEventHandler(visitRepoOff, deviceRepo, gatePassRepo, uowOff, storage, context, servicesOff);
        var offResp = await handlerOff.Handle(new CreateGateEventCommand(
            VisitId: "VISIT-OFF-1",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("MSCU1111111", 0.99m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null), CancellationToken.None);

        Assert.True(uowOff.Saved);
        Assert.Empty(creatorOff.Requests);
        Assert.False(offResp.IsTaskCreated);
        Assert.Null(offResp.TaskCreationError);

        // AutoTask ON -> creates auto task
        var visitRepoOn = new FakeVisitRepo();
        var uowOn = new FakeUnitOfWork();
        var creatorOn = new RecordingTaskCreator();
        var servicesOn = new ServiceCollection()
            .AddSingleton<ISiteAutoTaskReader>(new FakeSiteAutoTaskReader(true))
            .AddSingleton<IYardOpsTaskCreator>(creatorOn)
            .BuildServiceProvider();

        var handlerOn = new CreateGateEventHandler(visitRepoOn, deviceRepo, gatePassRepo, uowOn, storage, context, servicesOn);
        var onResp = await handlerOn.Handle(new CreateGateEventCommand(
            VisitId: "VISIT-ON-1",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("MSCU2222222", 0.99m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null), CancellationToken.None);

        Assert.True(uowOn.Saved);
        Assert.Single(creatorOn.Requests);
        Assert.True(onResp.IsTaskCreated);
        Assert.Null(onResp.TaskCreationError);
    }

    [Fact]
    public async Task GateInEvent_Put_ChecksSiteAutoTaskEachTime_AndAvoidsDuplicates()
    {
        var now = DateTimeOffset.UtcNow;
        var visitRepo = new FakeVisitRepo();
        var visit = Visit.Create(_clientId, _siteId, "VISIT-PUT-1", "MSCU3333333", 0.95m, "40", "MH12AB1234", null, null, null, now);
        visit.AddContainer("MSCU3333333", 0.95m, "40", "A", now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-PUT-1", "DEV-01", now, _userId, "MSCU3333333", 0.95m, "40", "MH12AB1234", null, now);
        gateEvent.AddContainer("MSCU3333333", 0.95m, "40", "A", now, true);
        visitRepo.Add(visit);

        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId, "Gate Operator", "Bearer jwt-token-123");
        var siteReader = new MutableSiteAutoTaskReader { Enabled = false };
        var taskCreator = new RecordingTaskCreator();

        var services = new ServiceCollection()
            .AddSingleton<ISiteAutoTaskReader>(siteReader)
            .AddSingleton<IYardOpsTaskCreator>(taskCreator)
            .BuildServiceProvider();

        var putHandler = new AttachGateEventImagesHandler(visitRepo, uow, storage, context, services);

        // 1. PUT while AutoTask is OFF (0 images metadata update) -> no task created
        var offResult = await putHandler.Handle(new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU3333333", [], 0.99m, "40")
        ]), CancellationToken.None);

        Assert.False(offResult.IsTaskCreated);
        Assert.Null(offResult.TaskCreationError);
        Assert.Empty(taskCreator.Requests);

        // 2. Toggle AutoTask ON and call PUT again with images -> creates task once
        siteReader.Enabled = true;
        var onResult = await putHandler.Handle(new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU3333333", [
                new ImageInput("FRONT", "CAM-01", now, "dGVzdA==")
            ], 0.99m, "40")
        ]), CancellationToken.None);

        Assert.True(onResult.IsTaskCreated);
        Assert.Single(taskCreator.Requests);
        Assert.Equal("MSCU3333333", taskCreator.Requests[0].ContainerNumber);
        Assert.Equal("40", taskCreator.Requests[0].ContainerSize);

        // 3. Subsequent PUT while AutoTask ON and open DROP task already exists -> skips duplicate creation
        taskCreator.ExistingOpenTaskId = "TSK-000001";
        var repeatResult = await putHandler.Handle(new AttachGateEventImagesCommand(gateEvent.Id, [
            new ContainerImagesInput("MSCU3333333", [], 0.99m, "40")
        ]), CancellationToken.None);

        Assert.True(repeatResult.IsTaskCreated);
        Assert.Single(taskCreator.Requests); // Still 1 request, no duplicate
        Assert.Equal("TSK-000001", Assert.Single(repeatResult.TaskStatuses!).TaskId);
    }

    private sealed class FakeSiteAutoTaskReader(bool enabled) : ISiteAutoTaskReader
    {
        public Task<bool> IsAutoTaskEnabledAsync(Guid siteId, string? authorizationHeader, CancellationToken ct)
            => Task.FromResult(enabled);
    }

    private sealed class MutableSiteAutoTaskReader : ISiteAutoTaskReader
    {
        public bool Enabled { get; set; }

        public Task<bool> IsAutoTaskEnabledAsync(Guid siteId, string? authorizationHeader, CancellationToken ct)
            => Task.FromResult(Enabled);
    }

    private sealed class FailingTaskCreator(string errorMessage) : IYardOpsTaskCreator
    {
        public Task<GateInTaskCreationResult> CreateGateInDropTaskAsync(GateInTaskRequest request, CancellationToken ct)
            => Task.FromResult(new GateInTaskCreationResult(false, false, Error: errorMessage));
    }

    private sealed class TestableYardOpsTaskCreator(IConfiguration configuration, HttpClient httpClient)
        : YardOpsTaskCreator(configuration, NullLogger<YardOpsTaskCreator>.Instance, httpClient)
    {
        public int FallbackCallCount { get; private set; }

        protected override Task<GateInTaskCreationResult> ExecuteDatabaseFallbackAsync(
            GateInTaskRequest request,
            string normContainer,
            string? normalizedSize,
            string? containerType,
            string resolvedCycle,
            string? equipmentId,
            string? notes,
            CancellationToken ct)
        {
            FallbackCallCount++;
            return Task.FromResult(new GateInTaskCreationResult(true, UsedFallback: true, TaskId: "TSK-FALLBACK"));
        }
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => handler(request, cancellationToken);
    }

    private sealed class RecordingTaskCreator : IYardOpsTaskCreator
    {
        public List<GateInTaskRequest> Requests { get; } = [];
        public string? ExistingOpenTaskId { get; set; }

        public Task<GateInTaskCreationResult> CreateGateInDropTaskAsync(GateInTaskRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(new GateInTaskCreationResult(true, false, $"TSK-{Requests.Count:D6}"));
        }

        public Task<string?> FindOpenGateInDropTaskIdAsync(Guid clientId, Guid siteId, string containerNumber, CancellationToken ct)
            => Task.FromResult(ExistingOpenTaskId);
    }

    private sealed class ThrowingTaskCreator : IYardOpsTaskCreator
    {
        public Task<GateInTaskCreationResult> CreateGateInDropTaskAsync(GateInTaskRequest request, CancellationToken ct)
            => throw new InvalidOperationException("Simulated task creator failure");

    }

    private sealed class FakeVisitRepo : IVisitRepository
    {
        public List<Visit> Visits { get; } = [];

        public Task<Visit?> GetForUpdateAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken) =>
            Task.FromResult(Visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.VisitNumber == visitNumber));

        public Task<Visit?> GetVisitByEventIdAsync(Guid clientId, Guid siteId, Guid eventId, CancellationToken cancellationToken) =>
            Task.FromResult(Visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.Events.Any(e => e.Id == eventId)));

        public Task<GateEvent?> GetEventAsync(Guid clientId, Guid siteId, string visitNumber, GateEventType eventType, CancellationToken cancellationToken) =>
            Task.FromResult(Visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.VisitNumber == visitNumber)
                ?.Events.FirstOrDefault(e => e.EventType == eventType));

        public Task<GateEvent?> GetEventBySourceIdAsync(Guid clientId, Guid siteId, string sourceEventId, CancellationToken cancellationToken) =>
            Task.FromResult(Visits.SelectMany(v => v.Events).FirstOrDefault(e => e.ClientId == clientId && e.SiteId == siteId && e.SourceEventId == sourceEventId));

        public Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken) =>
            Task.FromResult<VisitDetailsDto?>(null);

        public Task<PagedResult<VisitListItemDto>> SearchAsync(Guid clientId, Guid siteId, VisitSearchCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(new PagedResult<VisitListItemDto>([], 0, 1, 10));

        public Task<PagedResult<GateMovementReportItemDto>> GetMovementReportAsync(Guid clientId, Guid siteId, GateMovementReportCriteria criteria, CancellationToken cancellationToken) =>
            Task.FromResult(new PagedResult<GateMovementReportItemDto>([], 0, 1, 10));

        public Task<StoredImageDto?> GetImageAsync(Guid clientId, Guid siteId, string visitNumber, Guid imageId, CancellationToken cancellationToken) =>
            Task.FromResult<StoredImageDto?>(null);

        public Task<GateCountsDto> GetGateCountsAsync(Guid clientId, Guid siteId, Guid userId, DateTimeOffset? targetDate, bool filterByUser, CancellationToken cancellationToken) =>
            Task.FromResult(new GateCountsDto(clientId, siteId, userId, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));

        public void Add(Visit visit) => Visits.Add(visit);
    }

    private sealed class FakeDeviceRepo : IGateDeviceRepository
    {
        private readonly GateDevice _device;

        public FakeDeviceRepo(Guid clientId, Guid siteId, string deviceId)
        {
            _device = GateDevice.Create(clientId, siteId, deviceId, "Test Device", DateTimeOffset.UtcNow);
        }

        public Task<GateDevice?> GetAsync(Guid clientId, Guid siteId, string deviceId, CancellationToken cancellationToken) =>
            Task.FromResult<GateDevice?>(_device);

        public Task<IReadOnlyList<GateDevice>> FindByDeviceIdAsync(Guid clientId, IReadOnlyCollection<Guid> siteIds, string deviceId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<GateDevice>>([_device]);

        public Task<IReadOnlyList<GateDevice>> ListAsync(Guid clientId, Guid siteId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<GateDevice>>([_device]);

        public void Add(GateDevice device) { }
    }

    private sealed class FakeGatePassRepo(GatePass? activePass = null) : IGatePassRepository
    {
        public Task<GatePass?> GetByGatePassNumberAsync(Guid clientId, Guid siteId, string gatePassNumber, CancellationToken ct) =>
            Task.FromResult<GatePass?>(null);

        public Task<GatePass?> GetByGatePassNumberAsync(string gatePassNumber, CancellationToken ct) =>
            Task.FromResult<GatePass?>(null);

        public Task<GatePass?> FindActiveByContainerAsync(Guid clientId, Guid siteId, string containerNumber, string gateType, CancellationToken ct) =>
            Task.FromResult(activePass is not null &&
                            string.Equals(activePass.ContainerNumber, containerNumber, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(activePass.GateType, gateType, StringComparison.OrdinalIgnoreCase)
                ? activePass
                : null);

        public Task<IReadOnlyList<GatePass>> GetActivePassesForSiteAsync(Guid clientId, Guid siteId, string gateType, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GatePass>>([]);

        public Task<PagedResult<GatePassListItemDto>> SearchAsync(Guid clientId, Guid siteId, GatePassSearchCriteria criteria, CancellationToken ct) =>
            Task.FromResult(new PagedResult<GatePassListItemDto>([], 1, 10, 0));

        public void Add(GatePass gatePass) { }
        public void Remove(GatePass gatePass) { }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public bool Saved { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saved = true;
            return Task.FromResult(1);
        }

        public void ClearTracking() { }
    }

    private sealed class FakeImageStorage : IImageStorage
    {
        public Task<StoredImageUpload> UploadAsync(ImageUploadRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new StoredImageUpload(
                StorageKey: "test-key",
                ImageUrl: "https://storage.local/img.jpg",
                ContentType: "image/jpeg",
                SizeBytes: 1024,
                Width: 800,
                Height: 600,
                Sha256: new byte[32]));

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeContextAccessor(
        Guid clientId,
        Guid siteId,
        Guid userId,
        string userName,
        string? authHeader) : IRequestContextAccessor
    {
        private readonly RequestContext _context = new(userId, clientId, siteId);

        public RequestContext GetRequiredContext(string permission) => _context;

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string requiredPermission) => [_context];

        public string GetUserName() => userName;

        public string? GetAuthorizationHeader() => authHeader;
    }
}
