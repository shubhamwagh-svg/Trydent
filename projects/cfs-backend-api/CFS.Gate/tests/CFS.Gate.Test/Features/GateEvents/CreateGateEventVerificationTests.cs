using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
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
using Xunit;

namespace CFS.Gate.Test.Features.GateEvents;

public sealed class CreateGateEventVerificationTests
{
    private readonly Guid _clientId = Guid.NewGuid();
    private readonly Guid _siteId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    [Fact]
    public async Task WhenContainerMatchesActiveGatePass_SetsIsGatePassCreatedTrue_AndMarksGatePassConsumed()
    {
        // Arrange
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var pass = GatePass.Create(
            _clientId,
            _siteId,
            "GP-2026-TEST01",
            "MSCU1234567",
            "40",
            "LOADED",
            "IMPORT",
            "GATE_IN",
            "GATEPASS_CREATED",
            null,
            null,
            DateTimeOffset.UtcNow);
        gatePassRepo.SavedPasses.Add(pass);

        var handler = new CreateGateEventHandler(visitRepo, deviceRepo, gatePassRepo, uow, storage, context);

        var command = new CreateGateEventCommand(
            VisitId: "VISIT-001",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("MSCU1234567", 0.98m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        // Act
        var response = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.True(response.IsGatePassCreated);
        Assert.Null(response.AlertStatus);
        Assert.Null(response.AlertMessage);
        Assert.True(pass.IsDeleted);
        Assert.True(uow.Saved);

        var savedVisit = Assert.Single(visitRepo.Visits);
        var savedEvent = Assert.Single(savedVisit.Events);
        Assert.True(savedEvent.IsGatePassCreated);
        var savedContainer = Assert.Single(savedEvent.Containers);
        Assert.True(savedContainer.IsGatePassCreated);
    }

    [Fact]
    public async Task WhenContainerHasNoMatchingGatePass_SetsIsGatePassCreatedFalse_AndReturnsAlert_WhilePersisting()
    {
        // Arrange
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo(); // No passes in DB
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var handler = new CreateGateEventHandler(visitRepo, deviceRepo, gatePassRepo, uow, storage, context);

        var command = new CreateGateEventCommand(
            VisitId: "VISIT-002",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("TGHU9999999", 0.95m, "20", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        // Act
        var response = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.False(response.IsGatePassCreated);
        Assert.Equal("ALERT_NO_GATE_PASS", response.AlertStatus);
        Assert.Contains("TGHU9999999", response.AlertMessage);
        Assert.True(uow.Saved, "Record must still be persisted even when gate pass is missing");

        var savedVisit = Assert.Single(visitRepo.Visits);
        var savedEvent = Assert.Single(savedVisit.Events);
        Assert.False(savedEvent.IsGatePassCreated);
        var savedContainer = Assert.Single(savedEvent.Containers);
        Assert.False(savedContainer.IsGatePassCreated);
    }

    [Fact]
    public async Task WhenGatePassIsAlreadyConsumed_IsIgnored_AndTreatedAsMissing()
    {
        // Arrange
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var pass = GatePass.Create(
            _clientId,
            _siteId,
            "GP-2026-TEST02",
            "MSCU1234567",
            "40",
            "LOADED",
            "IMPORT",
            "GATE_IN",
            "GATEPASS_CREATED",
            null,
            null,
            DateTimeOffset.UtcNow);
        pass.MarkAsConsumed(DateTimeOffset.UtcNow.AddMinutes(-10)); // Already deleted/consumed
        gatePassRepo.SavedPasses.Add(pass);

        var handler = new CreateGateEventHandler(visitRepo, deviceRepo, gatePassRepo, uow, storage, context);

        var command = new CreateGateEventCommand(
            VisitId: "VISIT-003",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("MSCU1234567", 0.98m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        // Act
        var response = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.False(response.IsGatePassCreated);
        Assert.Equal("ALERT_NO_GATE_PASS", response.AlertStatus);
    }

    [Fact]
    public async Task MultiContainer_OneMatchedOneMissing_TriggersOverallAlert_WithIndividualFlags()
    {
        // Arrange
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        // Only CONTAINER1 has a pass
        var pass = GatePass.Create(
            _clientId,
            _siteId,
            "GP-CONT-01",
            "CONTAINER1",
            "20",
            "LOADED",
            "IMPORT",
            "GATE_IN",
            "GATEPASS_CREATED",
            null,
            null,
            DateTimeOffset.UtcNow);
        gatePassRepo.SavedPasses.Add(pass);

        var handler = new CreateGateEventHandler(visitRepo, deviceRepo, gatePassRepo, uow, storage, context);

        var command = new CreateGateEventCommand(
            VisitId: "VISIT-MULTI-01",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [
                new ContainerInput("CONTAINER1", 0.98m, "20", "FRONT", []),
                new ContainerInput("CONTAINER2", 0.95m, "20", "REAR", [])
            ],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        // Act
        var response = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.False(response.IsGatePassCreated); // Overall is false because CONTAINER2 is missing
        Assert.Equal("ALERT_NO_GATE_PASS", response.AlertStatus);
        Assert.Contains("CONTAINER2", response.AlertMessage);
        Assert.True(pass.IsDeleted);

        Assert.NotNull(response.ContainerStatuses);
        Assert.Equal(2, response.ContainerStatuses.Count);
        Assert.True(response.ContainerStatuses.First(c => c.ContainerNumber == "CONTAINER1").IsGatePassCreated);
        Assert.False(response.ContainerStatuses.First(c => c.ContainerNumber == "CONTAINER2").IsGatePassCreated);
    }

    [Fact]
    public async Task WhenExactMatchNotFound_ButFuzzyMatchFoundWithDistance1_ReturnsAlertFuzzyMatchFound_WithSuggestionDetails()
    {
        // Arrange
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var pass = GatePass.Create(
            _clientId,
            _siteId,
            "GP-2026-FUZZY01",
            "MSCU1234560",
            "40",
            "LOADED",
            "IMPORT",
            "GATE_IN",
            "GATEPASS_CREATED",
            null,
            null,
            DateTimeOffset.UtcNow);
        gatePassRepo.SavedPasses.Add(pass);

        var handler = new CreateGateEventHandler(visitRepo, deviceRepo, gatePassRepo, uow, storage, context);

        // OCR misreads last digit '0' as letter 'O'
        var command = new CreateGateEventCommand(
            VisitId: "VISIT-FUZZY-01",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("MSCU123456O", 0.92m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        // Act
        var response = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.False(response.IsGatePassCreated);
        Assert.Equal("ALERT_FUZZY_MATCH_FOUND", response.AlertStatus);
        Assert.NotNull(response.AlertMessage);
        Assert.Contains("MSCU123456O", response.AlertMessage);
        Assert.Contains("MSCU1234560", response.AlertMessage);
        Assert.Contains("GP-2026-FUZZY01", response.AlertMessage);

        // Gate pass must NOT be marked as consumed yet
        Assert.False(pass.IsDeleted);

        // Verify suggestion details
        Assert.NotNull(response.Suggestions);
        var suggestion = Assert.Single(response.Suggestions);
        Assert.Equal("MSCU123456O", suggestion.OriginalOcrNumber);
        Assert.Equal("MSCU1234560", suggestion.SuggestedContainerNumber);
        Assert.Equal("GP-2026-FUZZY01", suggestion.GatePassNumber);
        Assert.Equal(pass.Id, suggestion.GatePassId);
        Assert.Equal(1, suggestion.EditDistance);
        Assert.True(suggestion.SimilarityPercentage >= 90m);

        // Container statuses must also carry suggestion
        Assert.NotNull(response.ContainerStatuses);
        var containerStatus = Assert.Single(response.ContainerStatuses);
        Assert.False(containerStatus.IsGatePassCreated);
        Assert.NotNull(containerStatus.Suggestion);
        Assert.Equal("MSCU1234560", containerStatus.Suggestion.SuggestedContainerNumber);

        // Record must still be persisted with is_gate_pass_created = false
        Assert.True(uow.Saved);
        var savedVisit = Assert.Single(visitRepo.Visits);
        var savedEvent = Assert.Single(savedVisit.Events);
        Assert.False(savedEvent.IsGatePassCreated);
        var savedContainer = Assert.Single(savedEvent.Containers);
        Assert.False(savedContainer.IsGatePassCreated);
    }

    [Fact]
    public async Task WhenExactMatchNotFound_AndDistanceGreaterThan1_ReturnsAlertNoGatePass_WithoutSuggestions()
    {
        // Arrange
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var pass = GatePass.Create(
            _clientId,
            _siteId,
            "GP-2026-DIFF01",
            "TGHU1111111",
            "40",
            "LOADED",
            "IMPORT",
            "GATE_IN",
            "GATEPASS_CREATED",
            null,
            null,
            DateTimeOffset.UtcNow);
        gatePassRepo.SavedPasses.Add(pass);

        var handler = new CreateGateEventHandler(visitRepo, deviceRepo, gatePassRepo, uow, storage, context);

        var command = new CreateGateEventCommand(
            VisitId: "VISIT-DIST2-01",
            EventType: "GATE_IN",
            DeviceId: "DEV-01",
            CapturedAt: DateTimeOffset.UtcNow,
            Containers: [new ContainerInput("TGHU9999999", 0.92m, "40", "A", [])], // Distance = 7
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        // Act
        var response = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.False(response.IsGatePassCreated);
        Assert.Equal("ALERT_NO_GATE_PASS", response.AlertStatus);
        Assert.Contains("TGHU9999999", response.AlertMessage);
        Assert.Empty(response.Suggestions ?? []);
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

    private sealed class FakeGatePassRepo : IGatePassRepository
    {
        public List<GatePass> SavedPasses { get; } = [];

        public Task<GatePass?> GetByGatePassNumberAsync(Guid clientId, Guid siteId, string gatePassNumber, CancellationToken ct) =>
            Task.FromResult(SavedPasses.FirstOrDefault(x =>
                x.ClientId == clientId && x.SiteId == siteId &&
                string.Equals(x.GatePassNumber, gatePassNumber, StringComparison.OrdinalIgnoreCase)));

        public Task<GatePass?> GetByGatePassNumberAsync(string gatePassNumber, CancellationToken ct) =>
            Task.FromResult(SavedPasses.FirstOrDefault(x =>
                string.Equals(x.GatePassNumber, gatePassNumber, StringComparison.OrdinalIgnoreCase)));

        public Task<GatePass?> FindActiveByContainerAsync(Guid clientId, Guid siteId, string containerNumber, string gateType, CancellationToken ct) =>
            Task.FromResult(SavedPasses.FirstOrDefault(x =>
                x.ClientId == clientId && x.SiteId == siteId &&
                string.Equals(x.ContainerNumber, containerNumber, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.GateType, gateType, StringComparison.OrdinalIgnoreCase) &&
                (x.IsDeleted == null || x.IsDeleted == false) &&
                x.Status != "GATEPASS_CANCELLED"));

        public Task<IReadOnlyList<GatePass>> GetActivePassesForSiteAsync(Guid clientId, Guid siteId, string gateType, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GatePass>>(SavedPasses.Where(x =>
                x.ClientId == clientId && x.SiteId == siteId &&
                string.Equals(x.GateType, gateType, StringComparison.OrdinalIgnoreCase) &&
                (x.IsDeleted == null || x.IsDeleted == false) &&
                x.Status != "GATEPASS_CANCELLED").ToList());

        public Task<PagedResult<GatePassListItemDto>> SearchAsync(Guid clientId, Guid siteId, GatePassSearchCriteria criteria, CancellationToken ct) =>
            Task.FromResult(new PagedResult<GatePassListItemDto>([], 1, 10, 0));

        public void Add(GatePass gatePass) => SavedPasses.Add(gatePass);
        public void Remove(GatePass gatePass) => SavedPasses.Remove(gatePass);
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

    private sealed class FakeContextAccessor : IRequestContextAccessor
    {
        private readonly RequestContext _context;

        public FakeContextAccessor(Guid clientId, Guid siteId, Guid userId)
        {
            _context = new RequestContext(userId, clientId, siteId);
        }

        public RequestContext Context => _context;

        public RequestContext GetRequiredContext(string permission) => _context;

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string requiredPermission) =>
            [_context];
    }

    [Fact]
    public async Task GateHandlers_WhenSaved_NotifyRealtimeSubscribers()
    {
        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(_clientId, _siteId, "DEV-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);
        var notifier = new CapturingGateNotifier();
        var provider = new SingleNotifierProvider(notifier);

        var pass = GatePass.Create(
            _clientId,
            _siteId,
            "GP-2026-RT01",
            "MSCU1234560",
            "40",
            "LOADED",
            "IMPORT",
            "GATE_IN",
            "GATEPASS_CREATED",
            null,
            null,
            DateTimeOffset.UtcNow);
        gatePassRepo.SavedPasses.Add(pass);

        var createHandler = new CreateGateEventHandler(visitRepo, deviceRepo, gatePassRepo, uow, storage, context, provider);
        var createResp = await createHandler.Handle(
            new CreateGateEventCommand(
                VisitId: "VISIT-RT-01",
                EventType: "GATE_IN",
                DeviceId: "DEV-01",
                CapturedAt: DateTimeOffset.UtcNow,
                Containers: [new ContainerInput("MSCU123456O", 0.91m, "40", "A", [])],
                Truck: new TruckInput("MH12RT1234"),
                Driver: null),
            CancellationToken.None);

        var createdNote = Assert.Single(notifier.Notifications);
        Assert.Equal("GATE_IN_CREATED", createdNote.Kind);
        Assert.Equal(_clientId, createdNote.ClientId);
        Assert.Equal(_siteId, createdNote.SiteId);
        Assert.Equal("VISIT-RT-01", createdNote.VisitId);
        Assert.Equal(createResp.EventId, createdNote.EventId);

        var correctHandler = new CorrectGateEventContainerHandler(visitRepo, gatePassRepo, uow, context, provider);
        await correctHandler.Handle(
            new CorrectGateEventContainerCommand(createResp.EventId, "MSCU123456O", "MSCU1234560"),
            CancellationToken.None);

        Assert.Equal(2, notifier.Notifications.Count);
        Assert.Equal("GATE_CONTAINER_CORRECTED", notifier.Notifications[1].Kind);
        Assert.Equal("MSCU1234560", notifier.Notifications[1].ContainerNumber);
    }

    private sealed class SingleNotifierProvider(CFS.Gate.Application.Abstractions.Services.IGateEventNotifier notifier) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(CFS.Gate.Application.Abstractions.Services.IGateEventNotifier) ? notifier : null;
    }

    private sealed class CapturingGateNotifier : CFS.Gate.Application.Abstractions.Services.IGateEventNotifier
    {
        public List<CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto> Notifications { get; } = [];

        public Task NotifyGateEventChangedAsync(
            CFS.Gate.Application.Abstractions.Services.GateEventNotificationDto notification,
            CancellationToken ct = default)
        {
            Notifications.Add(notification);
            return Task.CompletedTask;
        }
    }
}
