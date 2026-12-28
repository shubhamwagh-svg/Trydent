using CFS.Gate.Api.Endpoints.Visits;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Reports.Dto;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Application.Visits.Query;
using CFS.Gate.Infrastructure.Repositories;
using Xunit;

namespace CFS.Gate.Test;

public sealed class VisitSearchTests
{
    [Fact]
    public void GateEventCreatedByUserIdIsPreservedOnVisit()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var visit = Visit.Create(
            clientId,
            siteId,
            "VISIT-USER-01",
            "MSCU1234567",
            0.98m,
            "40",
            "MH12AB1234",
            0.96m,
            "Driver A",
            "DRV-01",
            DateTimeOffset.UtcNow);

        var gateInEvent = visit.AddEvent(
            GateEventType.GateIn,
            "EVT-IN-01",
            "GATE-01",
            DateTimeOffset.UtcNow,
            userId,
            "MSCU1234567",
            0.98m,
            "40",
            "MH12AB1234",
            0.96m,
            DateTimeOffset.UtcNow);

        Assert.Equal(userId, gateInEvent.CreatedByUserId);
        Assert.Single(visit.Events);
        Assert.Equal(userId, visit.Events[0].CreatedByUserId);
        Assert.Equal(siteId, visit.Events[0].SiteId);
        Assert.Equal(clientId, visit.Events[0].ClientId);
    }

    [Fact]
    public void VisitSearchCriteriaPreservesCreatedByUserIdAndEventType()
    {
        var targetUserId = Guid.NewGuid();
        var criteria = new VisitSearchCriteria(
            VisitNumber: "VISIT-100",
            ContainerNumber: "MSCU1234567",
            TruckNumber: "MH12AB1234",
            Status: "IN_YARD",
            From: DateTimeOffset.UtcNow.AddDays(-1),
            To: DateTimeOffset.UtcNow,
            Page: 1,
            PageSize: 20,
            CreatedByUserId: targetUserId,
            EventType: "GATE_IN");

        Assert.Equal(targetUserId, criteria.CreatedByUserId);
        Assert.Equal("GATE_IN", criteria.EventType);
        Assert.Equal("VISIT-100", criteria.VisitNumber);
    }

    [Fact]
    public void SearchVisitsQueryPreservesCreatedByUserIdAndEventType()
    {
        var targetUserId = Guid.NewGuid();
        var query = new SearchVisitsQuery(
            VisitNumber: "VISIT-200",
            ContainerNumber: null,
            TruckNumber: null,
            Status: "DEPARTED",
            From: null,
            To: null,
            Page: 2,
            PageSize: 10,
            CreatedByUserId: targetUserId,
            EventType: "GATE_OUT");

        Assert.Equal(targetUserId, query.CreatedByUserId);
        Assert.Equal("GATE_OUT", query.EventType);
        Assert.Equal(2, query.Page);
        Assert.Equal(10, query.PageSize);
        Assert.False(query.IncludeImages);
    }

    [Fact]
    public void VisitSearchCriteria_DefaultsIncludeImagesToFalse()
    {
        var criteria = new VisitSearchCriteria(
            VisitNumber: "VISIT-100",
            ContainerNumber: null,
            TruckNumber: null,
            Status: null,
            From: null,
            To: null,
            Page: 1,
            PageSize: 10);

        Assert.False(criteria.IncludeImages);
    }

    [Fact]
    public void VisitSearchCriteria_PreservesIncludeImagesWhenTrue()
    {
        var criteria = new VisitSearchCriteria(
            VisitNumber: "VISIT-100",
            ContainerNumber: null,
            TruckNumber: null,
            Status: null,
            From: null,
            To: null,
            Page: 1,
            PageSize: 10,
            IncludeImages: true);

        Assert.True(criteria.IncludeImages);
    }

    [Fact]
    public async Task SearchVisitsHandler_ForwardsSearchParameterToCriteria()
    {
        var repo = new CapturingVisitRepo();
        var ctx = new StubContextAccessor(new RequestContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
        var handler = new SearchVisitsHandler(repo, ctx);

        await handler.Handle(
            new SearchVisitsQuery(
                VisitNumber: null,
                ContainerNumber: null,
                TruckNumber: null,
                Status: null,
                From: null,
                To: null,
                Page: 1,
                PageSize: 25,
                Search: "MH12AB9999"),
            CancellationToken.None);

        Assert.NotNull(repo.CapturedCriteria);
        Assert.Equal("MH12AB9999", repo.CapturedCriteria!.Search);
    }

    [Fact]
    public void SearchVisitsQuery_PreservesIncludeImagesWhenTrue()
    {
        var query = new SearchVisitsQuery(
            VisitNumber: "VISIT-200",
            ContainerNumber: null,
            TruckNumber: null,
            Status: null,
            From: null,
            To: null,
            Page: 1,
            PageSize: 10,
            IncludeImages: true);

        Assert.True(query.IncludeImages);
    }

    [Fact]
    public async Task SearchVisitsHandler_WhenCreatedByUserIdIsNull_PassesNullCriteriaToFetchAllSiteVisits()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var loggedInUserId = Guid.NewGuid();

        var repo = new CapturingVisitRepo();
        var contextAccessor = new StubContextAccessor(new RequestContext(loggedInUserId, clientId, siteId));
        var handler = new SearchVisitsHandler(repo, contextAccessor);

        var query = new SearchVisitsQuery(
            VisitNumber: null,
            ContainerNumber: null,
            TruckNumber: null,
            Status: null,
            From: null,
            To: null,
            Page: 1,
            PageSize: 10,
            CreatedByUserId: null);

        await handler.Handle(query, CancellationToken.None);

        Assert.Equal(clientId, repo.CapturedClientId);
        Assert.Equal(siteId, repo.CapturedSiteId);
        Assert.NotNull(repo.CapturedCriteria);
        Assert.Null(repo.CapturedCriteria.CreatedByUserId); // Ensures all visits for the site are fetched, irrespective of logged-in user
    }

    [Fact]
    public async Task SearchVisitsHandler_WhenCreatedByUserIdIsExplicitlyProvided_PassesSpecifiedUserId()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var loggedInUserId = Guid.NewGuid();
        var filterUserId = Guid.NewGuid();

        var repo = new CapturingVisitRepo();
        var contextAccessor = new StubContextAccessor(new RequestContext(loggedInUserId, clientId, siteId));
        var handler = new SearchVisitsHandler(repo, contextAccessor);

        var query = new SearchVisitsQuery(
            VisitNumber: null,
            ContainerNumber: null,
            TruckNumber: null,
            Status: null,
            From: null,
            To: null,
            Page: 1,
            PageSize: 10,
            CreatedByUserId: filterUserId);

        await handler.Handle(query, CancellationToken.None);

        Assert.Equal(clientId, repo.CapturedClientId);
        Assert.Equal(siteId, repo.CapturedSiteId);
        Assert.NotNull(repo.CapturedCriteria);
        Assert.Equal(filterUserId, repo.CapturedCriteria.CreatedByUserId);
    }

    [Fact]
    public async Task SearchVisitsHandler_PassesEventFromAndEventToToRepository()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var eventFrom = DateTimeOffset.Parse("2026-12-06T18:30:00Z");
        var eventTo = DateTimeOffset.Parse("2026-12-07T18:29:59Z");

        var repo = new CapturingVisitRepo();
        var contextAccessor = new StubContextAccessor(new RequestContext(Guid.NewGuid(), clientId, siteId));
        var handler = new SearchVisitsHandler(repo, contextAccessor);

        var query = new SearchVisitsQuery(
            VisitNumber: null,
            ContainerNumber: null,
            TruckNumber: null,
            Status: null,
            From: null,
            To: null,
            Page: 1,
            PageSize: 10,
            CreatedByUserId: null,
            EventType: "GATE_OUT",
            IncludeImages: false,
            EventFrom: eventFrom,
            EventTo: eventTo);

        await handler.Handle(query, CancellationToken.None);

        Assert.NotNull(repo.CapturedCriteria);
        Assert.Equal(eventFrom, repo.CapturedCriteria.EventFrom);
        Assert.Equal(eventTo, repo.CapturedCriteria.EventTo);
        Assert.Equal("GATE_OUT", repo.CapturedCriteria.EventType);
    }

    [Fact]
    public void SearchVisitsResponse_OmitsVisitCountWhenNull_AndIncludesItWhenSet()
    {
        var withoutVisitCount = new SearchVisitsResponse([], 1, 10, 48);
        var jsonWithout = System.Text.Json.JsonSerializer.Serialize(withoutVisitCount);
        using (var doc = System.Text.Json.JsonDocument.Parse(jsonWithout))
        {
            Assert.Equal(48, doc.RootElement.GetProperty("TotalCount").GetInt32());
            Assert.False(doc.RootElement.TryGetProperty("VisitCount", out _));
        }

        var withVisitCount = new SearchVisitsResponse([], 1, 10, 274, VisitCount: 240);
        var jsonWith = System.Text.Json.JsonSerializer.Serialize(withVisitCount);
        using (var doc = System.Text.Json.JsonDocument.Parse(jsonWith))
        {
            Assert.Equal(274, doc.RootElement.GetProperty("TotalCount").GetInt32());
            Assert.Equal(240, doc.RootElement.GetProperty("VisitCount").GetInt32());
        }
    }

    [Fact]
    public void BuildEventTimeQuery_IncludesCrossDayGateOuts_SplitsRoundTrips_AndSortsNewestFirst()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var dec5 = DateTimeOffset.Parse("2026-12-05T10:00:00Z");
        var beforeRange = DateTimeOffset.Parse("2026-12-06T18:29:59Z");
        var rangeStart = DateTimeOffset.Parse("2026-12-06T18:30:00Z");
        var dec7MorningIn = DateTimeOffset.Parse("2026-12-07T04:00:00Z");
        var dec7CrossDayOut = DateTimeOffset.Parse("2026-12-07T09:00:00Z");
        var dec7NoonIn = DateTimeOffset.Parse("2026-12-07T11:00:00Z");
        var dec7AfternoonOut = DateTimeOffset.Parse("2026-12-07T14:00:00Z");
        var rangeEnd = DateTimeOffset.Parse("2026-12-07T18:29:59Z");
        var afterRange = DateTimeOffset.Parse("2026-12-07T18:30:00Z");

        // 1. Cross-day visit: entered 5 Dec, departed 7 Dec
        var crossDayVisit = Visit.Create(clientId, siteId, "V-CROSS", "MSCU1111111", 0.99m, "40HC", "MH01AA1111", 0.99m, null, null, dec5);
        crossDayVisit.AddEvent(GateEventType.GateIn, "EV-CROSS-IN", "CAM-1", dec5, userId, "MSCU1111111", 0.99m, "40HC", "MH01AA1111", 0.99m, dec5);
        crossDayVisit.AddEvent(GateEventType.GateOut, "EV-CROSS-OUT", "CAM-2", dec7CrossDayOut, userId, "MSCU1111111", 0.99m, "40HC", "MH01AA1111", 0.99m, dec7CrossDayOut);

        // 2. Same-day round-trip visit: both GateIn and GateOut on 7 Dec
        var sameDayVisit = Visit.Create(clientId, siteId, "V-SAME", "MAEU2222222", 0.99m, "20GP", "MH01BB2222", 0.99m, null, null, dec7MorningIn);
        sameDayVisit.AddEvent(GateEventType.GateIn, "EV-SAME-IN", "CAM-1", dec7MorningIn, userId, "MAEU2222222", 0.99m, "20GP", "MH01BB2222", 0.99m, dec7MorningIn);
        sameDayVisit.AddEvent(GateEventType.GateOut, "EV-SAME-OUT", "CAM-2", dec7AfternoonOut, userId, "MAEU2222222", 0.99m, "20GP", "MH01BB2222", 0.99m, dec7AfternoonOut);

        // 3. Single GateIn on 7 Dec (still in yard)
        var inYardVisit = Visit.Create(clientId, siteId, "V-INYARD", "CMAU3333333", 0.99m, "40HC", "MH01CC3333", 0.99m, null, null, dec7NoonIn);
        inYardVisit.AddEvent(GateEventType.GateIn, "EV-INYARD-IN", "CAM-1", dec7NoonIn, userId, "CMAU3333333", 0.99m, "40HC", "MH01CC3333", 0.99m, dec7NoonIn);

        // 4. Out-of-range events (1s before start and 1s after end)
        var beforeVisit = Visit.Create(clientId, siteId, "V-BEFORE", "HLCU4444444", 0.99m, "40HC", "MH01DD4444", 0.99m, null, null, beforeRange);
        beforeVisit.AddEvent(GateEventType.GateIn, "EV-BEFORE-IN", "CAM-1", beforeRange, userId, "HLCU4444444", 0.99m, "40HC", "MH01DD4444", 0.99m, beforeRange);
        beforeVisit.AddEvent(GateEventType.GateOut, "EV-AFTER-OUT", "CAM-2", afterRange, userId, "HLCU4444444", 0.99m, "40HC", "MH01DD4444", 0.99m, afterRange);

        var visits = new[] { crossDayVisit, sameDayVisit, inYardVisit, beforeVisit }.AsQueryable();
        var events = new[] { crossDayVisit, sameDayVisit, inYardVisit, beforeVisit }.SelectMany(v => v.Events).AsQueryable();
        var visitContainers = Array.Empty<VisitContainer>().AsQueryable();

        // Check GATE_IN in range -> 2 events (sameDay In, inYard In)
        var gateInCriteria = new VisitSearchCriteria(null, null, null, null, null, null, 1, 10, EventType: "GATE_IN", EventFrom: rangeStart, EventTo: rangeEnd);
        var gateInEvents = VisitRepository.BuildEventTimeQuery(visits, events, visitContainers, clientId, siteId, gateInCriteria)
            .OrderByDescending(e => e.CapturedAt)
            .ToList();
        Assert.Equal(2, gateInEvents.Count);
        Assert.All(gateInEvents, e => Assert.Equal(GateEventType.GateIn, e.EventType));

        // Check GATE_OUT in range -> 2 events (crossDay Out from 5 Dec visit + sameDay Out)
        var gateOutCriteria = new VisitSearchCriteria(null, null, null, null, null, null, 1, 10, EventType: "GATE_OUT", EventFrom: rangeStart, EventTo: rangeEnd);
        var gateOutEvents = VisitRepository.BuildEventTimeQuery(visits, events, visitContainers, clientId, siteId, gateOutCriteria)
            .OrderByDescending(e => e.CapturedAt)
            .ToList();
        Assert.Equal(2, gateOutEvents.Count);
        Assert.Contains(gateOutEvents, e => e.VisitId == crossDayVisit.Id && e.EventType == GateEventType.GateOut);
        Assert.Contains(gateOutEvents, e => e.VisitId == sameDayVisit.Id && e.EventType == GateEventType.GateOut);

        // Check All events (no eventType) -> 4 events = 2 + 2, 3 distinct visits, sorted newest CapturedAt first
        var allCriteria = new VisitSearchCriteria(null, null, null, null, null, null, 1, 10, EventType: null, EventFrom: rangeStart, EventTo: rangeEnd);
        var allEvents = VisitRepository.BuildEventTimeQuery(visits, events, visitContainers, clientId, siteId, allCriteria)
            .OrderByDescending(e => e.CapturedAt)
            .ThenByDescending(e => e.Id)
            .ToList();
        Assert.Equal(gateInEvents.Count + gateOutEvents.Count, allEvents.Count);
        Assert.Equal(3, allEvents.Select(e => e.VisitId).Distinct().Count());
        Assert.Equal(["EV-SAME-OUT", "EV-INYARD-IN", "EV-CROSS-OUT", "EV-SAME-IN"], allEvents.Select(e => e.SourceEventId).ToArray());
        Assert.All(allEvents, e => Assert.True(e.CapturedAt >= rangeStart && e.CapturedAt <= rangeEnd));

        // Verify MapListItemForEvent splits sameDayVisit into 2 separate items, each with 1 event
        var visitLookup = visits.ToDictionary(v => v.Id);
        var mappedItems = allEvents.Select(e => VisitRepository.MapListItemForEvent(visitLookup[e.VisitId], e)).ToList();
        Assert.Equal(4, mappedItems.Count);
        Assert.All(mappedItems, item => Assert.Single(item.Events));
        Assert.Equal("EV-CROSS-OUT", mappedItems[2].Events[0].SourceEventId);
        Assert.Equal("GATE_OUT", mappedItems[2].Events[0].EventType);
        Assert.Equal("V-CROSS", mappedItems[2].VisitId);
    }

    [Fact]
    public void SearchVisitsValidator_RejectsEventToEarlierThanEventFrom()
    {
        var validator = new SearchVisitsValidator();
        var eventFrom = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        var eventTo = new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

        var invalidQuery = new SearchVisitsQuery(
            null, null, null, null, null, null, 1, 10,
            EventFrom: eventFrom,
            EventTo: eventTo);

        Assert.False(validator.Validate(invalidQuery).IsValid);

        var openEndedQuery = new SearchVisitsQuery(
            null, null, null, null, null, null, 1, 10,
            EventFrom: eventFrom,
            EventTo: null);

        Assert.True(validator.Validate(openEndedQuery).IsValid);
    }

    [Fact]
    public void MapListItemForEvent_IsolatesSingleEventImagesAndCreator()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var gateInUserId = Guid.NewGuid();
        var gateOutUserId = Guid.NewGuid();
        var dec5 = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var dec9 = new DateTimeOffset(2026, 12, 9, 8, 22, 35, TimeSpan.Zero);

        var visit = Visit.Create(
            clientId,
            siteId,
            "VISIT-20261205-TEST01",
            "TGBU4264959",
            0.99m,
            "40",
            "MH12AB1234",
            0.95m,
            "Driver A",
            "DRV-1",
            dec5);

        visit.AddContainer("TGBU4264959", 0.99m, "40", "SINGLE", dec5);

        var gateInEvent = visit.AddEvent(
            GateEventType.GateIn,
            "EVT-IN-01",
            "EDGE-01",
            dec5,
            gateInUserId,
            "TGBU4264959",
            0.99m,
            "40",
            "MH12AB1234",
            0.95m,
            dec5);
        var inContainer = gateInEvent.AddContainer("TGBU4264959", 0.99m, "40", "SINGLE", dec5);
        gateInEvent.AddImage(inContainer, ImageType.Front, "cam-in", dec5, "key-in", "https://example.com/in.jpg", "image/jpeg", 100, 800, 600, new byte[32]);

        var gateOutEvent = visit.AddEvent(
            GateEventType.GateOut,
            "EVT-OUT-01",
            "EDGE-01",
            dec9,
            gateOutUserId,
            "TGBU4264959",
            0.99m,
            "40",
            "MH12AB1234",
            0.95m,
            dec9);
        var outContainer = gateOutEvent.AddContainer("TGBU4264959", 0.99m, "40", "SINGLE", dec9);
        gateOutEvent.AddImage(outContainer, ImageType.Front, "cam-out", dec9, "key-out", "https://example.com/out.jpg", "image/jpeg", 200, 800, 600, new byte[32]);

        var mappedOut = VisitRepository.MapListItemForEvent(visit, gateOutEvent);
        var mappedIn = VisitRepository.MapListItemForEvent(visit, gateInEvent);

        var outEvt = Assert.Single(mappedOut.Events);
        Assert.Equal("GATE_OUT", outEvt.EventType);
        Assert.Equal(gateOutUserId, mappedOut.CreatedByUserId);
        Assert.Equal("https://example.com/out.jpg", Assert.Single(Assert.Single(mappedOut.Containers).Images).ImageUrl);

        var inEvt = Assert.Single(mappedIn.Events);
        Assert.Equal("GATE_IN", inEvt.EventType);
        Assert.Equal(gateInUserId, mappedIn.CreatedByUserId);
        Assert.Equal("https://example.com/in.jpg", Assert.Single(Assert.Single(mappedIn.Containers).Images).ImageUrl);
    }

    [Fact]
    public async Task GetVisitHandler_ForwardsOptionalEventTypeToRepository()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var repo = new CapturingVisitRepo();
        var contextAccessor = new StubContextAccessor(new RequestContext(Guid.NewGuid(), clientId, siteId));
        var handler = new GetVisitHandler(repo, contextAccessor);

        await handler.Handle(new GetVisitQuery("VISIT-20261208-1870D07E"), CancellationToken.None);
        Assert.Equal("VISIT-20261208-1870D07E", repo.CapturedVisitNumber);
        Assert.Null(repo.CapturedDetailsEventType);

        await handler.Handle(new GetVisitQuery("VISIT-20261208-1870D07E", "GATE_OUT"), CancellationToken.None);
        Assert.Equal("GATE_OUT", repo.CapturedDetailsEventType);
    }

    [Fact]
    public void GetVisitValidator_AcceptsValidOrNullEventType_AndRejectsInvalid()
    {
        var validator = new GetVisitValidator();

        Assert.True(validator.Validate(new GetVisitQuery("VISIT-1")).IsValid);
        Assert.True(validator.Validate(new GetVisitQuery("VISIT-1", "")).IsValid);
        Assert.True(validator.Validate(new GetVisitQuery("VISIT-1", "GATE_IN")).IsValid);
        Assert.True(validator.Validate(new GetVisitQuery("VISIT-1", "GATE_OUT")).IsValid);
        Assert.True(validator.Validate(new GetVisitQuery("VISIT-1", "out")).IsValid);
        Assert.True(validator.Validate(new GetVisitQuery("VISIT-1", "arrival")).IsValid);

        Assert.False(validator.Validate(new GetVisitQuery("VISIT-1", "INVALID_TYPE")).IsValid);
        Assert.False(validator.Validate(new GetVisitQuery("")).IsValid);
    }

    [Fact]
    public void MapVisitDetails_WhenEventTypeProvided_ReturnsImagesOnlyForThatEventType_WhileKeepingNullBehaviorUnchanged()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var dec8 = new DateTimeOffset(2026, 12, 8, 10, 12, 37, TimeSpan.Zero);
        var dec10 = new DateTimeOffset(2026, 12, 10, 4, 33, 11, TimeSpan.Zero);

        var visit = Visit.Create(
            clientId,
            siteId,
            "VISIT-20261208-1870D07E",
            "HLHU8555341",
            0.99m,
            "40",
            "NA",
            null,
            null,
            null,
            dec8);
        visit.AddContainer("HLHU8555341", 0.99m, "40", "SINGLE", dec8);

        var gateIn = visit.AddEvent(GateEventType.GateIn, "EVT-IN", "EDGE-01", dec8, userId, "HLHU8555341", 0.99m, "40", "NA", null, dec8);
        var inC = gateIn.AddContainer("HLHU8555341", 0.99m, "40", "SINGLE", dec8);
        gateIn.AddImage(inC, ImageType.Front, "gate-in-1", dec8, "k-in-1", "https://img/in-front.jpg", "image/jpeg", 100, 1280, 720, new byte[32]);
        gateIn.AddImage(inC, ImageType.Left, "gate-in-2", dec8, "k-in-2", "https://img/in-left.jpg", "image/jpeg", 100, 1280, 720, new byte[32]);

        var gateOut = visit.AddEvent(GateEventType.GateOut, "EVT-OUT", "EDGE-01", dec10, userId, "HLHU8555341", 0.99m, "40", "NA", null, dec10);
        var outC = gateOut.AddContainer("HLHU8555341", 0.99m, "40", "SINGLE", dec10);
        gateOut.AddImage(outC, ImageType.Front, "gate-out-1", dec10, "k-out-1", "https://img/out-front.jpg", "image/jpeg", 100, 1280, 720, new byte[32]);
        gateOut.AddImage(outC, ImageType.Rear, "gate-out-3", dec10, "k-out-3", "https://img/out-rear.jpg", "image/jpeg", 100, 1280, 720, new byte[32]);

        // 1. Default (eventType = null): returns all 4 images across both events (unchanged)
        var allDetails = VisitRepository.MapVisitDetails(visit);
        Assert.Equal(2, allDetails.Events.Count);
        Assert.Equal(2, allDetails.Events[0].Images.Count);
        Assert.Equal(2, allDetails.Events[1].Images.Count);
        Assert.Equal(4, Assert.Single(allDetails.Containers).Images.Count);

        // 2. eventType = GATE_OUT: keeps both events for timeline context, but returns only GATE_OUT images
        var gateOutDetails = VisitRepository.MapVisitDetails(visit, "GATE_OUT");
        Assert.Equal(2, gateOutDetails.Events.Count);
        Assert.Equal("GATE_IN", gateOutDetails.Events[0].EventType);
        Assert.Empty(gateOutDetails.Events[0].Images);
        Assert.Equal("GATE_OUT", gateOutDetails.Events[1].EventType);
        Assert.Equal(2, gateOutDetails.Events[1].Images.Count);
        var outContainerImages = Assert.Single(gateOutDetails.Containers).Images;
        Assert.Equal(2, outContainerImages.Count);
        Assert.All(outContainerImages, img => Assert.StartsWith("gate-out-", img.CameraId));

        // 3. eventType = GATE_IN: keeps both events, returns only GATE_IN images
        var gateInDetails = VisitRepository.MapVisitDetails(visit, "GATE_IN");
        Assert.Equal(2, gateInDetails.Events.Count);
        Assert.Equal(2, gateInDetails.Events[0].Images.Count);
        Assert.Empty(gateInDetails.Events[1].Images);
        var inContainerImages = Assert.Single(gateInDetails.Containers).Images;
        Assert.Equal(2, inContainerImages.Count);
        Assert.All(inContainerImages, img => Assert.StartsWith("gate-in-", img.CameraId));
    }

    private sealed class CapturingVisitRepo : IVisitRepository
    {
        public Guid CapturedClientId { get; private set; }
        public Guid CapturedSiteId { get; private set; }
        public VisitSearchCriteria? CapturedCriteria { get; private set; }
        public string? CapturedVisitNumber { get; private set; }
        public string? CapturedDetailsEventType { get; private set; }

        public Task<PagedResult<VisitListItemDto>> SearchAsync(Guid clientId, Guid siteId, VisitSearchCriteria criteria, CancellationToken cancellationToken)
        {
            CapturedClientId = clientId;
            CapturedSiteId = siteId;
            CapturedCriteria = criteria;
            return Task.FromResult(new PagedResult<VisitListItemDto>([], criteria.Page, criteria.PageSize, 0));
        }

        public Task<Visit?> GetForUpdateAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken) => Task.FromResult<Visit?>(null);
        public Task<Visit?> GetVisitByEventIdAsync(Guid clientId, Guid siteId, Guid eventId, CancellationToken cancellationToken) => Task.FromResult<Visit?>(null);
        public Task<GateEvent?> GetEventAsync(Guid clientId, Guid siteId, string visitNumber, GateEventType eventType, CancellationToken cancellationToken) => Task.FromResult<GateEvent?>(null);
        public Task<GateEvent?> GetEventBySourceIdAsync(Guid clientId, Guid siteId, string sourceEventId, CancellationToken cancellationToken) => Task.FromResult<GateEvent?>(null);
        public Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken cancellationToken)
            => GetDetailsAsync(clientId, siteId, visitNumber, null, cancellationToken);
        public Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, string? eventType, CancellationToken cancellationToken)
        {
            CapturedClientId = clientId;
            CapturedSiteId = siteId;
            CapturedVisitNumber = visitNumber;
            CapturedDetailsEventType = eventType;
            return Task.FromResult<VisitDetailsDto?>(null);
        }
        public Task<PagedResult<GateMovementReportItemDto>> GetMovementReportAsync(Guid clientId, Guid siteId, GateMovementReportCriteria criteria, CancellationToken cancellationToken) => Task.FromResult(new PagedResult<GateMovementReportItemDto>([], 0, 1, 10));
        public Task<StoredImageDto?> GetImageAsync(Guid clientId, Guid siteId, string visitNumber, Guid imageId, CancellationToken cancellationToken) => Task.FromResult<StoredImageDto?>(null);
        public Task<GateCountsDto> GetGateCountsAsync(Guid clientId, Guid siteId, Guid userId, DateTimeOffset? targetDate, bool filterByUser, CancellationToken cancellationToken) => Task.FromResult(new GateCountsDto(clientId, siteId, userId, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
        public void Add(Visit visit) { }
    }

    private sealed class StubContextAccessor(RequestContext context) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext(string permission) => context;
        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) => [context];
    }
}
