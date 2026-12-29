using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Api.Endpoints.Inventory.Containers;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using CFS.Gate.Infrastructure.Repositories;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class DwellMonitoringOptimizationTests
{
    [Fact]
    public async Task GetDwellSummaryHandler_Forwards_TierDays_From_And_To()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var ctx = new FakeRequestContextAccessor(new RequestContext(userId, clientId, siteId));
        var repo = new FakeDwellRepository();
        var handler = new GetDwellSummaryHandler(repo, ctx);

        var from = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
        var tierDays = new[] { 2, 5, 10, 20 };

        var result = await handler.Handle(
            new GetDwellSummaryQuery(At: null, CompareDays: 7, TierDays: tierDays, From: from, To: to),
            CancellationToken.None);

        Assert.Equal(clientId, repo.LastClientId);
        Assert.Equal(siteId, repo.LastSiteId);
        Assert.Equal(7, repo.LastCompareDays);
        Assert.Equal(tierDays, repo.LastTierDays);
        Assert.Equal(from, repo.LastFrom);
        Assert.Equal(to, repo.LastTo);
        Assert.Equal(5, result.Tiers.Count);
    }

    [Fact]
    public void NormalizeTierEdges_And_BuildTiers_Support_Default_And_Custom_Tiers()
    {
        var defaultEdges = InventoryDwellSqlHelper.NormalizeTierEdges(null);
        Assert.Equal((3, 7, 14, 30), defaultEdges);

        var invalidEdges = InventoryDwellSqlHelper.NormalizeTierEdges([3, 3, 14, 30]);
        Assert.Equal((3, 7, 14, 30), invalidEdges);

        var customEdges = InventoryDwellSqlHelper.NormalizeTierEdges([2, 6, 12, 25]);
        Assert.Equal((2, 6, 12, 25), customEdges);

        var tiers = InventoryDwellSqlHelper.BuildTiers(customEdges, 10, 20, 30, 40, 50, 1, 2, 3, 4, 5);
        Assert.Equal(5, tiers.Count);
        Assert.Equal(("0-2", 0, 2, 10, 1), (tiers[0].Label, tiers[0].Min, tiers[0].Max, tiers[0].Count, tiers[0].PreviousCount));
        Assert.Equal(("3-6", 3, 6, 20, 2), (tiers[1].Label, tiers[1].Min, tiers[1].Max, tiers[1].Count, tiers[1].PreviousCount));
        Assert.Equal(("7-12", 7, 12, 30, 3), (tiers[2].Label, tiers[2].Min, tiers[2].Max, tiers[2].Count, tiers[2].PreviousCount));
        Assert.Equal(("13-25", 13, 25, 40, 4), (tiers[3].Label, tiers[3].Min, tiers[3].Max, tiers[3].Count, tiers[3].PreviousCount));
        Assert.Equal((">25", 26, (int?)null, 50, 5), (tiers[4].Label, tiers[4].Min, tiers[4].Max, tiers[4].Count, tiers[4].PreviousCount));
    }

    [Fact]
    public void DwellSummaryCache_CachesLiveQueries_BypassesHistoricalQueries_AndInvalidatesSite()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var edges = (3, 7, 15, 30);
        var dto = new DwellSummaryDto(DateTimeOffset.UtcNow, 123, 4.5, [], 100);

        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);

        InventoryDwellSqlHelper.SetCachedSummary(clientId, siteId, 7, edges, null, null, null, dto);
        Assert.True(InventoryDwellSqlHelper.TryGetCachedSummary(clientId, siteId, 7, edges, null, null, null, out var hit));
        Assert.Equal(123, hit!.InYard);

        // Historical date range parameters should bypass cache
        Assert.False(InventoryDwellSqlHelper.TryGetCachedSummary(clientId, siteId, 7, edges, DateTimeOffset.UtcNow, null, null, out _));
        Assert.False(InventoryDwellSqlHelper.TryGetCachedSummary(clientId, siteId, 7, edges, null, DateTimeOffset.UtcNow.AddDays(-1), null, out _));

        // Cache invalidation clears only target site
        InventoryDwellSqlHelper.InvalidateSiteCache(clientId, siteId);
        Assert.False(InventoryDwellSqlHelper.TryGetCachedSummary(clientId, siteId, 7, edges, null, null, null, out _));
    }

    [Fact]
    public void NormalizeYardStatuses_HandlesRepeatedAndCommaSeparatedValues()
    {
        Assert.Null(GetContainersEndpoint.NormalizeYardStatuses(null));
        Assert.Null(GetContainersEndpoint.NormalizeYardStatuses([" ", ""]));

        var repeated = GetContainersEndpoint.NormalizeYardStatuses(["In Yard", "Overstay"]);
        Assert.Equal(["In Yard", "Overstay"], repeated);

        var commaSeparated = GetContainersEndpoint.NormalizeYardStatuses(["In Yard, Overstay", "Overstay"]);
        Assert.Equal(["In Yard", "Overstay"], commaSeparated);
    }

    [Fact]
    public void MatchesYardStatuses_FiltersSingleMultiAndDerivedOverstayCorrectly()
    {
        var inYard = CreateDto("MSCU1111111", daysInYard: 3, yardStatus: "In Yard");
        var overstay = CreateDto("MSCU2222222", daysInYard: 10, yardStatus: "Overstay");
        var gateOut = CreateDto("MSCU3333333", daysInYard: 5, yardStatus: "Gate Out", gateOutAt: DateTimeOffset.UtcNow);
        var staleInYardOver8 = CreateDto("MSCU4444444", daysInYard: 9, yardStatus: "");

        Assert.True(InventoryDwellSqlHelper.MatchesYardStatuses(overstay, ["Overstay"]));
        Assert.False(InventoryDwellSqlHelper.MatchesYardStatuses(inYard, ["Overstay"]));
        Assert.True(InventoryDwellSqlHelper.MatchesYardStatuses(inYard, ["In Yard", "Overstay"]));
        Assert.True(InventoryDwellSqlHelper.MatchesYardStatuses(overstay, ["In Yard", "Overstay"]));
        Assert.False(InventoryDwellSqlHelper.MatchesYardStatuses(gateOut, ["In Yard", "Overstay"]));
        Assert.True(InventoryDwellSqlHelper.MatchesYardStatuses(gateOut, ["Gate Out"]));
        Assert.True(InventoryDwellSqlHelper.MatchesYardStatuses(staleInYardOver8, ["Overstay"]));
    }

    [Fact]
    public void ApplySorting_Supports_DwellDesc_DwellAsc_And_GateInDesc()
    {
        var now = DateTimeOffset.UtcNow;
        var d2 = CreateDto("AAAA0000002", daysInYard: 2, gateInAt: now.AddDays(-2));
        var d10 = CreateDto("AAAA0000010", daysInYard: 10, gateInAt: now.AddDays(-10));
        var d5 = CreateDto("AAAA0000005", daysInYard: 5, gateInAt: now.AddDays(-5));

        var desc = InventoryDwellSqlHelper.ApplySorting([d2, d10, d5], "dwellDesc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["AAAA0000010", "AAAA0000005", "AAAA0000002"], desc);

        var asc = InventoryDwellSqlHelper.ApplySorting([d2, d10, d5], "dwellAsc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["AAAA0000002", "AAAA0000005", "AAAA0000010"], asc);

        var gateInDesc = InventoryDwellSqlHelper.ApplySorting([d2, d10, d5], "gateInDesc").Select(x => x.ContainerNo).ToArray();
        Assert.Equal(["AAAA0000002", "AAAA0000005", "AAAA0000010"], gateInDesc);
    }

    [Fact]
    public void BuildDwellExportCsv_FormatsExactHeadersAndRows_AndRejectsAbove20000Rows()
    {
        var gateIn = new DateTimeOffset(2026, 12, 1, 14, 30, 0, TimeSpan.FromHours(5.5));
        var bytes = InventoryDwellSqlHelper.BuildDwellExportCsv(
            [
                ("MSCU1234567", "45G1", "40' HC", "Overstay", 8, gateIn)
            ],
            totalMatchingCount: 1);

        var csv = Encoding.UTF8.GetString(bytes).TrimEnd('\r', '\n');
        var lines = csv.Split(["\r\n", "\n"], StringSplitOptions.None);
        Assert.Equal(2, lines.Length);
        Assert.Equal("Container No,ISO Code,Size/Type,Yard Status,Dwell Days,Gate In", lines[0]);
        Assert.Equal("MSCU1234567,45G1,40' HC,Overstay,8,2026-12-01T09:00:00Z", lines[1]);

        var ex = Assert.Throws<InventoryApiException>(() =>
            InventoryDwellSqlHelper.BuildDwellExportCsv([], totalMatchingCount: 20_001));

        Assert.Equal(400, ex.StatusCode);
        Assert.Contains("20,000", ex.Message);
    }

    private static InventoryContainerDto CreateDto(
        string containerNo,
        int daysInYard,
        string yardStatus = "In Yard",
        DateTimeOffset? gateInAt = null,
        DateTimeOffset? gateOutAt = null) =>
        new(
            Id: Guid.NewGuid().ToString(),
            ContainerNo: containerNo,
            SizeType: "40' HC",
            IsoCode: "45G1",
            Line: "MSC",
            FullEmpty: "Full",
            CargoType: "Import",
            Status: "Import",
            CurrentLocation: gateOutAt.HasValue ? "Gate Out" : "A-01-01-1",
            YardSlot: gateOutAt.HasValue ? null : new YardSlotDto("A", "01", "01", "1"),
            YardStatus: yardStatus,
            LastAction: "Gate In",
            GateInAt: gateInAt ?? DateTimeOffset.UtcNow.AddDays(-daysInYard),
            GateOutAt: gateOutAt,
            DaysInYard: daysInYard,
            ActiveHolds: 0,
            Condition: "Good",
            DamageFlag: false,
            ConditionNote: null,
            SealNo: null,
            TareWeightKg: null,
            GrossWeightKg: null,
            CustomerName: null,
            Cha: null,
            BookingNo: null,
            BoeNo: null,
            CargoDescription: null,
            Hazardous: false,
            Reefer: false,
            HasBoe: false,
            IsStarred: false,
            LastUpdatedAt: DateTimeOffset.UtcNow);

    private sealed class FakeRequestContextAccessor(RequestContext ctx) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext(string permission)
        {
            Assert.Equal(GatePermissions.InventoryRead, permission);
            return ctx;
        }

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) => [ctx];
    }

    private sealed class FakeDwellRepository : IInventoryRepository
    {
        public Guid LastClientId { get; private set; }
        public Guid LastSiteId { get; private set; }
        public int LastCompareDays { get; private set; }
        public IReadOnlyList<int>? LastTierDays { get; private set; }
        public DateTimeOffset? LastFrom { get; private set; }
        public DateTimeOffset? LastTo { get; private set; }

        public Task<DwellSummaryDto> GetDwellSummaryAsync(
            Guid clientId,
            Guid siteId,
            DateTimeOffset? at,
            int compareDays,
            IReadOnlyList<int>? tierDays,
            DateTimeOffset? from,
            DateTimeOffset? to,
            CancellationToken ct)
        {
            LastClientId = clientId;
            LastSiteId = siteId;
            LastCompareDays = compareDays;
            LastTierDays = tierDays;
            LastFrom = from;
            LastTo = to;

            var tiers = InventoryDwellSqlHelper.BuildTiers((3, 7, 15, 30), 1, 2, 3, 4, 5, 1, 1, 1, 1, 1);
            return Task.FromResult(new DwellSummaryDto(at ?? to ?? DateTimeOffset.UtcNow, 15, 6.2, tiers, 5));
        }

        public Task<DwellSummaryDto> GetDwellSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? at, int compareDays, CancellationToken ct) =>
            GetDwellSummaryAsync(clientId, siteId, at, compareDays, null, null, null, ct);

        public Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(Guid clientId, Guid siteId, Guid currentUserId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventorySummaryDto> GetSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(Guid clientId, Guid siteId, string? location, int top, string? cargoType, string? hazardous, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, bool? inYardOnly, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryLookupsDto> GetLookupsAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDetailDto?> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, Guid currentUserId, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerMoveResultDto> MoveContainerAsync(Guid clientId, Guid siteId, string containerNo, MoveContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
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
