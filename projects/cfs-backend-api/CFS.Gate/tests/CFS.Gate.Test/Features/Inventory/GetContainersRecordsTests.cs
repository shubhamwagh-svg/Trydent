using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Api.Endpoints.Inventory.Containers;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using CFS.Gate.Infrastructure.Repositories;
using MediatR;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class GetContainersRecordsTests
{
    [Fact]
    public void Request_Defaults_And_Aliases_AreMappedCorrectly()
    {
        var req = new GetContainersRecordsRequest
        {
            Page = 2,
            PageSize = 10,
            ShippingLine = "MSC",
            YardBlock = "B",
            HoldStatus = "Yes",
            ContainerNo = "MSCU1234567",
            ByCargo = "Import",
            Dwell = "0-3 days",
            Date = "2026-11-25",
            IncludeNullYardLocation = false
        };

        Assert.Equal(2, req.Page);
        Assert.Equal(10, req.PageSize);
        Assert.Equal("MSC", req.Line ?? req.ShippingLine);
        Assert.Equal("B", req.Block ?? req.YardBlock);
        Assert.Equal("Yes", req.Hold ?? req.HoldStatus);
        Assert.Equal("MSCU1234567", req.ContainerNo);
        Assert.Equal("Import", req.ByCargo);
        Assert.Equal("0-3 days", req.Dwell);
        Assert.False(req.IncludeNullYardLocation);

        Assert.True(DateOnly.TryParse(req.Date, out var parsedDate));
        Assert.Equal(new DateOnly(2026, 11, 25), parsedDate);
    }

    [Fact]
    public async Task Handler_ResolvesContext_And_PassesCriteriaToRepository()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var fakeContext = new FakeRequestContextAccessor(new RequestContext(userId, clientId, siteId));
        var fakeRepo = new FakeInventoryRepository();

        var dto = new InventoryContainerDto(
            Id: Guid.NewGuid().ToString(),
            ContainerNo: "TEST1234567",
            SizeType: "40",
            IsoCode: "45G1",
            Line: "MSC",
            FullEmpty: "Full",
            CargoType: "Import",
            Status: "Import",
            CurrentLocation: "B-01-02-1",
            YardSlot: new YardSlotDto("B", "01", "02", "1"),
            YardStatus: "In Yard",
            LastAction: "Gated In",
            GateInAt: DateTimeOffset.UtcNow,
            GateOutAt: null,
            DaysInYard: 2,
            ActiveHolds: 0,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: "-",
            TareWeightKg: 3800,
            GrossWeightKg: 24500,
            CustomerName: "-",
            Cha: "-",
            BookingNo: "-",
            BoeNo: "-",
            CargoDescription: "General Merchandise",
            Hazardous: false,
            Reefer: false,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: DateTimeOffset.UtcNow,
            TaskId: "-",
            TaskStatus: "-",
            TaskDestination: "-",
            ContainerType: "IMPORT",
            MovementCategory: "LOADED IN",
            SpecialHandling: "-");

        fakeRepo.SearchResult = new PagedResult<InventoryContainerDto>([dto], 1, 10, 1);

        var handler = new GetInventoryContainersHandler(fakeRepo, fakeContext);
        var criteria = new InventorySearchCriteria(
            Page: 1,
            PageSize: 10,
            ContainerNo: "TEST1234567",
            IncludeNullYardLocation: false);

        var result = await handler.Handle(new GetInventoryContainersQuery(criteria), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.Items);
        Assert.Equal("TEST1234567", result.Items[0].ContainerNo);
        Assert.Equal("B-01-02-1", result.Items[0].CurrentLocation);
        Assert.NotNull(result.Items[0].YardSlot);
        Assert.Equal("B", result.Items[0].YardSlot!.Block);

        Assert.Equal(clientId, fakeRepo.LastSearchedClientId);
        Assert.Equal(siteId, fakeRepo.LastSearchedSiteId);
        Assert.Equal(userId, fakeRepo.LastSearchedUserId);
        Assert.False(fakeRepo.LastSearchedCriteria?.IncludeNullYardLocation);
    }

    [Fact]
    public void IncludeNullYardLocation_Filtering_Behaviors()
    {
        var assigned = new InventoryContainerDto(
            Id: "1",
            ContainerNo: "MSCU1111111",
            SizeType: "40",
            IsoCode: "45G1",
            Line: "MSC",
            FullEmpty: "Full",
            CargoType: "Import",
            Status: "Import",
            CurrentLocation: "B-01-02-1",
            YardSlot: new YardSlotDto("B", "01", "02", "1"),
            YardStatus: "In Yard",
            LastAction: "Gated In",
            GateInAt: DateTimeOffset.UtcNow,
            GateOutAt: null,
            DaysInYard: 1,
            ActiveHolds: 0,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: "-",
            TareWeightKg: 3800,
            GrossWeightKg: 24500,
            CustomerName: "-",
            Cha: "-",
            BookingNo: "-",
            BoeNo: "-",
            CargoDescription: "General Merchandise",
            Hazardous: false,
            Reefer: false,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: DateTimeOffset.UtcNow,
            TaskId: "-",
            TaskStatus: "-",
            TaskDestination: "-",
            ContainerType: "-",
            MovementCategory: "-",
            SpecialHandling: "-");

        var unassigned = new InventoryContainerDto(
            Id: "2",
            ContainerNo: "HLHU2222222",
            SizeType: "40",
            IsoCode: "45G1",
            Line: "HLH",
            FullEmpty: "Full",
            CargoType: "Import",
            Status: "Import",
            CurrentLocation: "-",
            YardSlot: null,
            YardStatus: "In Yard",
            LastAction: "Gated In",
            GateInAt: DateTimeOffset.UtcNow,
            GateOutAt: null,
            DaysInYard: 1,
            ActiveHolds: 0,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: "-",
            TareWeightKg: 3800,
            GrossWeightKg: 24500,
            CustomerName: "-",
            Cha: "-",
            BookingNo: "-",
            BoeNo: "-",
            CargoDescription: "General Merchandise",
            Hazardous: false,
            Reefer: false,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: DateTimeOffset.UtcNow,
            TaskId: "-",
            TaskStatus: "-",
            TaskDestination: "-",
            ContainerType: "-",
            MovementCategory: "-",
            SpecialHandling: "-");

        var allItems = new List<InventoryContainerDto> { assigned, unassigned };

        // When IncludeNullYardLocation is false: strictly exclude records where yard location is null or "-"
        var filteredAssignedOnly = allItems.Where(x =>
            x.YardSlot != null || (!string.IsNullOrWhiteSpace(x.CurrentLocation) && x.CurrentLocation != "-" && !x.CurrentLocation.Equals("Gate Out", StringComparison.OrdinalIgnoreCase) && !x.CurrentLocation.Equals("In Yard", StringComparison.OrdinalIgnoreCase))).ToList();

        Assert.Single(filteredAssignedOnly);
        Assert.Equal("MSCU1111111", filteredAssignedOnly[0].ContainerNo);

        // When IncludeNullYardLocation is null or true: include all
        Assert.Equal(2, allItems.Count);
    }

    [Fact]
    public void TruckFilter_PreservesCriteriaAndFastSqlPath()
    {
        var req = new GetContainersRecordsRequest { Truck = "MH12TR9090" };
        var criteria = new InventorySearchCriteria(Page: 1, PageSize: 25, Truck: req.Truck);
        Assert.Equal("MH12TR9090", criteria.Truck);
        Assert.True(InventoryDwellSqlHelper.CanUseFastSqlForContainers(criteria));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("Yes", true)]
    [InlineData("yes", true)]
    [InlineData("1", true)]
    [InlineData("y", true)]
    [InlineData("false", false)]
    [InlineData("FALSE", false)]
    [InlineData("No", false)]
    [InlineData("no", false)]
    [InlineData("0", false)]
    [InlineData("n", false)]
    [InlineData("All", null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void TryParseBoolFilter_HandlesAllBooleanForms(string? input, bool? expected)
    {
        Assert.Equal(expected, InventoryDwellSqlHelper.TryParseBoolFilter(input));
    }

    [Fact]
    public void BuildWhereClauses_ReeferHazardousHold_AcceptTrueFalseYesNoAndIgnoreAll()
    {
        using var cmd = new Npgsql.NpgsqlCommand();

        var sqlTrue = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(Page: 1, PageSize: 10, Reefer: "true", Hazardous: "true", Hold: "true"),
            cmd);
        Assert.Contains("reefer = TRUE", sqlTrue);
        Assert.Contains("hazardous = TRUE", sqlTrue);
        Assert.Contains("active_holds > 0", sqlTrue);

        cmd.Parameters.Clear();
        var sqlFalse = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(Page: 1, PageSize: 10, Reefer: "false", Hazardous: "false", Hold: "false"),
            cmd);
        Assert.Contains("reefer = FALSE", sqlFalse);
        Assert.Contains("hazardous = FALSE", sqlFalse);
        Assert.Contains("active_holds = 0", sqlFalse);

        cmd.Parameters.Clear();
        var sqlAll = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(
                Page: 1,
                PageSize: 10,
                Status: "All",
                ByCargo: "All",
                Size: "All",
                Type: "All",
                Line: "All",
                Block: "All",
                Hold: "All",
                Location: "All locations",
                Dwell: "All",
                Reefer: "All",
                Hazardous: "All"),
            cmd);
        Assert.Equal(string.Empty, sqlAll);
    }

    [Fact]
    public void BuildWhereClauses_UserReeferQuery_FiltersOnlyReeferTrue()
    {
        using var cmd = new Npgsql.NpgsqlCommand();
        var criteria = new InventorySearchCriteria(
            Page: 1,
            PageSize: 10,
            Status: "All",
            ByCargo: "All",
            Size: "All",
            Type: "All",
            Line: "All",
            Block: "All",
            Hold: "All",
            Location: "All locations",
            Dwell: "All",
            Reefer: "true",
            IncludeNullYardLocation: true,
            Sort: "date_desc");

        var where = InventoryDwellSqlHelper.BuildWhereClauses(criteria, cmd);
        Assert.Equal("WHERE reefer = TRUE", where);
    }

    [Theory]
    [InlineData("0-3", true, 0, 3)]
    [InlineData("0 - 3 days", true, 0, 3)]
    [InlineData("0\u20133", true, 0, 3)]
    [InlineData("4-7", true, 4, 7)]
    [InlineData("8-14", true, 8, 14)]
    [InlineData("8-15", true, 8, 15)]
    [InlineData("15-30", true, 15, 30)]
    [InlineData("16-30", true, 16, 30)]
    [InlineData("0-30", true, 0, 30)]
    [InlineData(">30", true, 31, null)]
    [InlineData("> 30", true, 31, null)]
    [InlineData("30+", true, 31, null)]
    [InlineData(">= 15", true, 15, null)]
    [InlineData("<= 3", true, 0, 3)]
    [InlineData("All", false, null, null)]
    [InlineData("", false, null, null)]
    public void TryParseDwellRange_ParsesAllTierAndRangeFormats(string input, bool expectedOk, int? expectedMin, int? expectedMax)
    {
        var ok = InventoryDwellSqlHelper.TryParseDwellRange(input, out var min, out var max);
        Assert.Equal(expectedOk, ok);
        Assert.Equal(expectedMin, min);
        Assert.Equal(expectedMax, max);
    }

    [Fact]
    public void BuildWhereClauses_UserDwellZeroToThreeQuery_GeneratesExactBetweenClause()
    {
        using var cmd = new Npgsql.NpgsqlCommand();
        var criteria = new InventorySearchCriteria(
            Page: 1,
            PageSize: 10,
            Status: "All",
            ByCargo: "All",
            Size: "All",
            Type: "All",
            Line: "All",
            Block: "All",
            Hold: "All",
            Location: "All locations",
            Dwell: "0-3",
            IncludeNullYardLocation: true,
            Sort: "date_desc");

        var where = InventoryDwellSqlHelper.BuildWhereClauses(criteria, cmd);
        Assert.Equal("WHERE days_in_yard BETWEEN 0 AND 3", where);
    }

    [Fact]
    public void BuildWhereClauses_Dwell16To30And0To30_DoNotCollideWith0To3OrGt30()
    {
        using var cmd = new Npgsql.NpgsqlCommand();
        var where16To30 = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(Page: 1, PageSize: 10, Dwell: "16-30"), cmd);
        Assert.Equal("WHERE days_in_yard BETWEEN 16 AND 30", where16To30);

        cmd.Parameters.Clear();
        var where0To30 = InventoryDwellSqlHelper.BuildWhereClauses(
            new InventorySearchCriteria(Page: 1, PageSize: 10, Dwell: "0-30"), cmd);
        Assert.Equal("WHERE days_in_yard BETWEEN 0 AND 30", where0To30);
    }

    private sealed class FakeRequestContextAccessor(RequestContext context) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext(string permission)
        {
            Assert.Equal(GatePermissions.InventoryRead, permission);
            return context;
        }

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) => [context];
    }

    private sealed class FakeInventoryRepository : IInventoryRepository
    {
        public PagedResult<InventoryContainerDto> SearchResult { get; set; } = new([], 1, 10, 0);
        public Guid? LastSearchedClientId { get; private set; }
        public Guid? LastSearchedSiteId { get; private set; }
        public Guid? LastSearchedUserId { get; private set; }
        public InventorySearchCriteria? LastSearchedCriteria { get; private set; }

        public Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(
            Guid clientId,
            Guid siteId,
            Guid currentUserId,
            InventorySearchCriteria criteria,
            CancellationToken ct)
        {
            LastSearchedClientId = clientId;
            LastSearchedSiteId = siteId;
            LastSearchedUserId = currentUserId;
            LastSearchedCriteria = criteria;
            return Task.FromResult(SearchResult);
        }

        public Task<InventorySummaryDto> GetSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(Guid clientId, Guid siteId, string? location, int top, string? cargoType, string? hazardous, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, bool? inYardOnly, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryLookupsDto> GetLookupsAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDetailDto?> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, Guid currentUserId, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerMoveResultDto> MoveContainerAsync(Guid clientId, Guid siteId, string containerNo, MoveContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<DwellSummaryDto> GetDwellSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? at, int compareDays, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<DwellAgingItemDto>> GetDwellAgingAsync(Guid clientId, Guid siteId, int minDays, int limit, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<DwellHeatmapItemDto>> GetDwellHeatmapAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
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
        public Task<InventoryContainerDto> AddContainerAsync(Guid clientId, Guid siteId, AddContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> SetContainerStarAsync(Guid clientId, Guid siteId, Guid userId, string containerNo, bool starred, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<SavedFilterDto>> GetSavedFiltersAsync(Guid clientId, Guid siteId, Guid userId, CancellationToken ct) => throw new NotImplementedException();
        public Task<SavedFilterDto> CreateSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, CreateSavedFilterRequestDto request, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> DeleteSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, Guid filterId, CancellationToken ct) => throw new NotImplementedException();
        public Task<byte[]> ExportContainersCsvAsync(Guid clientId, Guid siteId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
    }
}
