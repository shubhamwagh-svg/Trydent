using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;
using CFS.Gate.Application.GateEvents.Command;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Reports.Dto;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Infrastructure.Data;
using CFS.Gate.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CFS.Gate.Test.Features.GateEvents;

public sealed class GateOutInventoryLocationTests
{
    private const string GateConnectionString =
        "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_gate;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    [Fact]
    public void InventoryContainer_GateOut_SetsGateOutLocationAndClearsYardSlot()
    {
        var now = DateTimeOffset.UtcNow;
        var container = InventoryContainer.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "MSCU1234567",
            "40' HC",
            "MSC",
            "Full",
            "Import",
            "In Yard",
            "B",
            "20",
            "H",
            "3",
            "Customer",
            "BKG-01",
            24000,
            "SL-01",
            false,
            now.AddHours(-2));

        var outAt = now;
        container.GateOut(outAt);

        Assert.Equal("Gate Out", container.CurrentLocation);
        Assert.Equal("Gate Out", container.YardStatus);
        Assert.Equal("Gate-Out", container.Status);
        Assert.Equal(outAt, container.GateOutAt);
        Assert.Null(container.Block);
        Assert.Null(container.Row);
        Assert.Null(container.Bay);
        Assert.Null(container.Tier);
    }

    [Fact]
    public async Task CreateGateEventHandler_GateOut_MarksInventoryContainersAndReleasesYardOpsPlacements()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var visitRepo = new FakeVisitRepo();
        var deviceRepo = new FakeDeviceRepo(clientId, siteId, "GATE-OUT-01");
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var storage = new FakeImageStorage();
        var context = new FakeContextAccessor(clientId, siteId, userId);
        var inventoryRepo = new SpyInventoryRepo();
        var yardReader = new SpyYardTaskLocationReader();
        var sp = new FakeServiceProvider(inventoryRepo, yardReader);

        var handler = new CreateGateEventHandler(visitRepo, deviceRepo, gatePassRepo, uow, storage, context, sp);

        var cmd = new CreateGateEventCommand(
            VisitId: "VISIT-OUT-01",
            EventType: "GATE_OUT",
            DeviceId: "GATE-OUT-01",
            CapturedAt: now,
            Containers: [new ContainerInput("MSCU1234567", 0.99m, "40", "A", [])],
            Truck: new TruckInput("MH12AB1234"),
            Driver: null);

        var result = await handler.Handle(cmd, CancellationToken.None);

        Assert.Equal("GATE_OUT", result.EventType);
        Assert.Single(inventoryRepo.MarkedCalls);
        var invCall = inventoryRepo.MarkedCalls[0];
        Assert.Equal(clientId, invCall.ClientId);
        Assert.Equal(siteId, invCall.SiteId);
        Assert.Equal(["MSCU1234567"], invCall.Containers);
        Assert.Equal(now, invCall.GateOutAt);

        Assert.Single(yardReader.ReleaseCalls);
        var relCall = yardReader.ReleaseCalls[0];
        Assert.Equal(["MSCU1234567"], relCall.Containers);
        Assert.Equal("VISIT-OUT-01", relCall.VisitNumber);
    }

    [Fact]
    public async Task CorrectGateEventContainerHandler_GateOut_MarksCorrectedContainerAsGateOut()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var visitRepo = new FakeVisitRepo();
        var gatePassRepo = new FakeGatePassRepo();
        var uow = new FakeUnitOfWork();
        var context = new FakeContextAccessor(clientId, siteId, userId);
        var inventoryRepo = new SpyInventoryRepo();
        var yardReader = new SpyYardTaskLocationReader();
        var sp = new FakeServiceProvider(inventoryRepo, yardReader);

        var visit = Visit.Create(clientId, siteId, "VISIT-OUT-CORR", "MSCU123456O", 0.90m, "40", "MH12AB1234", null, null, null, now);
        var gateEvent = visit.AddEvent(GateEventType.GateOut, "SRC-OUT-CORR", "GATE-OUT-01", now, userId, "MSCU123456O", 0.90m, "40", "MH12AB1234", null, now);
        gateEvent.AddContainer("MSCU123456O", 0.90m, "40", "A", now, false);
        visit.AddContainer("MSCU123456O", 0.90m, "40", "A", now);
        visitRepo.Visits.Add(visit);

        var handler = new CorrectGateEventContainerHandler(visitRepo, gatePassRepo, uow, context, sp);
        await handler.Handle(new CorrectGateEventContainerCommand(gateEvent.Id, "MSCU123456O", "MSCU1234560", null, "OCR fix"), CancellationToken.None);

        Assert.Single(inventoryRepo.MarkedCalls);
        Assert.Equal(["MSCU1234560"], inventoryRepo.MarkedCalls[0].Containers);
        Assert.Single(yardReader.ReleaseCalls);
        Assert.Equal(["MSCU1234560"], yardReader.ReleaseCalls[0].Containers);
    }

    [Fact]
    public async Task InventoryRepository_MarkContainersGatedOutAsync_UpdatesDbRecordAndSearchResult()
    {
        var options = new DbContextOptionsBuilder<GateDbContext>()
            .UseNpgsql(GateConnectionString)
            .Options;

        await using var db = new GateDbContext(options);
        try
        {
            if (!await db.Database.CanConnectAsync()) return;
        }
        catch
        {
            return;
        }

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var containerNo = "GOUT" + Random.Shared.Next(1000000, 9999999);

        var entity = InventoryContainer.Create(
            clientId,
            siteId,
            containerNo,
            "40' HC",
            "MSK",
            "Full",
            "Import",
            "In Yard",
            "B",
            "20",
            "H",
            "3",
            "Test Co",
            "BKG-GOUT",
            25000,
            "SL-GOUT",
            false,
            now.AddHours(-4));

        await db.InventoryContainers.AddAsync(entity);
        await db.SaveChangesAsync(CancellationToken.None);

        try
        {
            var repo = new InventoryRepository(db, NullLogger<InventoryRepository>.Instance);
            var outAt = now;

            await repo.MarkContainersGatedOutAsync(clientId, siteId, [containerNo], outAt, "SRC-GOUT-1", "test-actor", CancellationToken.None);

            db.ChangeTracker.Clear();
            var reloaded = await db.InventoryContainers.AsNoTracking().FirstAsync(x => x.Id == entity.Id);
            Assert.Equal("Gate Out", reloaded.CurrentLocation);
            Assert.Equal("Gate Out", reloaded.YardStatus);
            Assert.Equal("Gate-Out", reloaded.Status);
            Assert.NotNull(reloaded.GateOutAt);
            Assert.Null(reloaded.Block);
            Assert.Null(reloaded.Row);
            Assert.Null(reloaded.Bay);
            Assert.Null(reloaded.Tier);

            var audit = await db.InventoryAudits.AsNoTracking()
                .FirstOrDefaultAsync(x => x.ClientId == clientId && x.SiteId == siteId && x.ContainerNo == containerNo && x.Action == "GateOut");
            Assert.NotNull(audit);
            Assert.Contains("B-20-H-3", audit!.Text);

            var search = await repo.SearchContainersAsync(
                clientId,
                siteId,
                Guid.Empty,
                new InventorySearchCriteria(Page: 1, PageSize: 20),
                CancellationToken.None);

            var dto = Assert.Single(search.Items);
            Assert.Equal("Gate Out", dto.CurrentLocation);
            Assert.Equal("Gate Out", dto.YardStatus);
            Assert.Null(dto.YardSlot);
        }
        finally
        {
            db.ChangeTracker.Clear();
            var audits = await db.InventoryAudits.Where(x => x.ClientId == clientId && x.SiteId == siteId).ToListAsync();
            db.InventoryAudits.RemoveRange(audits);
            var containers = await db.InventoryContainers.Where(x => x.ClientId == clientId && x.SiteId == siteId).ToListAsync();
            db.InventoryContainers.RemoveRange(containers);
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    private sealed class SpyInventoryRepo : IInventoryRepository
    {
        public List<(Guid ClientId, Guid SiteId, string[] Containers, DateTimeOffset GateOutAt, string SourceEventId)> MarkedCalls { get; } = [];

        public Task MarkContainersGatedOutAsync(
            Guid clientId,
            Guid siteId,
            IReadOnlyCollection<string> containerNumbers,
            DateTimeOffset gateOutAt,
            string sourceEventId,
            string actorName,
            CancellationToken ct)
        {
            MarkedCalls.Add((clientId, siteId, containerNumbers.ToArray(), gateOutAt, sourceEventId));
            return Task.CompletedTask;
        }

        public Task<(string Type, string Ref)?> GetFirstActiveHoldAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) =>
            Task.FromResult<(string Type, string Ref)?>(null);

        public Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(Guid clientId, Guid siteId, Guid currentUserId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotSupportedException();
        public Task<InventoryContainerDetailDto?> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, Guid currentUserId, CancellationToken ct) => throw new NotSupportedException();
        public Task<InventorySummaryDto> GetSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotSupportedException();
        public Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(Guid clientId, Guid siteId, string? location, int top, string? cargoType, string? hazardous, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotSupportedException();
        public Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, bool? inYardOnly, CancellationToken ct) => throw new NotSupportedException();
        public Task<InventoryLookupsDto> GetLookupsAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContainerMoveResultDto> MoveContainerAsync(Guid clientId, Guid siteId, string containerNo, MoveContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ContainerHoldDto>> GetHoldsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContainerHoldDto> CreateHoldAsync(Guid clientId, Guid siteId, string containerNo, CreateHoldRequestDto request, string actorName, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContainerHoldDto> ReleaseHoldAsync(Guid clientId, Guid siteId, Guid holdId, string actorName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ContainerDocumentDto>> GetDocumentsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContainerDocumentDto> UploadDocumentAsync(Guid clientId, Guid siteId, string containerNo, string type, string fileName, string contentType, long sizeBytes, byte[] fileBytes, string actorName, CancellationToken ct) => throw new NotSupportedException();
        public Task<DocumentFileResultDto?> GetDocumentFileAsync(Guid clientId, Guid siteId, Guid documentId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> DeleteDocumentAsync(Guid clientId, Guid siteId, Guid documentId, string actorName, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContainerCustomsDto> GetCustomsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ContainerPhotoDto>> GetPhotosAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ContainerAlertDto>> GetAlertsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ContainerAuditDto>> GetAuditAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotSupportedException();
        public Task<DwellSummaryDto> GetDwellSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? at, int compareDays, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<DwellAgingItemDto>> GetDwellAgingAsync(Guid clientId, Guid siteId, int minDays, int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<DwellHeatmapItemDto>> GetDwellHeatmapAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotSupportedException();
        public Task<InventoryContainerDto> AddContainerAsync(Guid clientId, Guid siteId, AddContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> SetContainerStarAsync(Guid clientId, Guid siteId, Guid userId, string containerNo, bool starred, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<SavedFilterDto>> GetSavedFiltersAsync(Guid clientId, Guid siteId, Guid userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<SavedFilterDto> CreateSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, CreateSavedFilterRequestDto request, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> DeleteSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, Guid filterId, CancellationToken ct) => throw new NotSupportedException();
        public Task<byte[]> ExportContainersCsvAsync(Guid clientId, Guid siteId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class SpyYardTaskLocationReader : IYardTaskLocationReader
    {
        public List<(string[] Containers, string? VisitNumber, DateTimeOffset ReleasedAt)> ReleaseCalls { get; } = [];

        public Task<Dictionary<string, ContainerTaskLocationInfo>> GetLatestTaskLocationsAsync(Guid clientId, Guid siteId, IReadOnlyCollection<string>? containerNumbers, CancellationToken ct) =>
            Task.FromResult(new Dictionary<string, ContainerTaskLocationInfo>());

        public Task ReleasePlacementsOnGateOutAsync(Guid clientId, Guid siteId, IReadOnlyCollection<string> containerNumbers, DateTimeOffset releasedAt, string? eventId, CancellationToken ct, string? visitNumber = null)
        {
            ReleaseCalls.Add((containerNumbers.ToArray(), visitNumber, releasedAt));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeServiceProvider(IInventoryRepository inventory, IYardTaskLocationReader yardReader) : IServiceProvider
    {
        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IInventoryRepository)) return inventory;
            if (serviceType == typeof(IYardTaskLocationReader)) return yardReader;
            return null;
        }
    }

    private sealed class FakeVisitRepo : IVisitRepository
    {
        public List<Visit> Visits { get; } = [];
        public Task<Visit?> GetForUpdateAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken ct) =>
            Task.FromResult(Visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.VisitNumber == visitNumber));
        public Task<Visit?> GetVisitByEventIdAsync(Guid clientId, Guid siteId, Guid eventId, CancellationToken ct) =>
            Task.FromResult(Visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.Events.Any(e => e.Id == eventId)));
        public Task<GateEvent?> GetEventAsync(Guid clientId, Guid siteId, string visitNumber, GateEventType eventType, CancellationToken ct) =>
            Task.FromResult(Visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.VisitNumber == visitNumber)?.Events.FirstOrDefault(e => e.EventType == eventType));
        public Task<GateEvent?> GetEventBySourceIdAsync(Guid clientId, Guid siteId, string sourceEventId, CancellationToken ct) =>
            Task.FromResult(Visits.SelectMany(v => v.Events).FirstOrDefault(e => e.ClientId == clientId && e.SiteId == siteId && e.SourceEventId == sourceEventId));
        public Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken ct) => Task.FromResult<VisitDetailsDto?>(null);
        public Task<PagedResult<VisitListItemDto>> SearchAsync(Guid clientId, Guid siteId, VisitSearchCriteria criteria, CancellationToken ct) => Task.FromResult(new PagedResult<VisitListItemDto>([], 0, 1, 10));
        public Task<PagedResult<GateMovementReportItemDto>> GetMovementReportAsync(Guid clientId, Guid siteId, GateMovementReportCriteria criteria, CancellationToken ct) => Task.FromResult(new PagedResult<GateMovementReportItemDto>([], 0, 1, 10));
        public Task<StoredImageDto?> GetImageAsync(Guid clientId, Guid siteId, string visitNumber, Guid imageId, CancellationToken ct) => Task.FromResult<StoredImageDto?>(null);
        public Task<GateCountsDto> GetGateCountsAsync(Guid clientId, Guid siteId, Guid userId, DateTimeOffset? targetDate, bool filterByUser, CancellationToken ct) =>
            Task.FromResult(new GateCountsDto(clientId, siteId, userId, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
        public void Add(Visit visit) => Visits.Add(visit);
    }

    private sealed class FakeDeviceRepo(Guid clientId, Guid siteId, string deviceId) : IGateDeviceRepository
    {
        private readonly GateDevice _device = GateDevice.Create(clientId, siteId, deviceId, "Gate Out Camera", DateTimeOffset.UtcNow);
        public Task<GateDevice?> GetAsync(Guid clientIdArg, Guid siteIdArg, string deviceIdArg, CancellationToken ct) => Task.FromResult<GateDevice?>(_device);
        public Task<IReadOnlyList<GateDevice>> FindByDeviceIdAsync(Guid clientIdArg, IReadOnlyCollection<Guid> siteIds, string deviceIdArg, CancellationToken ct) => Task.FromResult<IReadOnlyList<GateDevice>>([_device]);
        public Task<IReadOnlyList<GateDevice>> ListAsync(Guid clientIdArg, Guid siteIdArg, CancellationToken ct) => Task.FromResult<IReadOnlyList<GateDevice>>([_device]);
        public void Add(GateDevice device) { }
    }

    private sealed class FakeGatePassRepo : IGatePassRepository
    {
        public Task<GatePass?> GetByGatePassNumberAsync(Guid clientId, Guid siteId, string gatePassNumber, CancellationToken ct) => Task.FromResult<GatePass?>(null);
        public Task<GatePass?> GetByGatePassNumberAsync(string gatePassNumber, CancellationToken ct) => Task.FromResult<GatePass?>(null);
        public Task<GatePass?> FindActiveByContainerAsync(Guid clientId, Guid siteId, string containerNumber, string gateType, CancellationToken ct) => Task.FromResult<GatePass?>(null);
        public Task<IReadOnlyList<GatePass>> GetActivePassesForSiteAsync(Guid clientId, Guid siteId, string gateType, CancellationToken ct) => Task.FromResult<IReadOnlyList<GatePass>>([]);
        public Task<PagedResult<GatePassListItemDto>> SearchAsync(Guid clientId, Guid siteId, GatePassSearchCriteria criteria, CancellationToken ct) => Task.FromResult(new PagedResult<GatePassListItemDto>([], 1, 10, 0));
        public void Add(GatePass gatePass) { }
        public void Remove(GatePass gatePass) { }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct) => Task.FromResult(1);
        public void ClearTracking() { }
    }

    private sealed class FakeImageStorage : IImageStorage
    {
        public Task<StoredImageUpload> UploadAsync(ImageUploadRequest request, CancellationToken ct) =>
            Task.FromResult(new StoredImageUpload("k", "https://local/k.jpg", "image/jpeg", 10, 10, 10, new byte[32]));
        public Task DeleteAsync(string storageKey, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeContextAccessor(Guid clientId, Guid siteId, Guid userId) : IRequestContextAccessor
    {
        private readonly RequestContext _ctx = new(userId, clientId, siteId);
        public RequestContext Context => _ctx;
        public RequestContext GetRequiredContext(string permission) => _ctx;
        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string requiredPermission) => [_ctx];
        public string GetUserName() => "gate-operator";
    }
}
