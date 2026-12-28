using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class InventoryCountsTests
{
    private readonly Guid _clientId = Guid.NewGuid();
    private readonly Guid _siteId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    [Fact]
    public async Task Handle_ExtractsContextAndCallsRepositoryWithExpectedParameters()
    {
        var repo = new MockInventoryRepo();
        var contextAccessor = new MockContextAccessor(new RequestContext(_userId, _clientId, _siteId));
        var handler = new GetInventoryTypeCargoCountsHandler(repo, contextAccessor);

        var from = DateTimeOffset.UtcNow.AddDays(-7);
        var to = DateTimeOffset.UtcNow;
        var query = new GetInventoryTypeCargoCountsQuery(From: from, To: to, InYardOnly: true);

        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Equal(GatePermissions.InventoryRead, contextAccessor.LastRequestedPermission);
        Assert.Equal(_clientId, repo.LastClientId);
        Assert.Equal(_siteId, repo.LastSiteId);
        Assert.Equal(from, repo.LastFrom);
        Assert.Equal(to, repo.LastTo);
        Assert.True(repo.LastInYardOnly);

        Assert.Equal(100, result.TotalContainers);
        Assert.Equal(40, result.ByCargo.Import);
        Assert.Equal(30, result.ByCargo.Export);
        Assert.Equal(20, result.ByCargo.Empty);
        Assert.Equal(10, result.ByCargo.Hazardous);
        Assert.Equal(100, result.ByCargo.Total);

        Assert.Equal(100, result.ByType.Total);
        Assert.Equal(50, result.ByType.Dry.Count);
        Assert.Equal(50.0, result.ByType.Dry.Percentage);
        Assert.Equal(20, result.ByType.Reefer.Count);
        Assert.Equal(20.0, result.ByType.Reefer.Percentage);
        Assert.Equal(10, result.ByType.OpenTop.Count);
        Assert.Equal(5, result.ByType.Flatbed.Count);
        Assert.Equal(4, result.ByType.SideDump.Count);
        Assert.Equal(3, result.ByType.Curtainside.Count);
        Assert.Equal(3, result.ByType.Livestock.Count);
        Assert.Equal(3, result.ByType.Tanker.Count);
        Assert.Equal(2, result.ByType.Hopper.Count);
        Assert.Equal(2.0, result.ByType.Hopper.Percentage);
    }

    [Fact]
    public void Response_Serialization_MatchesExpectedJsonStructureWithoutDuplicates()
    {
        var cargoBreakdown = new InventoryCargoBreakdownDto(
            Import: 40,
            Export: 30,
            Empty: 20,
            Hazardous: 10,
            Total: 100,
            Items:
            [
                new("Import", 40, 40.0),
                new("Export", 30, 30.0),
                new("Empty", 20, 20.0),
                new("Hazardous", 10, 10.0)
            ]);

        var typeItems = new List<InventoryTypeItemDto>
        {
            new("Dry", 50, 50.0),
            new("Reefer", 20, 20.0),
            new("Open Top", 10, 10.0),
            new("Flatbed", 5, 5.0),
            new("Side Dump", 4, 4.0),
            new("Curtainside", 3, 3.0),
            new("Livestock", 3, 3.0),
            new("Tanker", 3, 3.0),
            new("Hopper", 2, 2.0)
        };

        var typeBreakdown = new InventoryTypeBreakdownDto(
            Total: 100,
            Reefer: new(20, 20.0),
            Dry: new(50, 50.0),
            OpenTop: new(10, 10.0),
            Flatbed: new(5, 5.0),
            SideDump: new(4, 4.0),
            Curtainside: new(3, 3.0),
            Livestock: new(3, 3.0),
            Tanker: new(3, 3.0),
            Hopper: new(2, 2.0),
            Items: typeItems);

        var response = new InventoryTypeCargoCountsResponse(
            ClientId: _clientId,
            SiteId: _siteId,
            TotalContainers: 100,
            ByCargo: cargoBreakdown,
            ByType: typeBreakdown);

        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // Root properties
        Assert.True(root.TryGetProperty("clientId", out var clientIdProp));
        Assert.Equal(_clientId.ToString(), clientIdProp.GetString());
        Assert.True(root.TryGetProperty("siteId", out var siteIdProp));
        Assert.Equal(_siteId.ToString(), siteIdProp.GetString());
        Assert.True(root.TryGetProperty("totalContainers", out var totalProp));
        Assert.Equal(100, totalProp.GetInt32());

        // ByCargo
        Assert.True(root.TryGetProperty("byCargo", out var byCargo));
        Assert.Equal(40, byCargo.GetProperty("import").GetInt32());
        Assert.Equal(30, byCargo.GetProperty("export").GetInt32());
        Assert.Equal(20, byCargo.GetProperty("empty").GetInt32());
        Assert.Equal(10, byCargo.GetProperty("hazardous").GetInt32());
        Assert.Equal(100, byCargo.GetProperty("total").GetInt32());
        Assert.True(byCargo.TryGetProperty("items", out var cargoItems));
        Assert.Equal(4, cargoItems.GetArrayLength());

        // ByType
        Assert.True(root.TryGetProperty("byType", out var byType));
        Assert.Equal(100, byType.GetProperty("total").GetInt32());
        Assert.Equal(50, byType.GetProperty("dry").GetProperty("count").GetInt32());
        Assert.Equal(50.0, byType.GetProperty("dry").GetProperty("percentage").GetDouble());
        Assert.Equal(20, byType.GetProperty("reefer").GetProperty("count").GetInt32());
        Assert.Equal(20.0, byType.GetProperty("reefer").GetProperty("percentage").GetDouble());
        Assert.Equal(10, byType.GetProperty("openTop").GetProperty("count").GetInt32());
        Assert.Equal(5, byType.GetProperty("flatbed").GetProperty("count").GetInt32());
        Assert.Equal(4, byType.GetProperty("sideDump").GetProperty("count").GetInt32());
        Assert.Equal(3, byType.GetProperty("curtainside").GetProperty("count").GetInt32());
        Assert.Equal(3, byType.GetProperty("livestock").GetProperty("count").GetInt32());
        Assert.Equal(3, byType.GetProperty("tanker").GetProperty("count").GetInt32());
        Assert.Equal(2, byType.GetProperty("hopper").GetProperty("count").GetInt32());
        Assert.Equal(2.0, byType.GetProperty("hopper").GetProperty("percentage").GetDouble());

        // Verify NO duplicate "hoppe" in JSON
        Assert.False(byType.TryGetProperty("hoppe", out _));

        // Items list in ByType
        Assert.True(byType.TryGetProperty("items", out var typeItemsArr));
        Assert.Equal(9, typeItemsArr.GetArrayLength());
    }

    [Fact]
    public void BuildByLineSummary_GroupsByIsoSizeSortsByTotalAndBucketsOthers()
    {
        var now = DateTimeOffset.UtcNow;
        InventoryContainerDto MakeContainer(string no, string line, string iso) => new(
            Id: no,
            ContainerNo: no,
            SizeType: iso == "22G1" ? "20' GP" : iso == "L5G1" ? "45' HC" : "40' HC",
            IsoCode: iso,
            Line: line,
            FullEmpty: "Full",
            CargoType: "Import",
            Status: "Import",
            CurrentLocation: "In Yard",
            YardSlot: null,
            YardStatus: "In Yard",
            LastAction: "Gated In",
            GateInAt: now,
            GateOutAt: null,
            DaysInYard: 1,
            ActiveHolds: 0,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: "-",
            TareWeightKg: 2200,
            GrossWeightKg: 24500,
            CustomerName: "-",
            Cha: "-",
            BookingNo: "-",
            BoeNo: "-",
            CargoDescription: "General",
            Hazardous: false,
            Reefer: false,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: now);

        var containers = new List<InventoryContainerDto>
        {
            MakeContainer("MSCU1000001", "MSC", "22G1"),
            MakeContainer("MSCU1000002", "MSC", "42G1"),
            MakeContainer("MSCU1000003", "MSC", "45G1"),
            MakeContainer("MSCU1000004", "MSC", "L5G1"),
            MakeContainer("MAEU2000001", "MAERSK", "22G1"),
            MakeContainer("MAEU2000002", "MAERSK", "45G1"),
            MakeContainer("CMDU3000001", "CMA CGM", "22G1"),
            MakeContainer("HLCU4000001", "HAPAG-LLOYD", "L5G1")
        };

        var summary = CFS.Gate.Infrastructure.Repositories.InventoryRepository.BuildByLineSummary(containers, top: 2);

        Assert.Equal(8, summary.Total);
        Assert.Equal(3, summary.Items.Count);
        Assert.Equal("MSC", summary.Items[0].Line);
        Assert.Equal(4, summary.Items[0].Total);
        Assert.Equal(1, summary.Items[0].Size20);
        Assert.Equal(2, summary.Items[0].Size40);
        Assert.Equal(1, summary.Items[0].Size45);

        Assert.Equal("MAERSK", summary.Items[1].Line);
        Assert.Equal(2, summary.Items[1].Total);

        Assert.Equal("Others", summary.Items[2].Line);
        Assert.Equal(2, summary.Items[2].Total);
        Assert.Equal(1, summary.Items[2].Size20);
        Assert.Equal(0, summary.Items[2].Size40);
        Assert.Equal(1, summary.Items[2].Size45);
    }

    [Fact]
    public void InventorySummaryDto_SerializesHazardousBreakdownAndByLine()
    {
        var dto = new InventorySummaryDto(
            Total: 2140,
            ByCargo: new InventoryByCargoDto(
                Import: 900,
                Export: 700,
                Empty: 540,
                Hazardous: 19,
                HazardousBreakdown: new InventoryHazardousByCargoDto(12, 7, 0)),
            Overstay: new InventoryOverstayDto(100, 7),
            GateIn: 50,
            GateOut: 30,
            ChangeInRange: new InventoryChangeInRangeDto(10, 4, 3, 2, 1),
            ByLine: [new InventoryByLineItemDto("MSC", 610, 220, 370, 20)]);

        var json = JsonSerializer.Serialize(dto, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var byCargo = root.GetProperty("byCargo");
        Assert.Equal(19, byCargo.GetProperty("hazardous").GetInt32());
        var hazBreak = byCargo.GetProperty("hazardousBreakdown");
        Assert.Equal(12, hazBreak.GetProperty("import").GetInt32());
        Assert.Equal(7, hazBreak.GetProperty("export").GetInt32());
        Assert.Equal(0, hazBreak.GetProperty("empty").GetInt32());

        var byLine = root.GetProperty("byLine");
        Assert.Equal(1, byLine.GetArrayLength());
        Assert.Equal("MSC", byLine[0].GetProperty("line").GetString());
        Assert.Equal(610, byLine[0].GetProperty("total").GetInt32());
    }

    [Fact]
    public void SearchVisitsRequest_IncludeImages_IsOptionalAndDefaultsToFalse()
    {
        var req = new CFS.Gate.Api.Endpoints.Visits.SearchVisitsRequest();
        Assert.False(req.IncludeImages ?? false);
    }

    private sealed class MockContextAccessor(RequestContext context) : IRequestContextAccessor
    {
        public string? LastRequestedPermission { get; private set; }

        public RequestContext GetRequiredContext(string permission)
        {
            LastRequestedPermission = permission;
            return context;
        }

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission)
        {
            LastRequestedPermission = permission;
            return [context];
        }
    }

    private sealed class MockInventoryRepo : IInventoryRepository
    {
        public Guid LastClientId { get; private set; }
        public Guid LastSiteId { get; private set; }
        public DateTimeOffset? LastFrom { get; private set; }
        public DateTimeOffset? LastTo { get; private set; }
        public bool? LastInYardOnly { get; private set; }

        public Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(
            Guid clientId,
            Guid siteId,
            DateTimeOffset? from,
            DateTimeOffset? to,
            bool? inYardOnly,
            CancellationToken ct)
        {
            LastClientId = clientId;
            LastSiteId = siteId;
            LastFrom = from;
            LastTo = to;
            LastInYardOnly = inYardOnly;

            var cargoBreakdown = new InventoryCargoBreakdownDto(
                Import: 40,
                Export: 30,
                Empty: 20,
                Hazardous: 10,
                Total: 100,
                Items:
                [
                    new("Import", 40, 40.0),
                    new("Export", 30, 30.0),
                    new("Empty", 20, 20.0),
                    new("Hazardous", 10, 10.0)
                ]);

            var typeBreakdown = new InventoryTypeBreakdownDto(
                Total: 100,
                Reefer: new(20, 20.0),
                Dry: new(50, 50.0),
                OpenTop: new(10, 10.0),
                Flatbed: new(5, 5.0),
                SideDump: new(4, 4.0),
                Curtainside: new(3, 3.0),
                Livestock: new(3, 3.0),
                Tanker: new(3, 3.0),
                Hopper: new(2, 2.0),
                Items:
                [
                    new("Dry", 50, 50.0),
                    new("Reefer", 20, 20.0),
                    new("Open Top", 10, 10.0),
                    new("Flatbed", 5, 5.0),
                    new("Side Dump", 4, 4.0),
                    new("Curtainside", 3, 3.0),
                    new("Livestock", 3, 3.0),
                    new("Tanker", 3, 3.0),
                    new("Hopper", 2, 2.0)
                ]);

            return Task.FromResult(new InventoryTypeCargoCountsResponse(
                ClientId: clientId,
                SiteId: siteId,
                TotalContainers: 100,
                ByCargo: cargoBreakdown,
                ByType: typeBreakdown));
        }

        public Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(Guid clientId, Guid siteId, Guid currentUserId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDetailDto?> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, Guid currentUserId, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventorySummaryDto> GetSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(Guid clientId, Guid siteId, string? location, int top, string? cargoType, string? hazardous, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryLookupsDto> GetLookupsAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerMoveResultDto> MoveContainerAsync(Guid clientId, Guid siteId, string containerNo, MoveContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerHoldDto>> GetHoldsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerHoldDto> CreateHoldAsync(Guid clientId, Guid siteId, string containerNo, CreateHoldRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerHoldDto> ReleaseHoldAsync(Guid clientId, Guid siteId, Guid holdId, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerDocumentDto>> GetDocumentsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerDocumentDto> UploadDocumentAsync(Guid clientId, Guid siteId, string containerNo, string type, string fileName, string contentType, long sizeBytes, byte[] fileBytes, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<DocumentFileResultDto?> GetDocumentFileAsync(Guid clientId, Guid siteId, Guid documentId, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> DeleteDocumentAsync(Guid clientId, Guid siteId, Guid documentId, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerCustomsDto> GetCustomsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerPhotoDto>> GetPhotosAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerAlertDto>> GetAlertsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerAuditDto>> GetAuditAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<DwellSummaryDto> GetDwellSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? at, int compareDays, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<DwellAgingItemDto>> GetDwellAgingAsync(Guid clientId, Guid siteId, int minDays, int limit, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<DwellHeatmapItemDto>> GetDwellHeatmapAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDto> AddContainerAsync(Guid clientId, Guid siteId, AddContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> SetContainerStarAsync(Guid clientId, Guid siteId, Guid userId, string containerNo, bool starred, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<SavedFilterDto>> GetSavedFiltersAsync(Guid clientId, Guid siteId, Guid userId, CancellationToken ct) => throw new NotImplementedException();
        public Task<SavedFilterDto> CreateSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, CreateSavedFilterRequestDto request, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> DeleteSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, Guid filterId, CancellationToken ct) => throw new NotImplementedException();
        public Task<byte[]> ExportContainersCsvAsync(Guid clientId, Guid siteId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
    }
}
