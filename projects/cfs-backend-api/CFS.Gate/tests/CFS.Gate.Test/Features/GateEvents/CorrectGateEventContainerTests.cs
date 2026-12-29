using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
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

public sealed class CorrectGateEventContainerTests
{
    private readonly Guid _clientId = Guid.NewGuid();
    private readonly Guid _siteId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    [Fact]
    public async Task WhenFuzzySuggestionAccepted_UpdatesContainerNumber_SetsIsGatePassCreatedTrue_AndConsumesGatePass()
    {
        // Arrange
        var visitRepo = new FakeVisitRepo();
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(
            _clientId,
            _siteId,
            "VISIT-001",
            "MSCU123456O",
            0.92m,
            "40",
            "MH12AB1234",
            null,
            null,
            null,
            now);

        var gateEvent = visit.AddEvent(
            GateEventType.GateIn,
            "SOURCE-001",
            "DEV-01",
            now,
            _userId,
            "MSCU123456O",
            0.92m,
            "40",
            "MH12AB1234",
            null,
            now);

        var eventContainer = gateEvent.AddContainer(
            "MSCU123456O",
            0.92m,
            "40",
            "A",
            now,
            isGatePassCreated: false);

        visit.AddContainer("MSCU123456O", 0.92m, "40", "A", now);
        visitRepo.Visits.Add(visit);

        // Active pass with the correct container number exists in DB
        var activePass = GatePass.Create(
            _clientId,
            _siteId,
            "GP-SAR-2026-00992",
            "MSCU1234560",
            "40",
            "LOADED",
            "IMPORT",
            "GATE_IN",
            "GATEPASS_CREATED",
            null,
            null,
            now);
        gatePassRepo.SavedPasses.Add(activePass);

        var handler = new CorrectGateEventContainerHandler(visitRepo, gatePassRepo, uow, context);

        var command = new CorrectGateEventContainerCommand(
            EventId: gateEvent.Id,
            OriginalContainerNumber: "MSCU123456O",
            CorrectedContainerNumber: "MSCU1234560",
            GatePassNumber: "GP-SAR-2026-00992",
            Remarks: "Confirmed fuzzy suggestion");

        // Act
        var response = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Equal("CORRECTED_AND_VERIFIED", response.Status);
        Assert.True(response.IsGatePassCreated);
        Assert.Equal("GP-SAR-2026-00992", response.MatchedGatePassNumber);
        Assert.Equal("MSCU123456O", response.OriginalContainerNumber);
        Assert.Equal("MSCU1234560", response.CorrectedContainerNumber);

        // Verify GatePass was marked as consumed
        Assert.True(activePass.IsDeleted);

        // Verify EventContainer was updated and raw OCR was captured
        Assert.Equal("MSCU1234560", eventContainer.DetectedContainerNumber);
        Assert.Equal("MSCU123456O", eventContainer.RawOcrContainerNumber);
        Assert.True(eventContainer.IsGatePassCreated);

        // Verify GateEvent was updated
        Assert.Equal("MSCU1234560", gateEvent.DetectedContainerNumber);
        Assert.Equal("MSCU123456O", gateEvent.RawOcrContainerNumber);
        Assert.True(gateEvent.IsGatePassCreated);

        // Verify Visit was updated
        Assert.Equal("MSCU1234560", visit.ContainerNumber);
        var visitContainer = Assert.Single(visit.Containers);
        Assert.Equal("MSCU1234560", visitContainer.ContainerNumber);

        Assert.True(uow.Saved);
    }

    [Fact]
    public async Task WhenCorrectedWithoutMatchingGatePass_UpdatesContainerNumber_SetsIsGatePassCreatedFalse()
    {
        // Arrange
        var visitRepo = new FakeVisitRepo();
        var gatePassRepo = new FakeGatePassRepo(); // No passes in DB
        var uow = new FakeUnitOfWork();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(
            _clientId,
            _siteId,
            "VISIT-002",
            "OLD1234567",
            0.90m,
            "20",
            "MH12AB1234",
            null,
            null,
            null,
            now);

        var gateEvent = visit.AddEvent(
            GateEventType.GateIn,
            "SOURCE-002",
            "DEV-01",
            now,
            _userId,
            "OLD1234567",
            0.90m,
            "20",
            "MH12AB1234",
            null,
            now);

        var eventContainer = gateEvent.AddContainer(
            "OLD1234567",
            0.90m,
            "20",
            "A",
            now,
            isGatePassCreated: false);

        visit.AddContainer("OLD1234567", 0.90m, "20", "A", now);
        visitRepo.Visits.Add(visit);

        var handler = new CorrectGateEventContainerHandler(visitRepo, gatePassRepo, uow, context);

        var command = new CorrectGateEventContainerCommand(
            EventId: gateEvent.Id,
            OriginalContainerNumber: "OLD1234567",
            CorrectedContainerNumber: "NEW7654321");

        // Act
        var response = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Equal("CORRECTED_WITHOUT_GATE_PASS", response.Status);
        Assert.False(response.IsGatePassCreated);
        Assert.Null(response.MatchedGatePassNumber);
        Assert.Equal("NEW7654321", response.CorrectedContainerNumber);

        Assert.Equal("NEW7654321", eventContainer.DetectedContainerNumber);
        Assert.Equal("OLD1234567", eventContainer.RawOcrContainerNumber);
        Assert.False(eventContainer.IsGatePassCreated);
        Assert.False(gateEvent.IsGatePassCreated);
        Assert.Equal("NEW7654321", visit.ContainerNumber);

        Assert.True(uow.Saved);
    }

    [Fact]
    public async Task WhenEventNotFound_ThrowsNotFoundException()
    {
        var visitRepo = new FakeVisitRepo();
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var handler = new CorrectGateEventContainerHandler(visitRepo, gatePassRepo, uow, context);

        var command = new CorrectGateEventContainerCommand(
            EventId: Guid.NewGuid(),
            OriginalContainerNumber: "MSCU1234567",
            CorrectedContainerNumber: "MSCU1234560");

        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public async Task WhenOriginalContainerNotFoundOnEvent_ThrowsConflictException()
    {
        var visitRepo = new FakeVisitRepo();
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var context = new FakeContextAccessor(_clientId, _siteId, _userId);

        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(_clientId, _siteId, "VISIT-003", "MSCU1111111", null, null, "TRK-1", null, null, null, now);
        var gateEvent = visit.AddEvent(GateEventType.GateIn, "SRC-1", "DEV-1", now, _userId, "MSCU1111111", null, null, "TRK-1", null, now);
        gateEvent.AddContainer("MSCU1111111", null, null, null, now, false);
        visitRepo.Visits.Add(visit);

        var handler = new CorrectGateEventContainerHandler(visitRepo, gatePassRepo, uow, context);

        var command = new CorrectGateEventContainerCommand(
            EventId: gateEvent.Id,
            OriginalContainerNumber: "NON_EXISTENT_CONTAINER",
            CorrectedContainerNumber: "MSCU2222222");

        await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(command, CancellationToken.None));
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

    private sealed class FakeContextAccessor : IRequestContextAccessor
    {
        private readonly RequestContext _context;

        public FakeContextAccessor(Guid clientId, Guid siteId, Guid userId)
        {
            _context = new RequestContext(userId, clientId, siteId);
        }

        public RequestContext Context => _context;
        public RequestContext GetRequiredContext(string permission) => _context;
        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string requiredPermission) => [_context];
    }
}
