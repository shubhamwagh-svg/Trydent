using System.Text.Json;
using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;
using CFS.Gate.Application.GateEvents.Command;
using CFS.Gate.Application.GateEvents.Dto;
using CFS.Gate.Application.Images.Dto;
using CFS.Gate.Application.Reports.Dto;
using CFS.Gate.Application.Visits;
using CFS.Gate.Application.Visits.Command;
using CFS.Gate.Application.Visits.Dto;
using CFS.Gate.Application.Visits.Query;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Domain.Enums;
using CFS.Gate.Infrastructure.Repositories;
using Xunit;

namespace CFS.Gate.Test.Features.Visits;

public sealed class GateStatusAndExceptionsTests
{
    private static readonly Guid ClientId = Guid.NewGuid();
    private static readonly Guid SiteId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public void ComputeGateStatusOnEvent_AppliesCreationAndStickyHumanActiveRules()
    {
        // Clean camera read -> Active
        Assert.Equal("Active", VisitGateRulesHelper.ComputeGateStatusOnEvent(
            isManualEntry: false,
            detectedContainerNumber: "MSCU1234567",
            containerConfidence: 0.96m,
            detectedTruckNumber: "MH12AB1234",
            truckConfidence: 0.95m,
            damageFlag: false));

        // Manual entry -> Manual
        Assert.Equal("Manual", VisitGateRulesHelper.ComputeGateStatusOnEvent(
            isManualEntry: true,
            detectedContainerNumber: "MSCU1234567",
            containerConfidence: 1.00m,
            detectedTruckNumber: "MH12AB1234",
            truckConfidence: null,
            damageFlag: false));

        // Unreadable container -> Pending
        Assert.Equal("Pending", VisitGateRulesHelper.ComputeGateStatusOnEvent(
            isManualEntry: false,
            detectedContainerNumber: "UNKNOWN",
            containerConfidence: 0.99m,
            detectedTruckNumber: "MH12AB1234",
            truckConfidence: null,
            damageFlag: false));

        // Low confidence (< 90%) -> Pending
        Assert.Equal("Pending", VisitGateRulesHelper.ComputeGateStatusOnEvent(
            isManualEntry: false,
            detectedContainerNumber: "MSCU1234567",
            containerConfidence: 0.85m,
            detectedTruckNumber: "MH12AB1234",
            truckConfidence: 0.95m,
            damageFlag: false));

        // Low truck confidence (< 90%) -> Pending
        Assert.Equal("Pending", VisitGateRulesHelper.ComputeGateStatusOnEvent(
            isManualEntry: false,
            detectedContainerNumber: "MSCU1234567",
            containerConfidence: 0.95m,
            detectedTruckNumber: "MH12AB1234",
            truckConfidence: 0.82m,
            damageFlag: false));

        // Damage flagged -> Pending
        Assert.Equal("Pending", VisitGateRulesHelper.ComputeGateStatusOnEvent(
            isManualEntry: false,
            detectedContainerNumber: "MSCU1234567",
            containerConfidence: 0.98m,
            detectedTruckNumber: "MH12AB1234",
            truckConfidence: 0.95m,
            damageFlag: true));

        // Gate-out container/truck differs from expected -> Pending
        Assert.Equal("Pending", VisitGateRulesHelper.ComputeGateStatusOnEvent(
            isManualEntry: false,
            detectedContainerNumber: "MSCU7654321",
            containerConfidence: 0.99m,
            detectedTruckNumber: "MH12AB1234",
            truckConfidence: 0.99m,
            damageFlag: false,
            isGateOut: true,
            expectedContainerNumber: "MSCU1234567",
            expectedTruckNumber: "MH12AB1234"));

        // Human set Reviewed must NOT revert back to Pending on subsequent camera event
        Assert.Equal("Reviewed", VisitGateRulesHelper.ComputeGateStatusOnEvent(
            isManualEntry: false,
            detectedContainerNumber: "UNKNOWN",
            containerConfidence: 0.40m,
            detectedTruckNumber: "MH99ZZ9999",
            truckConfidence: 0.50m,
            damageFlag: false,
            isGateOut: true,
            expectedContainerNumber: "MSCU1234567",
            expectedTruckNumber: "MH12AB1234",
            alreadyHumanActive: true));
    }

    [Fact]
    public async Task CreateGateEventHandler_SetsGateStatusGatePassTransporterAndCreatedAudit_AndRespectsStickyActive()
    {
        var now = DateTimeOffset.UtcNow;
        var repo = new InMemoryVisitRepo();
        var deviceRepo = new InMemoryGateDeviceRepo(GateDevice.Create(ClientId, SiteId, "CAM-01", "Gate Camera 1", now));
        var pass = GatePass.Create(
            ClientId,
            SiteId,
            "GP-2026-001",
            "MSCU1234567",
            "40",
            "Loaded",
            "Import",
            "GATE_IN",
            "ACTIVE",
            null,
            "TRANS-PARTNER",
            "FastTrack Logistics",
            null,
            now);
        var passRepo = new InMemoryGatePassRepo(pass);
        var uow = new NoopUnitOfWork();
        var ctx = new StubContextAccessor(new RequestContext(UserId, ClientId, SiteId), "prachi@prosperinfotech.com");

        var handler = new CreateGateEventHandler(
            repo,
            deviceRepo,
            passRepo,
            uow,
            new StubImageStorage(),
            ctx);

        // 1. Low-confidence camera GATE_IN creates Pending visit + CREATED audit + fills GatePassNo & Transporter
        await handler.Handle(new CreateGateEventCommand(
            VisitId: "VIS-STICKY-1",
            EventType: "GATE_IN",
            DeviceId: "CAM-01",
            CapturedAt: now.AddMinutes(-10),
            Containers: [new ContainerInput("MSCU1234567", 0.81m, "40", "FRONT", [])],
            Truck: new TruckInput("MH12AA1111", 0.95m),
            Driver: new DriverInput("Ramesh", "DRV-1", "9876543210", null)), CancellationToken.None);

        var visit = repo.Find("VIS-STICKY-1");
        Assert.NotNull(visit);
        Assert.Equal("Pending", visit!.GateStatus);
        Assert.Null(visit.ReviewStatus);
        Assert.Equal("GP-2026-001", visit.GatePassNo);
        Assert.Equal("FastTrack Logistics", visit.Transporter);
        Assert.Equal("9876543210", visit.DriverMobile);

        var createdAudit = Assert.Single(repo.Audits);
        Assert.Equal("CREATED", createdAudit.Action);
        Assert.Equal("CAMERA", createdAudit.Source);
        Assert.Equal("Pending", createdAudit.NewStatus);
        Assert.Null(createdAudit.PreviousStatus);

        // 2. Human approves (even sending legacy Status="Active") -> Reviewed with ReviewStatus="Approved" and MARK_ACTIVE audit
        var approveHandler = new ApproveVisitCommandHandler(repo, uow, ctx);
        var approveDetails = await approveHandler.Handle(new ApproveVisitCommand(
            "VIS-STICKY-1",
            "Verified physically",
            Status: "Active",
            PreviousStatus: "Pending",
            UpdatedBy: "Prachi Supervisor",
            UpdatedAt: now.AddMinutes(-5),
            ContainerNumber: "MSCU1234567"), CancellationToken.None);

        Assert.Equal("Reviewed", visit.GateStatus);
        Assert.Equal("Approved", visit.ReviewStatus);
        Assert.Equal("Prachi Supervisor", visit.ReviewedByUserName);
        Assert.NotNull(visit.ReviewedAt);
        Assert.Equal("Reviewed", approveDetails.GateStatus);
        Assert.Equal("Prachi Supervisor", approveDetails.ReviewedByUserName);
        Assert.Equal(2, repo.Audits.Count);
        Assert.Contains(repo.Audits, a => a.Action == "MARK_ACTIVE" && a.PreviousStatus == "Pending" && a.NewStatus == "Reviewed" && a.Source == "WEB");

        // 3. Subsequent camera GATE_OUT with low confidence / different truck must NOT revert Reviewed back to Pending
        await handler.Handle(new CreateGateEventCommand(
            VisitId: "VIS-STICKY-1",
            EventType: "GATE_OUT",
            DeviceId: "CAM-01",
            CapturedAt: now.AddMinutes(-1),
            Containers: [new ContainerInput("MSCU1234567", 0.72m, "40", "FRONT", [])],
            Truck: new TruckInput("MH12BB2222", 0.65m),
            Driver: null), CancellationToken.None);

        Assert.Equal("Reviewed", visit.GateStatus);
    }

    [Fact]
    public async Task ManualEntry_SetsManualGateStatusOnGateInAndMixedGateOut_AndReviewStatusRemainsNull()
    {
        var now = DateTimeOffset.UtcNow;
        var repo = new InMemoryVisitRepo();
        var deviceRepo = new InMemoryGateDeviceRepo(
            GateDevice.Create(ClientId, SiteId, "MANUAL", "Manual", now),
            GateDevice.Create(ClientId, SiteId, "CAM-01", "Gate Camera 1", now));
        var handler = new CreateGateEventHandler(
            repo,
            deviceRepo,
            new InMemoryGatePassRepo(),
            new NoopUnitOfWork(),
            new StubImageStorage(),
            new StubContextAccessor(new RequestContext(UserId, ClientId, SiteId), "operator@cfs.com"));

        // 1. Manual Gate-In -> Visit GateStatus = "Manual", ReviewStatus = null
        await handler.Handle(new CreateGateEventCommand(
            VisitId: "VIS-MANUAL-1",
            EventType: "GATE_IN",
            DeviceId: "MANUAL",
            CapturedAt: now.AddMinutes(-10),
            Containers: [new ContainerInput("TEMU1111111", 1.0m, "20", "FRONT", [])],
            Truck: new TruckInput("MH43XY0001"),
            Driver: null), CancellationToken.None);

        var visit = repo.Find("VIS-MANUAL-1");
        Assert.NotNull(visit);
        Assert.Equal("Manual", visit!.GateStatus);
        Assert.Equal("MANUAL", visit.Source);
        Assert.Null(visit.ReviewStatus);
        Assert.Equal("Manual", Assert.Single(visit.Events).GateStatus);
        var audit = Assert.Single(repo.Audits);
        Assert.Equal("CREATED", audit.Action);
        Assert.Equal("MANUAL_ENTRY", audit.Source);
        Assert.Equal("Manual", audit.NewStatus);

        // 2. Mixed visit: Camera Gate-In ("Active") followed by Manual Gate-Out ("Manual")
        await handler.Handle(new CreateGateEventCommand(
            VisitId: "VIS-MIXED-1",
            EventType: "GATE_IN",
            DeviceId: "CAM-01",
            CapturedAt: now.AddMinutes(-8),
            Containers: [new ContainerInput("MSCU5555555", 0.98m, "40", "FRONT", [])],
            Truck: new TruckInput("MH12AB9999", 0.97m),
            Driver: null), CancellationToken.None);

        var mixedVisit = repo.Find("VIS-MIXED-1")!;
        Assert.Equal("Active", mixedVisit.GateStatus);
        Assert.Null(mixedVisit.ReviewStatus);

        await handler.Handle(new CreateGateEventCommand(
            VisitId: "",
            EventType: "GATE_OUT",
            DeviceId: "MANUAL",
            CapturedAt: now.AddMinutes(-2),
            Containers: [new ContainerInput("MSCU5555555", 1.0m, "40", "FRONT", [])],
            Truck: new TruckInput("MH12AB9999"),
            Driver: null), CancellationToken.None);

        Assert.Equal("Manual", mixedVisit.GateStatus);
        Assert.Equal(2, mixedVisit.Events.Count);
        Assert.Equal("Active", mixedVisit.Events.Single(e => e.EventType == GateEventType.GateIn).GateStatus);
        Assert.Equal("Manual", mixedVisit.Events.Single(e => e.EventType == GateEventType.GateOut).GateStatus);
    }

    [Fact]
    public async Task CorrectVisitCommandHandler_ComputesDbDiffs_HandlesNotesOnly_AndSkipsNoOp()
    {
        var now = DateTimeOffset.UtcNow;
        var visit = Visit.Create(ClientId, SiteId, "VIS-CORR-1", "OLD1234567", 0.80m, "20", "MH12AA1111", 0.90m, "Driver", "D1", now);
        visit.SetGateStatus("Pending", now: now);

        var repo = new InMemoryVisitRepo(visit);
        var uow = new NoopUnitOfWork();
        var ctx = new StubContextAccessor(new RequestContext(UserId, ClientId, SiteId), "reviewer@cfs.com");
        var handler = new CorrectVisitCommandHandler(repo, uow, ctx);

        // No changes and no notes -> returns cleanly without writing audit log
        await handler.Handle(new CorrectVisitCommand("VIS-CORR-1", null, null, null, null, null), CancellationToken.None);
        Assert.Empty(repo.Audits);

        // Notes-only edit -> writes 1 MANUAL_CORRECTION audit row
        await handler.Handle(new CorrectVisitCommand("VIS-CORR-1", null, null, null, null, "Checked seal physically"), CancellationToken.None);
        Assert.Single(repo.Audits);
        Assert.Equal("MANUAL_CORRECTION", repo.Audits[0].Action);

        // Field + Status edit with Status="Active" -> computes DB old/new and promotes to Reviewed with reviewer metadata
        var clientTs = now.AddMinutes(1);
        var patched = await handler.Handle(new CorrectVisitCommand(
            "VIS-CORR-1",
            "NEW7654321",
            "40",
            null,
            null,
            "Corrected container & size",
            Status: "Active",
            UpdatedBy: "Senior Reviewer",
            UpdatedAt: clientTs), CancellationToken.None);

        Assert.Equal("Reviewed", visit.GateStatus);
        Assert.Equal("Approved", visit.ReviewStatus);
        Assert.Equal("Senior Reviewer", visit.ReviewedByUserName);
        Assert.NotNull(visit.ReviewedAt);
        Assert.Equal("Reviewed", patched.GateStatus);

        Assert.Equal(2, repo.Audits.Count);
        var latest = repo.Audits[1];
        Assert.Equal("Pending", latest.PreviousStatus);
        Assert.Equal("Reviewed", latest.NewStatus);
        Assert.Equal("NEW7654321", latest.ContainerNumber);
        Assert.Equal("Senior Reviewer", latest.ClientUpdatedBy);
        Assert.Equal(clientTs, latest.ClientUpdatedAt);
        Assert.Equal("WEB", latest.Source);

        using var doc = JsonDocument.Parse(latest.Changes!);
        Assert.Equal("OLD1234567", doc.RootElement.GetProperty("containerNumber").GetProperty("old").GetString());
        Assert.Equal("NEW7654321", doc.RootElement.GetProperty("containerNumber").GetProperty("new").GetString());
        Assert.Equal("Pending", doc.RootElement.GetProperty("status").GetProperty("old").GetString());
        Assert.Equal("Reviewed", doc.RootElement.GetProperty("status").GetProperty("new").GetString());

        // "Keep it in Review" edit (Status="Pending") keeps GateStatus=Pending while saving field edits
        await handler.Handle(new CorrectVisitCommand(
            "VIS-CORR-1",
            null,
            null,
            null,
            "SEAL-777",
            "Keep in review for seal re-check",
            Status: "Pending",
            UpdatedBy: "Senior Reviewer",
            UpdatedAt: clientTs.AddMinutes(1)), CancellationToken.None);

        Assert.Equal("Pending", visit.GateStatus);
        Assert.Equal("SEAL-777", visit.SealNo);
    }

    [Fact]
    public async Task BulkApproveRejectFlag_UpdateGateStatusAndWriteAudits()
    {
        var now = DateTimeOffset.UtcNow;
        var v1 = Visit.Create(ClientId, SiteId, "VIS-B1", "MSCU1111111", 0.85m, "40", "MH01A1111", 0.9m, null, null, now);
        v1.SetGateStatus("Pending", now: now);
        var v2 = Visit.Create(ClientId, SiteId, "VIS-B2", "MSCU2222222", 0.82m, "20", "MH01B2222", 0.9m, null, null, now);
        v2.SetGateStatus("Pending", now: now);

        var repo = new InMemoryVisitRepo(v1, v2);
        var uow = new NoopUnitOfWork();
        var ctx = new StubContextAccessor(new RequestContext(UserId, ClientId, SiteId), "lead@cfs.com");

        var bulkResult = await new BulkApproveVisitsCommandHandler(repo, uow, ctx)
            .Handle(new BulkApproveVisitsCommand(["VIS-B1", "VIS-B2", "MISSING"], "Batch approved", UpdatedBy: "Lead Reviewer"), CancellationToken.None);

        Assert.Equal(2, bulkResult.ApprovedCount);
        Assert.Single(bulkResult.FailedVisitIds);
        Assert.Equal("Reviewed", v1.GateStatus);
        Assert.Equal("Reviewed", v2.GateStatus);
        Assert.Equal("Approved", v1.ReviewStatus);
        Assert.Equal("Lead Reviewer", v1.ReviewedByUserName);
        Assert.Equal(2, repo.Audits.Count(a => a.Action == "MARK_ACTIVE"));

        await new FlagVisitCommandHandler(repo, uow, ctx)
            .Handle(new FlagVisitCommand("VIS-B1", "Re-check seal"), CancellationToken.None);
        Assert.Equal("Pending", v1.GateStatus);
        Assert.Contains(repo.Audits, a => a.VisitId == v1.Id && a.Action == "FLAGGED" && a.NewStatus == "Pending");

        await new RejectVisitCommandHandler(repo, uow, ctx)
            .Handle(new RejectVisitCommand("VIS-B2", "Wrong truck plate"), CancellationToken.None);
        Assert.Equal("Pending", v2.GateStatus);
        Assert.Contains(repo.Audits, a => a.VisitId == v2.Id && a.Action == "REJECTED" && a.NewStatus == "Pending");
    }

    [Fact]
    public void SearchValidator_ValidatesFourGateStatusesCommaListsAndConfidenceBounds()
    {
        var validator = new SearchVisitsValidator();
        var countsValidator = new GetVisitTabCountsValidator();

        Assert.True(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, GateStatus: "Active", MinConfidence: 80, MaxConfidence: 95)).IsValid);
        Assert.True(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, GateStatus: "pending", MinConfidence: 0, MaxConfidence: 100)).IsValid);
        Assert.True(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, GateStatus: "Reviewed")).IsValid);
        Assert.True(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, GateStatus: "Manual")).IsValid);
        Assert.True(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, GateStatus: "Pending,Manual")).IsValid);
        Assert.True(countsValidator.Validate(new GetVisitTabCountsQuery(null, null, null, null, null, null, GateStatus: "Pending, Manual")).IsValid);
        Assert.False(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, GateStatus: "Unknown")).IsValid);
        Assert.False(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, GateStatus: "Active,Unknown")).IsValid);
        Assert.False(countsValidator.Validate(new GetVisitTabCountsQuery(null, null, null, null, null, null, GateStatus: "BadStatus")).IsValid);
        Assert.False(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, MinConfidence: -1)).IsValid);
        Assert.False(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, MaxConfidence: 101)).IsValid);
        Assert.False(validator.Validate(new SearchVisitsQuery(null, null, null, null, null, null, MinConfidence: 90, MaxConfidence: 70)).IsValid);
    }

    [Fact]
    public void FourStatusTabCounts_CommaGateStatusFilter_AndEventLevelMixedVisitFiltering_WorkAccurately()
    {
        var now = DateTimeOffset.UtcNow;

        var activeVisit = Visit.Create(ClientId, SiteId, "VIS-ACT", "ACTU1111111", 0.99m, "20", "MH01A1", 0.99m, null, null, now);
        activeVisit.SetGateStatus("Active", now: now);
        Assert.Null(activeVisit.ReviewStatus);

        var pendingVisit = Visit.Create(ClientId, SiteId, "VIS-PEN", "PENU2222222", 0.70m, "40", "MH01B2", 0.95m, null, null, now);
        pendingVisit.SetGateStatus("Pending", now: now);
        Assert.Null(pendingVisit.ReviewStatus);

        var reviewedVisit = Visit.Create(ClientId, SiteId, "VIS-REV", "REVU3333333", 0.85m, "40", "MH01C3", 0.95m, null, null, now);
        reviewedVisit.Approve(UserId, "Namrata", "Checked", now);
        Assert.Equal("Reviewed", reviewedVisit.GateStatus);
        Assert.Equal("Approved", reviewedVisit.ReviewStatus);

        var manualVisit = Visit.Create(ClientId, SiteId, "VIS-MAN", "MANU4444444", 1.00m, "20", "MH01D4", null, null, null, now);
        manualVisit.SetGateStatus("Manual", now: now);
        Assert.Null(manualVisit.ReviewStatus);

        var listItems = new[] { activeVisit, pendingVisit, reviewedVisit, manualVisit }
            .Select(v => VisitRepository.MapListItem(v))
            .ToList();
        var fourTabCounts = VisitRepository.ComputeTabCounts(listItems);
        Assert.Equal(4, fourTabCounts.All);
        Assert.Equal(1, fourTabCounts.Active);
        Assert.Equal(1, fourTabCounts.Pending);
        Assert.Equal(1, fourTabCounts.Reviewed);
        Assert.Equal(1, fourTabCounts.Manual);

        // Comma-list gateStatus=Pending,Manual on visits query
        var allQ = new[] { activeVisit, pendingVisit, reviewedVisit, manualVisit }.AsQueryable();
        var containersQ = Array.Empty<VisitContainer>().AsQueryable();
        var pendingOrManual = VisitRepository.ApplyVisitFilters(
            allQ, containersQ, ClientId, SiteId,
            new VisitSearchCriteria(null, null, null, null, null, null, 1, 10, GateStatus: "Pending,Manual"),
            includeCreatedByUserFilter: false).ToList();
        Assert.Equal(2, pendingOrManual.Count);
        Assert.Contains(pendingOrManual, v => v.VisitNumber == "VIS-PEN");
        Assert.Contains(pendingOrManual, v => v.VisitNumber == "VIS-MAN");

        // Mixed visit event-level filter: Camera In (Active) + Manual Out (Manual)
        var mixedVisit = Visit.Create(ClientId, SiteId, "VIS-MX", "MIXU5555555", 0.99m, "40", "MH01E5", 0.99m, null, null, now);
        mixedVisit.SetGateStatus("Manual", now: now);
        var evIn = mixedVisit.AddEvent(GateEventType.GateIn, "S-IN", "CAM-01", now.AddHours(-1), UserId, "MIXU5555555", 0.99m, "40", "MH01E5", 0.99m, now, gateStatus: "Active");
        var evOut = mixedVisit.AddEvent(GateEventType.GateOut, "S-OUT", "MANUAL", now, UserId, "MIXU5555555", 1.0m, "40", "MH01E5", null, now, gateStatus: "Manual");

        var evManual = VisitRepository.BuildEventTimeQuery(
            new[] { mixedVisit }.AsQueryable(),
            new[] { evIn, evOut }.AsQueryable(),
            containersQ,
            ClientId,
            SiteId,
            new VisitSearchCriteria(null, null, null, null, null, null, 1, 10, GateStatus: "Manual")).ToList();
        Assert.Single(evManual);
        Assert.Equal("S-OUT", evManual[0].SourceEventId);
    }

    [Fact]
    public void ApplyVisitFiltersAndSort_AndTabCountsAndP3Enrichment_WorkAccurately()
    {
        var now = DateTimeOffset.UtcNow;

        // Visit 1: Gate-In, low confidence (82%), damaged, no gate pass, Pending -> booking & docs enriched from lookup
        var v1 = Visit.Create(ClientId, SiteId, "VIS-1", "TEMU1234567", 0.82m, "40HC", "MH12TR1000", 0.96m, "Driver 1", "D1", now.AddHours(-2));
        v1.SetGateStatus("Pending", now: now.AddHours(-2));
        v1.AddContainer("TEMU1234567", 0.82m, "40HC", "FRONT", now.AddHours(-2), null, true, "GATE_IN", null, null, null, null, false, false, false, null, null, null, null);
        v1.AddEvent(GateEventType.GateIn, "SRC-1", "CAM-1", now.AddHours(-2), UserId, "TEMU1234567", 0.82m, "40HC", "MH12TR1000", 0.96m, now.AddHours(-2));

        // Visit 2: Gate-Out, wrongContainer + documentMismatch (outbound missing approved docs/pass), Active
        var v2 = Visit.Create(ClientId, SiteId, "VIS-2", "MSCU9876543", 0.97m, "20", "MH12TR9999", 0.95m, "Driver 2", "D2", now.AddHours(-1));
        v2.SetGateStatus("Active", UserId, "Ops Lead", now.AddMinutes(-30));
        v2.SetGatePassNo("GP-OUT-99");
        v2.AddContainer("MSCU9876543", 0.97m, "20", "FRONT", now.AddHours(-1), null, false, "GATE_OUT", null, null, null, null, false, false, false, null, null, null, null);
        v2.AddEvent(GateEventType.GateIn, "SRC-2A", "CAM-1", now.AddHours(-5), UserId, "MSCU0000001", 0.98m, "20", "MH12TR0001", 0.98m, now.AddHours(-5));
        v2.AddEvent(GateEventType.GateOut, "SRC-2B", "CAM-2", now.AddMinutes(-5), UserId, "MSCU9876543", 0.97m, "20", "MH12TR9999", 0.95m, now.AddMinutes(-5));

        var enrichment = new VisitRepository.VisitEnrichmentLookup(
            inventoryByContainer: new Dictionary<string, InventoryContainer>(StringComparer.OrdinalIgnoreCase)
            {
                ["TEMU1234567"] = InventoryContainer.Create(ClientId, SiteId, "TEMU1234567", "40HC", "MAERSK", "Full", "Import", "In Yard", "B", "02", "03", "1", "Apex Cargo", "BKG-2026-777", 24000, "SEAL-1", false, now)
            },
            gatePassByNumber: new Dictionary<string, GatePass>(StringComparer.OrdinalIgnoreCase)
            {
                ["GP-OUT-99"] = GatePass.Create(ClientId, SiteId, "GP-OUT-99", "MSCU0000001", "20", "Loaded", "Export", "GATE_OUT", "ACTIVE", null, "DHL", "DHL Freight", null, now)
            },
            latestGatePassByContainer: new Dictionary<string, GatePass>(StringComparer.OrdinalIgnoreCase),
            distinctDocCountByContainer: new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["TEMU1234567"] = 2,
                ["MSCU9876543"] = 1
            },
            taskByContainer: new Dictionary<string, ContainerTaskLocationInfo>(StringComparer.OrdinalIgnoreCase)
            {
                ["TEMU1234567"] = new ContainerTaskLocationInfo("TSK-5001", "TEMU1234567", "B-02-03-1", "AUTO", "ASSIGNED", "DROP", now)
            });

        var dto1 = VisitRepository.MapListItem(v1, enrichment: enrichment);
        Assert.Equal("Pending", dto1.GateStatus);
        Assert.Equal("BKG-2026-777", dto1.BookingNo);
        Assert.Equal("Partial (2/3)", dto1.DocsStatus);
        Assert.Equal("TSK-5001", dto1.TaskId);
        Assert.Equal("Apex Cargo", dto1.Transporter);
        Assert.Contains(dto1.Exceptions!, e => e.Type == VisitGateRulesHelper.ExceptionLowConfidence && e.Severity == "Review");
        Assert.Contains(dto1.Exceptions!, e => e.Type == VisitGateRulesHelper.ExceptionDamaged && e.Severity == "Review");
        Assert.Contains(dto1.Exceptions!, e => e.Type == VisitGateRulesHelper.ExceptionNoGatePass && e.Severity == "Review");

        var details2 = VisitRepository.MapVisitDetails(v2, enrichment: enrichment);
        Assert.Equal("MSCU0000001", details2.ExpectedContainerNumber);
        Assert.Equal("MH12TR0001", details2.ExpectedTruckNumber);
        Assert.Equal("DHL Freight", details2.Transporter);
        Assert.Equal("Partial (1/3)", details2.DocsStatus);
        Assert.Contains(details2.Exceptions!, e => e.Type == VisitGateRulesHelper.ExceptionWrongContainer && e.Severity == "Stop");
        Assert.Contains(details2.Exceptions!, e => e.Type == VisitGateRulesHelper.ExceptionDocumentMismatch && e.Severity == "Stop");

        var dto2 = VisitRepository.MapListItem(v2, enrichment: enrichment);
        var tabCounts = VisitRepository.ComputeTabCounts([dto1, dto2]);
        Assert.Equal(2, tabCounts.All);
        Assert.Equal(1, tabCounts.Active);
        Assert.Equal(1, tabCounts.Pending);
        Assert.Equal(2, tabCounts.Exceptions.Any);
        Assert.Equal(1, tabCounts.Exceptions.LowConfidence);
        Assert.Equal(1, tabCounts.Exceptions.Damaged);
        Assert.Equal(1, tabCounts.Exceptions.NoGatePass);
        Assert.Equal(1, tabCounts.Exceptions.WrongContainer);
        Assert.Equal(1, tabCounts.Exceptions.DocumentMismatch);

        // SQL LINQ filter & sort helpers on queryable
        var visitsQ = new[] { v1, v2 }.AsQueryable();
        var containersQ = Array.Empty<VisitContainer>().AsQueryable();

        var pendingFiltered = VisitRepository.ApplyVisitFilters(
            visitsQ, containersQ, ClientId, SiteId,
            new VisitSearchCriteria(null, null, null, null, null, null, 1, 10, GateStatus: "Pending", Size: "40", MinConfidence: 80, MaxConfidence: 85),
            includeCreatedByUserFilter: false).ToList();
        Assert.Single(pendingFiltered);
        Assert.Equal("VIS-1", pendingFiltered[0].VisitNumber);

        var sortedByEventDesc = VisitRepository.ApplyVisitSort(visitsQ, "-eventAt").ToList();
        Assert.Equal("VIS-2", sortedByEventDesc[0].VisitNumber);

        var sortedByContainerAsc = VisitRepository.ApplyVisitSort(visitsQ, "containerNumber").ToList();
        Assert.Equal("VIS-2", sortedByContainerAsc[0].VisitNumber);

        Assert.True(VisitRepository.MatchesExceptionFilter(dto2.Exceptions, "wrongContainer"));
        Assert.True(VisitRepository.MatchesExceptionFilter(dto2.Exceptions, "any"));
        Assert.False(VisitRepository.MatchesExceptionFilter(dto2.Exceptions, "damaged"));
    }

    private sealed class StubContextAccessor(RequestContext ctx, string userName) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext(string permission) => ctx;
        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) => [ctx];
        public string GetUserName() => userName;
    }

    private sealed class NoopUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
        public void ClearTracking() { }
    }

    private sealed class StubImageStorage : IImageStorage
    {
        public Task<StoredImageUpload> UploadAsync(ImageUploadRequest request, CancellationToken ct) =>
            Task.FromResult(new StoredImageUpload("key", "https://blob.local/img.jpg", "image/jpeg", 10, 10, 10, [1, 2, 3]));
        public Task DeleteAsync(string storageKey, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class InMemoryGateDeviceRepo(params GateDevice[] initial) : IGateDeviceRepository
    {
        private readonly List<GateDevice> _devices = [.. initial];
        public Task<GateDevice?> GetAsync(Guid clientId, Guid siteId, string deviceId, CancellationToken ct) =>
            Task.FromResult(_devices.FirstOrDefault(d => d.ClientId == clientId && d.SiteId == siteId && d.DeviceId == deviceId));
        public Task<IReadOnlyList<GateDevice>> FindByDeviceIdAsync(Guid clientId, IReadOnlyCollection<Guid> siteIds, string deviceId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GateDevice>>(_devices.Where(d => d.ClientId == clientId && siteIds.Contains(d.SiteId) && d.DeviceId == deviceId).ToList());
        public Task<IReadOnlyList<GateDevice>> ListAsync(Guid clientId, Guid siteId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GateDevice>>(_devices.Where(d => d.ClientId == clientId && d.SiteId == siteId).ToList());
        public void Add(GateDevice device) => _devices.Add(device);
    }

    private sealed class InMemoryGatePassRepo(params GatePass[] initial) : IGatePassRepository
    {
        private readonly List<GatePass> _passes = [.. initial];
        public Task<GatePass?> GetByGatePassNumberAsync(Guid clientId, Guid siteId, string gatePassNumber, CancellationToken ct) =>
            Task.FromResult(_passes.FirstOrDefault(p => p.ClientId == clientId && p.SiteId == siteId && p.GatePassNumber == gatePassNumber));
        public Task<GatePass?> GetByGatePassNumberAsync(string gatePassNumber, CancellationToken ct) =>
            Task.FromResult(_passes.FirstOrDefault(p => p.GatePassNumber == gatePassNumber));
        public Task<GatePass?> FindActiveByContainerAsync(Guid clientId, Guid siteId, string containerNumber, string gateType, CancellationToken ct) =>
            Task.FromResult(_passes.FirstOrDefault(p => p.ClientId == clientId && p.SiteId == siteId && p.ContainerNumber == containerNumber && p.GateType == gateType && p.Status == "ACTIVE"));
        public Task<IReadOnlyList<GatePass>> GetActivePassesForSiteAsync(Guid clientId, Guid siteId, string gateType, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GatePass>>(_passes.Where(p => p.ClientId == clientId && p.SiteId == siteId && p.GateType == gateType && p.Status == "ACTIVE").ToList());
        public Task<PagedResult<GatePassListItemDto>> SearchAsync(Guid clientId, Guid siteId, GatePassSearchCriteria criteria, CancellationToken ct) =>
            Task.FromResult(new PagedResult<GatePassListItemDto>([], criteria.Page, criteria.PageSize, 0));
        public void Add(GatePass gatePass) => _passes.Add(gatePass);
        public void Remove(GatePass gatePass) => _passes.Remove(gatePass);
    }

    private sealed class InMemoryVisitRepo(params Visit[] initial) : IVisitRepository
    {
        private readonly List<Visit> _visits = [.. initial];
        public List<VisitAudit> Audits { get; } = [];

        public Visit? Find(string visitNumber) => _visits.FirstOrDefault(v => v.VisitNumber == visitNumber);

        public Task<Visit?> GetForUpdateAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken ct) =>
            Task.FromResult(_visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.VisitNumber == visitNumber));

        public Task<Visit?> GetVisitByEventIdAsync(Guid clientId, Guid siteId, Guid eventId, CancellationToken ct) =>
            Task.FromResult(_visits.FirstOrDefault(v => v.Events.Any(e => e.Id == eventId)));

        public Task<GateEvent?> GetEventAsync(Guid clientId, Guid siteId, string visitNumber, GateEventType eventType, CancellationToken ct) =>
            Task.FromResult(_visits.FirstOrDefault(v => v.VisitNumber == visitNumber)?.Events.FirstOrDefault(e => e.EventType == eventType));

        public Task<GateEvent?> GetEventBySourceIdAsync(Guid clientId, Guid siteId, string sourceEventId, CancellationToken ct) =>
            Task.FromResult(_visits.SelectMany(v => v.Events).FirstOrDefault(e => e.SourceEventId == sourceEventId));

        public Task<VisitDetailsDto?> GetDetailsAsync(Guid clientId, Guid siteId, string visitNumber, CancellationToken ct)
        {
            var v = _visits.FirstOrDefault(x => x.ClientId == clientId && x.SiteId == siteId && x.VisitNumber == visitNumber);
            return Task.FromResult(v is null ? null : VisitRepository.MapVisitDetails(v));
        }

        public Task<Visit?> FindOpenVisitByContainerAsync(Guid clientId, Guid siteId, string containerNumber, CancellationToken ct) =>
            Task.FromResult(_visits.FirstOrDefault(v => v.ClientId == clientId && v.SiteId == siteId && v.DepartedAt == null && v.ContainerNumber == containerNumber));

        public Task<PagedResult<VisitListItemDto>> SearchAsync(Guid clientId, Guid siteId, VisitSearchCriteria criteria, CancellationToken ct) =>
            Task.FromResult(new PagedResult<VisitListItemDto>([], criteria.Page, criteria.PageSize, 0));

        public Task<PagedResult<GateMovementReportItemDto>> GetMovementReportAsync(Guid clientId, Guid siteId, GateMovementReportCriteria criteria, CancellationToken ct) =>
            Task.FromResult(new PagedResult<GateMovementReportItemDto>([], criteria.Page, criteria.PageSize, 0));

        public Task<StoredImageDto?> GetImageAsync(Guid clientId, Guid siteId, string visitNumber, Guid imageId, CancellationToken ct) =>
            Task.FromResult<StoredImageDto?>(null);

        public Task<GateCountsDto> GetGateCountsAsync(Guid clientId, Guid siteId, Guid userId, DateTimeOffset? targetDate, bool filterByUser, CancellationToken ct) =>
            throw new NotImplementedException();

        public void Add(Visit visit) => _visits.Add(visit);
        public void AddAudit(VisitAudit audit) => Audits.Add(audit);
    }
}
