using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Common.Utils;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Application.Inventory.Queries;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Infrastructure.Repositories;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class DashboardDateRangeApiTests
{
    [Fact]
    public void BuildGateCountsSeries_HourlyInIst_AlignsBucketsToZeroMinutes_AndComputesEndOfBucketInYard()
    {
        var tzInfo = TimeZoneResolver.Resolve("Asia/Kolkata");
        var ist = TimeSpan.FromMinutes(330);
        var from = new DateTimeOffset(2026, 12, 3, 10, 0, 0, ist);
        var to = new DateTimeOffset(2026, 12, 4, 10, 0, 0, ist);

        // Container C1 arrived 2 days BEFORE windowStart and stays throughout
        // Container C2 arrived at 2026-12-04 09:15 IST and has not departed
        // Container C3 arrived before windowStart and departed at 2026-12-04 09:30 IST
        var timelines = new Dictionary<string, List<TimelineStep>>(StringComparer.OrdinalIgnoreCase)
        {
            ["MSCU1111111"] = [new(new DateTimeOffset(2026, 12, 1, 8, 0, 0, ist), true, "Import", false)],
            ["MSCU2222222"] = [new(new DateTimeOffset(2026, 12, 4, 9, 15, 0, ist), true, "Export", false)],
            ["MSCU3333333"] =
            [
                new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, ist), true, "Import", false),
                new(new DateTimeOffset(2026, 12, 4, 9, 30, 0, ist), false, "Import", false)
            ]
        };

        var events = new List<(GateEventType, DateTimeOffset)>
        {
            (GateEventType.GateIn, new DateTimeOffset(2026, 12, 4, 9, 15, 0, ist)),
            (GateEventType.GateOut, new DateTimeOffset(2026, 12, 4, 9, 30, 0, ist))
        };

        var response = VisitRepository.BuildGateCountsSeries(from, to, "hour", tzInfo, events, timelines);

        Assert.Equal("hour", response.Bucket);
        Assert.Equal(24, response.Items.Count);
        Assert.Equal("2026-12-03T10:00:00+05:30", response.Items[0].At);
        Assert.Equal("2026-12-04T09:00:00+05:30", response.Items[^1].At);

        // Empty bucket still has inYard=2 (C1 and C3 present before 09:00)
        Assert.Equal(0, response.Items[0].GateIn);
        Assert.Equal(0, response.Items[0].GateOut);
        Assert.Equal(2, response.Items[0].InYard);

        // Final 09:00..10:00 bucket has +1 in, +1 out, end-of-bucket inYard = C1 + C2 = 2
        Assert.Equal(1, response.Items[^1].GateIn);
        Assert.Equal(1, response.Items[^1].GateOut);
        Assert.Equal(2, response.Items[^1].InYard);
    }

    [Fact]
    public void BuildGateCountsSeries_DailyInIst_AlignsBucketsToMidnightIst()
    {
        var tzInfo = TimeZoneResolver.Resolve(null); // defaults to Asia/Kolkata
        var ist = TimeSpan.FromMinutes(330);
        var from = new DateTimeOffset(2026, 12, 1, 0, 0, 0, ist);
        var to = new DateTimeOffset(2026, 12, 4, 0, 0, 0, ist);

        var response = VisitRepository.BuildGateCountsSeries(
            from,
            to,
            "day",
            tzInfo,
            [],
            new Dictionary<string, List<TimelineStep>>());

        Assert.Equal("day", response.Bucket);
        Assert.Equal(3, response.Items.Count);
        Assert.Equal("2026-12-01T00:00:00+05:30", response.Items[0].At);
        Assert.Equal("2026-12-02T00:00:00+05:30", response.Items[1].At);
        Assert.Equal("2026-12-03T00:00:00+05:30", response.Items[2].At);
    }

    [Fact]
    public void BuildYardSummary_ComputesSnapshotInYardAvgDwellAndCargoBreakdown_AtRequestedTime()
    {
        var tzInfo = TimeZoneResolver.Resolve("Asia/Kolkata");
        var ist = TimeSpan.FromMinutes(330);
        var at = new DateTimeOffset(2026, 12, 4, 10, 0, 0, ist);

        var timelines = new Dictionary<string, List<TimelineStep>>(StringComparer.OrdinalIgnoreCase)
        {
            // Import, hazardous, entered 4 days ago -> dwell = 4.0
            ["MSCU1000001"] = [new(at.AddDays(-4), true, "Import", true)],
            // Export, non-hazardous, entered 2 days ago -> dwell = 2.0
            ["MSCU1000002"] = [new(at.AddDays(-2), true, "Export", false)],
            // Empty, non-hazardous, entered 3 days ago -> dwell = 3.0
            ["MSCU1000003"] = [new(at.AddDays(-3), true, "Empty", false)],
            // Departed right at `at` -> NOT in yard at `at`
            ["MSCU1000004"] =
            [
                new(at.AddDays(-5), true, "Import", false),
                new(at, false, "Import", false)
            ],
            // Arrived AFTER `at` -> NOT in yard at `at`
            ["MSCU1000005"] = [new(at.AddHours(1), true, "Export", true)]
        };

        var summary = ContainerYardTimelineHelper.BuildYardSummary(at, tzInfo, timelines);

        Assert.Equal("2026-12-04T10:00:00+05:30", summary.At);
        Assert.Equal(3, summary.InYard);
        Assert.Equal(3.0, summary.AvgDwell.Value);
        Assert.Equal("days", summary.AvgDwell.Unit);
        Assert.Equal(1, summary.ByCargo.Import);
        Assert.Equal(1, summary.ByCargo.Export);
        Assert.Equal(1, summary.ByCargo.Empty);
        Assert.Equal(1, summary.ByCargo.HazardousBreakdown.Import);
        Assert.Equal(0, summary.ByCargo.HazardousBreakdown.Export);
        Assert.Equal(0, summary.ByCargo.HazardousBreakdown.Empty);

        var json = JsonSerializer.Serialize(summary);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("2026-12-04T10:00:00+05:30", doc.RootElement.GetProperty("at").GetString());
        Assert.Equal(3, doc.RootElement.GetProperty("inYard").GetInt32());
        Assert.Equal(3.0, doc.RootElement.GetProperty("avgDwell").GetProperty("value").GetDouble());
        Assert.Equal("days", doc.RootElement.GetProperty("avgDwell").GetProperty("unit").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("byCargo").GetProperty("hazardousBreakdown").GetProperty("import").GetInt32());
    }

    [Fact]
    public void BuildYardSummary_WhenNoContainersInYard_ReturnsZerosWithoutErrors()
    {
        var tzInfo = TimeZoneResolver.Resolve(null);
        var at = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.FromMinutes(330));

        var summary = ContainerYardTimelineHelper.BuildYardSummary(
            at,
            tzInfo,
            new Dictionary<string, List<TimelineStep>>());

        Assert.Equal(0, summary.InYard);
        Assert.Equal(0.0, summary.AvgDwell.Value);
        Assert.Equal("days", summary.AvgDwell.Unit);
        Assert.Equal(0, summary.ByCargo.Import);
        Assert.Equal(0, summary.ByCargo.Export);
        Assert.Equal(0, summary.ByCargo.Empty);
        Assert.Equal(0, summary.ByCargo.HazardousBreakdown.Import);
        Assert.Equal(0, summary.ByCargo.HazardousBreakdown.Export);
        Assert.Equal(0, summary.ByCargo.HazardousBreakdown.Empty);
    }

    [Fact]
    public async Task GetYardSummaryHandler_ValidatesPermissionAndDelegatesToRepository()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var ctx = new FakeContextAccessor(new RequestContext(userId, clientId, siteId));
        var repo = new FakeInventoryRepo();
        var handler = new GetYardSummaryHandler(repo, ctx);

        var at = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.FromMinutes(330));
        var result = await handler.Handle(new GetYardSummaryQuery(at, "Asia/Kolkata"), CancellationToken.None);

        Assert.Equal(GatePermissions.InventoryRead, ctx.LastPermission);
        Assert.Equal(clientId, repo.LastClientId);
        Assert.Equal(siteId, repo.LastSiteId);
        Assert.Equal(at, repo.LastAt);
        Assert.Equal("Asia/Kolkata", repo.LastTz);
        Assert.Equal(431, result.InYard);
    }

    [Fact]
    public void BuildGateCountsSeriesFromFlips_MatchesBuildGateCountsSeries()
    {
        var tzInfo = TimeZoneResolver.Resolve("Asia/Kolkata");
        var ist = TimeSpan.FromMinutes(330);
        var from = new DateTimeOffset(2026, 12, 3, 10, 0, 0, ist);
        var to = new DateTimeOffset(2026, 12, 4, 10, 0, 0, ist);

        var timelines = new Dictionary<string, List<TimelineStep>>(StringComparer.OrdinalIgnoreCase)
        {
            ["MSCU1111111"] = [new(new DateTimeOffset(2026, 12, 1, 8, 0, 0, ist), true, "Import", false)],
            ["MSCU2222222"] = [new(new DateTimeOffset(2026, 12, 4, 9, 15, 0, ist), true, "Export", false)],
            ["MSCU3333333"] =
            [
                new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, ist), true, "Import", false),
                new(new DateTimeOffset(2026, 12, 4, 9, 30, 0, ist), false, "Import", false)
            ]
        };

        var events = new List<(GateEventType, DateTimeOffset)>
        {
            (GateEventType.GateIn, new DateTimeOffset(2026, 12, 4, 9, 15, 0, ist)),
            (GateEventType.GateOut, new DateTimeOffset(2026, 12, 4, 9, 30, 0, ist))
        };

        var flips = new List<(DateTimeOffset Ts, int Delta)>
        {
            (new DateTimeOffset(2026, 12, 1, 8, 0, 0, ist), +1),
            (new DateTimeOffset(2026, 12, 2, 12, 0, 0, ist), +1),
            (new DateTimeOffset(2026, 12, 4, 9, 15, 0, ist), +1),
            (new DateTimeOffset(2026, 12, 4, 9, 30, 0, ist), -1)
        };

        var expected = VisitRepository.BuildGateCountsSeries(from, to, "hour", tzInfo, events, timelines);
        var actual = VisitRepository.BuildGateCountsSeriesFromFlips(from, to, "hour", tzInfo, events, flips);

        Assert.Equal(expected.Bucket, actual.Bucket);
        Assert.Equal(expected.Items, actual.Items);
    }

    [Fact]
    public async Task GetYardSummaryHandler_InvalidTimeZone_ThrowsBadRequestException()
    {
        var ctx = new FakeContextAccessor(new RequestContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
        var repo = new FakeInventoryRepo();
        var handler = new GetYardSummaryHandler(repo, ctx);

        await Assert.ThrowsAsync<BadRequestException>(() =>
            handler.Handle(new GetYardSummaryQuery(null, "Mars/Olympus"), CancellationToken.None));
    }

    private sealed class FakeContextAccessor(RequestContext context) : IRequestContextAccessor
    {
        public string? LastPermission { get; private set; }

        public RequestContext GetRequiredContext(string permission)
        {
            LastPermission = permission;
            return context;
        }

        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission)
        {
            LastPermission = permission;
            return [context];
        }
    }

    private sealed class FakeInventoryRepo : IInventoryRepository
    {
        public Guid LastClientId { get; private set; }
        public Guid LastSiteId { get; private set; }
        public DateTimeOffset? LastAt { get; private set; }
        public string? LastTz { get; private set; }

        public Task<YardSummaryDto> GetYardSummaryAsync(
            Guid clientId,
            Guid siteId,
            DateTimeOffset? at,
            string? tz,
            CancellationToken ct)
        {
            LastClientId = clientId;
            LastSiteId = siteId;
            LastAt = at;
            LastTz = tz;
            return Task.FromResult(new YardSummaryDto(
                "2026-12-04T10:00:00+05:30",
                431,
                new YardAvgDwellDto(3.4, "days"),
                new YardSummaryByCargoDto(210, 150, 71, new InventoryHazardousByCargoDto(6, 3, 0))));
        }

        public Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(Guid clientId, Guid siteId, Guid currentUserId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDetailDto?> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, Guid currentUserId, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventorySummaryDto> GetSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(Guid clientId, Guid siteId, string? location, int top, string? cargoType, string? hazardous, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, bool? inYardOnly, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryLookupsDto> GetLookupsAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerMoveResultDto> MoveContainerAsync(Guid clientId, Guid siteId, string containerNo, MoveContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerHoldDto>> GetHoldsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerHoldDto> CreateHoldAsync(Guid clientId, Guid siteId, string containerNo, CreateHoldRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerHoldDto> ReleaseHoldAsync(Guid clientId, Guid siteId, Guid holdId, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerDocumentDto>> GetDocumentsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerDocumentDto> UploadDocumentAsync(Guid clientId, Guid siteId, string containerNo, string type, string fileName, string contentType, long sizeBytes, byte[] fileBytes, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> DeleteDocumentAsync(Guid clientId, Guid siteId, Guid documentId, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<DocumentFileResultDto?> GetDocumentFileAsync(Guid clientId, Guid siteId, Guid documentId, CancellationToken ct) => throw new NotImplementedException();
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
