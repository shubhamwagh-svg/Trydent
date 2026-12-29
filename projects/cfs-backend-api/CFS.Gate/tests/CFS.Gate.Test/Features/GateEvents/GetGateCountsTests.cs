
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.GateEvents.Query;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Reports.Dto;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Infrastructure.Repositories;
using Xunit;

namespace CFS.Gate.Test.Features.GateEvents;

public sealed class GetGateCountsTests
{
    private readonly Guid _clientId = Guid.NewGuid();
    private readonly Guid _siteId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();

    [Fact]
    public async Task Handle_ExtractsContextAndCallsRepositoryWithExpectedParameters()
    {
        var repo = new MockVisitRepo();
        var contextAccessor = new MockContextAccessor(new RequestContext(_userId, _clientId, _siteId));
        var handler = new GetGateCountsHandler(repo, contextAccessor);

        var query = new GetGateCountsQuery();
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Equal(GatePermissions.VisitsRead, contextAccessor.LastRequestedPermission);
        Assert.Equal(_clientId, repo.LastClientId);
        Assert.Equal(_siteId, repo.LastSiteId);
        Assert.Equal(_userId, repo.LastUserId);
        Assert.False(repo.LastFilterByUser);

        Assert.Equal(50, result.TotalGateIn);
        Assert.Equal(40, result.TotalGateOut);
        Assert.Equal(12, result.TodayGateIn);
        Assert.Equal(8, result.TodayGateOut);
        Assert.Equal(10, result.GateInReviewCount);
        Assert.Equal(5, result.GateOutReviewCount);
        Assert.Equal(40, result.GateInOcrVerifiedCount);
        Assert.Equal(35, result.GateOutOcrVerifiedCount);
        Assert.Equal(15, result.InReviewCount);
        Assert.Equal(75, result.OcrVerifiedCount);
        Assert.Equal(90, result.TotalCount);

        // Verification of convenient aliases
        Assert.Equal(15, result.PendingReview);
        Assert.Equal(75, result.OcrVerified);
        Assert.Equal(12, result.TodayArrivals);
        Assert.Equal(8, result.TodayDepartures);
        Assert.Equal(50, result.TotalCheckin);
        Assert.Equal(40, result.TotalCheckout);
        Assert.Equal(17, result.ActiveAlert);
    }

    [Fact]
    public async Task AlertsServiceAlertReader_WithoutConnectionString_ReturnsZeroActiveAlerts()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var reader = new AlertsServiceAlertReader(config, Microsoft.Extensions.Logging.Abstractions.NullLogger<AlertsServiceAlertReader>.Instance);

        var now = DateTimeOffset.UtcNow;
        var count = await reader.GetActiveAlertCountAsync(_clientId, _siteId, now.AddHours(-24), now, CancellationToken.None);

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Handle_WithExplicitUserIdAndFilterTrue_PassesParametersToRepo()
    {
        var repo = new MockVisitRepo();
        var contextAccessor = new MockContextAccessor(new RequestContext(_userId, _clientId, _siteId));
        var handler = new GetGateCountsHandler(repo, contextAccessor);

        var customUserId = Guid.NewGuid();
        var customDate = new DateTimeOffset(2026, 10, 16, 0, 0, 0, TimeSpan.Zero);
        var query = new GetGateCountsQuery(UserId: customUserId, Date: customDate, FilterByUser: true);
        var result = await handler.Handle(query, CancellationToken.None);

        Assert.Equal(_clientId, repo.LastClientId);
        Assert.Equal(_siteId, repo.LastSiteId);
        Assert.Equal(customUserId, repo.LastUserId);
        Assert.Equal(customDate, repo.LastDate);
        Assert.True(repo.LastFilterByUser);
    }

    [Fact]
    public void GetGateCountsRequest_SupportsEventFromAndEventTo()
    {
        var eventFrom = new DateTimeOffset(2026, 12, 6, 18, 30, 0, TimeSpan.Zero);
        var eventTo = new DateTimeOffset(2026, 12, 7, 18, 29, 59, TimeSpan.Zero);

        var req = new CFS.Gate.Api.Endpoints.GateEvents.GetGateCountsRequest
        {
            EventFrom = eventFrom,
            EventTo = eventTo
        };

        Assert.Equal(eventFrom, req.EventFrom);
        Assert.Equal(eventTo, req.EventTo);
    }

    [Fact]
    public void GetGateCountsResponse_SerializesWithExpectedPropertyNames()
    {
        var response = new CFS.Gate.Api.Endpoints.GateEvents.GetGateCountsResponse(
            ClientId: new Guid("01a0b4b8-9eea-76b2-9c67-b6351b71016f"),
            SiteId: new Guid("01a0b4b9-9c2b-7ac0-8426-b4410df8164c"),
            UserId: new Guid("01a0c8a9-0c0d-7052-bd77-b2b2f7f068a6"),
            TotalGateIn: 340,
            TotalGateOut: 325,
            GateInReviewCount: 35,
            GateOutReviewCount: 35,
            GateInOcrVerifiedCount: 630,
            GateOutOcrVerifiedCount: 630,
            TotalCount: 665,
            PendingReview: 35,
            OcrVerified: 1260,
            ActiveAlert: 25);

        var json = System.Text.Json.JsonSerializer.Serialize(response);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("01a0b4b8-9eea-76b2-9c67-b6351b71016f", root.GetProperty("clientId").GetString());
        Assert.Equal("01a0b4b9-9c2b-7ac0-8426-b4410df8164c", root.GetProperty("siteId").GetString());
        Assert.Equal("01a0c8a9-0c0d-7052-bd77-b2b2f7f068a6", root.GetProperty("userId").GetString());
        Assert.Equal(340, root.GetProperty("totalGateIn").GetInt32());
        Assert.Equal(325, root.GetProperty("totalGateOut").GetInt32());
        Assert.Equal(35, root.GetProperty("GateinReviewCount").GetInt32());
        Assert.Equal(35, root.GetProperty("GateOutReviewCount").GetInt32());
        Assert.Equal(630, root.GetProperty("GateinocrVerifiedCount").GetInt32());
        Assert.Equal(630, root.GetProperty("GateOutocrVerifiedCount").GetInt32());
        Assert.Equal(665, root.GetProperty("totalCount").GetInt32());
        Assert.Equal(35, root.GetProperty("pendingReview").GetInt32());
        Assert.Equal(1260, root.GetProperty("ocrVerified").GetInt32());
        Assert.Equal(25, root.GetProperty("activeAlert").GetInt32());

        // Assert removed properties are not present in JSON
        Assert.False(root.TryGetProperty("InYard", out _));
        Assert.False(root.TryGetProperty("inYard", out _));
        Assert.False(root.TryGetProperty("avgDwellTime", out _));
        Assert.False(root.TryGetProperty("Avg Dwell Time", out _));

        // Assert duplicate display properties are not present in JSON
        Assert.False(root.TryGetProperty("todayGateIn", out _));
        Assert.False(root.TryGetProperty("todayGateOut", out _));
        Assert.False(root.TryGetProperty("Pending Review", out _));
        Assert.False(root.TryGetProperty("Ocr Verified", out _));
        Assert.False(root.TryGetProperty("Avg Dwell Time", out _));
        Assert.False(root.TryGetProperty("Active Alert", out _));
        Assert.False(root.TryGetProperty("inYard", out _));

        // Assert removed properties are not present in JSON
        Assert.False(root.TryGetProperty("TodayArrivals", out _));
        Assert.False(root.TryGetProperty("todayArrivals", out _));
        Assert.False(root.TryGetProperty("TodayDepartures", out _));
        Assert.False(root.TryGetProperty("todayDepartures", out _));
        Assert.False(root.TryGetProperty("TotalCheckin", out _));
        Assert.False(root.TryGetProperty("totalCheckin", out _));
        Assert.False(root.TryGetProperty("TotalCheckout", out _));
        Assert.False(root.TryGetProperty("totalCheckout", out _));
        Assert.False(root.TryGetProperty("SiteTotalGateIn", out _));
        Assert.False(root.TryGetProperty("siteTotalGateIn", out _));
        Assert.False(root.TryGetProperty("SiteTotalGateOut", out _));
        Assert.False(root.TryGetProperty("siteTotalGateOut", out _));
        Assert.False(root.TryGetProperty("SiteTodayGateIn", out _));
        Assert.False(root.TryGetProperty("siteTodayGateIn", out _));
        Assert.False(root.TryGetProperty("SiteTodayGateOut", out _));
        Assert.False(root.TryGetProperty("siteTodayGateOut", out _));
        Assert.False(root.TryGetProperty("SiteInReviewCount", out _));
        Assert.False(root.TryGetProperty("siteInReviewCount", out _));
        Assert.False(root.TryGetProperty("SiteOcrVerifiedCount", out _));
        Assert.False(root.TryGetProperty("siteOcrVerifiedCount", out _));
        Assert.False(root.TryGetProperty("SiteTotalCount", out _));
        Assert.False(root.TryGetProperty("siteTotalCount", out _));
    }

    [Fact]
    public async Task GetGateCountsSeriesHandler_NormalizesBucketAndSerializesExpectedJson()
    {
        var repo = new MockVisitRepo();
        var contextAccessor = new MockContextAccessor(new RequestContext(_userId, _clientId, _siteId));
        var handler = new GetGateCountsSeriesHandler(repo, contextAccessor);

        var result = await handler.Handle(new GetGateCountsSeriesQuery(Bucket: "DAY", Tz: "Asia/Kolkata"), CancellationToken.None);

        Assert.Equal(GatePermissions.VisitsRead, contextAccessor.LastRequestedPermission);
        Assert.Equal("day", repo.LastSeriesBucket);
        Assert.Equal("Asia/Kolkata", repo.LastSeriesTz);
        Assert.Equal("day", result.Bucket);

        var point = new GateCountsSeriesPointDto("2026-12-03T00:00:00+05:30", 14, 11, 431);
        var response = new GateCountsSeriesResponse("hour", [point]);
        var json = System.Text.Json.JsonSerializer.Serialize(response);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        Assert.Equal("hour", doc.RootElement.GetProperty("bucket").GetString());
        var item = Assert.Single(doc.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("2026-12-03T00:00:00+05:30", item.GetProperty("at").GetString());
        Assert.Equal(14, item.GetProperty("gateIn").GetInt32());
        Assert.Equal(11, item.GetProperty("gateOut").GetInt32());
        Assert.Equal(431, item.GetProperty("inYard").GetInt32());
    }

    [Fact]
    public void ResolveCountsWindow_ConvertsOffsetsToUtcAndSupportsOpenEndedRanges()
    {
        var now = DateTimeOffset.Parse("2026-12-08T10:00:00Z");
        var istFrom = DateTimeOffset.Parse("2026-12-07T00:00:00+05:30");
        var istTo = DateTimeOffset.Parse("2026-12-07T23:59:59+05:30");

        var (startBoth, endBoth) = VisitRepository.ResolveCountsWindow(null, istFrom, istTo, now);
        Assert.Equal(DateTimeOffset.Parse("2026-12-06T18:30:00Z"), startBoth);
        Assert.Equal(TimeSpan.Zero, startBoth!.Value.Offset);
        Assert.Equal(DateTimeOffset.Parse("2026-12-07T18:29:59Z"), endBoth);
        Assert.Equal(TimeSpan.Zero, endBoth!.Value.Offset);

        var (startOnly, endNull) = VisitRepository.ResolveCountsWindow(null, istFrom, null, now);
        Assert.Equal(DateTimeOffset.Parse("2026-12-06T18:30:00Z"), startOnly);
        Assert.Null(endNull);

        var (startNull, endOnly) = VisitRepository.ResolveCountsWindow(null, null, istTo, now);
        Assert.Null(startNull);
        Assert.Equal(DateTimeOffset.Parse("2026-12-07T18:29:59Z"), endOnly);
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

    private sealed class MockVisitRepo : IVisitRepository
    {
        public Guid LastClientId { get; private set; }
        public Guid LastSiteId { get; private set; }
        public Guid LastUserId { get; private set; }
        public DateTimeOffset? LastDate { get; private set; }
        public bool LastFilterByUser { get; private set; }
        public string? LastSeriesBucket { get; private set; }
        public string? LastSeriesTz { get; private set; }

        public Task<GateCountsSeriesResponse> GetGateCountsSeriesAsync(
            Guid clientId,
            Guid siteId,
            DateTimeOffset? from,
            DateTimeOffset? to,
            string bucket,
            string? tz,
            CancellationToken cancellationToken)
        {
            LastClientId = clientId;
            LastSiteId = siteId;
            LastSeriesBucket = bucket;
            LastSeriesTz = tz;
            return Task.FromResult(new GateCountsSeriesResponse(
                bucket,
                [new("2026-12-03T00:00:00+05:30", 5, 3, 25)]));
        }

        public Task<GateCountsDto> GetGateCountsAsync(
            Guid clientId,
            Guid siteId,
            Guid userId,
            DateTimeOffset? targetDate,
            bool filterByUser,
            CancellationToken cancellationToken)
        {
            LastClientId = clientId;
            LastSiteId = siteId;
            LastUserId = userId;
            LastDate = targetDate;
            LastFilterByUser = filterByUser;

            return Task.FromResult(new GateCountsDto(
                ClientId: clientId,
                SiteId: siteId,
                UserId: userId,
                TotalGateIn: 50,
                TotalGateOut: 40,
                TodayGateIn: 12,
                TodayGateOut: 8,
                GateInReviewCount: 10,
                GateOutReviewCount: 5,
                GateInOcrVerifiedCount: 40,
                GateOutOcrVerifiedCount: 35,
                InReviewCount: 15,
                OcrVerifiedCount: 75,
                TotalCount: 90,
                SiteTotalGateIn: 100,
                SiteTotalGateOut: 80,
                SiteTodayGateIn: 24,
                SiteTodayGateOut: 16,
                SiteInReviewCount: 30,
                SiteOcrVerifiedCount: 150,
                SiteTotalCount: 180,
                ActiveAlert: 17));
        }

        public Task<Visit?> GetForUpdateAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken) => Task.FromResult<Visit?>(null);
        public Task<Visit?> GetVisitByEventIdAsync(Guid clientId, Guid siteId, Guid eventId, CancellationToken cancellationToken) => Task.FromResult<Visit?>(null);
        public Task<GateEvent?> GetEventAsync(Guid clientId, Guid siteId, string visitNumber, GateEventType eventType, CancellationToken cancellationToken) => Task.FromResult<GateEvent?>(null);
        public Task<GateEvent?> GetEventBySourceIdAsync(Guid clientId, Guid siteId, string sourceEventId, CancellationToken cancellationToken) => Task.FromResult<GateEvent?>(null);
        public Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken) => Task.FromResult<VisitDetailsDto?>(null);
        public Task<PagedResult<VisitListItemDto>> SearchAsync(Guid clientId, Guid siteId, VisitSearchCriteria criteria, CancellationToken cancellationToken) => Task.FromResult(new PagedResult<VisitListItemDto>([], 0, 1, 10));
        public Task<PagedResult<GateMovementReportItemDto>> GetMovementReportAsync(Guid clientId, Guid siteId, GateMovementReportCriteria criteria, CancellationToken cancellationToken) => Task.FromResult(new PagedResult<GateMovementReportItemDto>([], 0, 1, 10));
        public Task<StoredImageDto?> GetImageAsync(Guid clientId, Guid siteId, string visitNumber, Guid imageId, CancellationToken cancellationToken) => Task.FromResult<StoredImageDto?>(null);
        public void Add(Visit visit) { }
    }
}
