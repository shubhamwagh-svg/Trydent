using System.Net;
using System.Net.Http;
using System.Text.Json;
using CFS.Gate.Api.Endpoints.Inventory.Containers;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Common.Security;
using CFS.Gate.Application.Inventory.Commands;
using CFS.Gate.Application.Inventory.HighRisk;
using CFS.Gate.Application.Inventory.Models;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Domain.Exceptions;
using CFS.Gate.Infrastructure.Data;
using CFS.Gate.Infrastructure.Repositories;
using CFS.Gate.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CFS.Gate.Test.Features.Inventory;

public sealed class HighRiskContainersTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    [Fact]
    public void EfModel_MapsHighRiskTablesAndColumns()
    {
        var options = new DbContextOptionsBuilder<GateDbContext>()
            .UseNpgsql("Host=localhost;Database=test;Username=postgres;Password=postgres")
            .Options;

        using var db = new GateDbContext(options);

        var hrType = db.Model.FindEntityType(typeof(HighRiskContainer));
        Assert.NotNull(hrType);
        Assert.Equal("high_risk_containers", hrType!.GetTableName());
        Assert.Equal("container_no", hrType.FindProperty(nameof(HighRiskContainer.ContainerNo))?.GetColumnName());
        Assert.Equal("emails_json", hrType.FindProperty(nameof(HighRiskContainer.EmailsJson))?.GetColumnName());
        Assert.Equal("is_active", hrType.FindProperty(nameof(HighRiskContainer.IsActive))?.GetColumnName());

        var logType = db.Model.FindEntityType(typeof(HighRiskContainerLog));
        Assert.NotNull(logType);
        Assert.Equal("high_risk_container_logs", logType!.GetTableName());
        Assert.Equal("mail_sent", logType.FindProperty(nameof(HighRiskContainerLog.MailSent))?.GetColumnName());

        var deliveryType = db.Model.FindEntityType(typeof(HighRiskAlertDelivery));
        Assert.NotNull(deliveryType);
        Assert.Equal("high_risk_alert_deliveries", deliveryType!.GetTableName());
        Assert.Equal("recipients_json", deliveryType.FindProperty(nameof(HighRiskAlertDelivery.RecipientsJson))?.GetColumnName());
    }

    [Fact]
    public void DomainRules_NormalizeAndValidateCategoryEmailsSubjectAndNotes()
    {
        Assert.Equal("MSCU1234567", HighRiskConstants.NormalizeContainerNo("  mscu 123456 7 "));
        Assert.Equal("Expensive Material", HighRiskConstants.ValidateAndNormalizeCategory("expensive material"));
        Assert.Equal("Specific Customer", HighRiskConstants.ValidateAndNormalizeCategory("SPECIFIC CUSTOMER"));

        var emails = HighRiskConstants.ValidateAndNormalizeEmails([" Ops@cfs.test ", "ops@cfs.test", "sec@cfs.test"]);
        Assert.Equal(2, emails.Count);

        Assert.Throws<DomainRuleException>(() => HighRiskConstants.ValidateAndNormalizeCategory("Unknown"));
        Assert.Throws<DomainRuleException>(() => HighRiskConstants.ValidateAndNormalizeEmails([]));
        Assert.Throws<DomainRuleException>(() => HighRiskConstants.ValidateAndNormalizeEmails(["not-an-email"]));
        Assert.Throws<DomainRuleException>(() => HighRiskConstants.ValidateAndNormalizeSubject(new string('s', 201)));
        Assert.Throws<DomainRuleException>(() => HighRiskConstants.ValidateAndNormalizeNotes(new string('n', 501)));
    }

    [Fact]
    public async Task Handlers_SupportCrud_Enforce409Conflict_AndReactivateSoftDeletedRecords()
    {
        var repo = new InMemoryHighRiskRepository();
        var clientId = Guid.NewGuid();
        var siteA = Guid.NewGuid();
        var siteB = Guid.NewGuid();

        var handlerA = new HighRiskQueryAndCommandHandlers(repo, new FakeRequestContextAccessor(new RequestContext(Guid.NewGuid(), clientId, siteA)));
        var handlerB = new HighRiskQueryAndCommandHandlers(repo, new FakeRequestContextAccessor(new RequestContext(Guid.NewGuid(), clientId, siteB)));

        // 1. Add
        var created = await handlerA.Handle(
            new AddHighRiskContainerCommand(
                " mscu 123456 7 ",
                "Expensive Material",
                "High value cargo",
                ["ops1@cfs.test", "ops2@cfs.test", "OPS1@cfs.test"],
                "Check seal"),
            CancellationToken.None);

        Assert.Equal("MSCU1234567", created.ContainerNo);
        Assert.Equal(2, created.Emails.Count);
        Assert.True(created.IsActive);
        Assert.Single(created.Logs);
        Assert.Equal(HighRiskConstants.ActionAdded, created.Logs[0].Action);

        // 2. Duplicate active on same site -> 409 ConflictException
        await Assert.ThrowsAsync<ConflictException>(() =>
            handlerA.Handle(
                new AddHighRiskContainerCommand("MSCU1234567", "Other", null, ["dup@cfs.test"], null),
                CancellationToken.None));

        // 3. Same container allowed on another site
        var siteBCreated = await handlerB.Handle(
            new AddHighRiskContainerCommand("MSCU1234567", "Other", null, ["siteb@cfs.test"], null),
            CancellationToken.None);
        Assert.Equal("MSCU1234567", siteBCreated.ContainerNo);
        Assert.Equal("Other", siteBCreated.Category);

        // 4. Invalid payload maps DomainRuleException -> BadRequestException (400)
        await Assert.ThrowsAsync<BadRequestException>(() =>
            handlerA.Handle(
                new AddHighRiskContainerCommand("MSCU7654321", "InvalidCat", null, ["a@cfs.test"], null),
                CancellationToken.None));

        // 5. PUT update creates diff log
        var updated = await handlerA.Handle(
            new UpdateHighRiskContainerCommand(
                "MSCU1234567",
                "Specific Customer",
                "VIP Client",
                ["vip@cfs.test"],
                "Priority escort"),
            CancellationToken.None);

        Assert.Equal("Specific Customer", updated.Category);
        Assert.Single(updated.Emails);
        Assert.Contains(updated.Logs, l => l.Action == HighRiskConstants.ActionUpdated && l.Details.Contains("Category:"));

        // 6. Soft-delete removes from active lookup, preserves audit trail
        await handlerA.Handle(new RemoveHighRiskContainerCommand("MSCU1234567"), CancellationToken.None);
        var lookupAfterDelete = await handlerA.Handle(new GetHighRiskLookupQuery(), CancellationToken.None);
        Assert.Empty(lookupAfterDelete.Items);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handlerA.Handle(new GetHighRiskContainerQuery("MSCU1234567"), CancellationToken.None));

        var inactive = await handlerA.Handle(new GetHighRiskContainerQuery("MSCU1234567", IncludeInactive: true), CancellationToken.None);
        Assert.False(inactive.IsActive);
        Assert.Contains(inactive.Logs, l => l.Action == HighRiskConstants.ActionRemoved);

        // 7. Re-add reactivates without losing history
        var reactivated = await handlerA.Handle(
            new AddHighRiskContainerCommand("MSCU1234567", "Fragile / Sensitive", null, ["fragile@cfs.test"], null),
            CancellationToken.None);
        Assert.True(reactivated.IsActive);
        Assert.Equal("Fragile / Sensitive", reactivated.Category);
        Assert.True(reactivated.Logs.Count >= 4);
    }

    [Fact]
    public async Task ActivityTriggerService_RecordsSentPartialAndFailed_AndNeverThrows()
    {
        var repo = new InMemoryHighRiskRepository();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        await repo.AddAsync(clientId, siteId, "MSCU9999999", "Fragile / Sensitive", "Glass", ["ok@cfs.test", "bad@cfs.test"], null, "admin", CancellationToken.None);

        var spy = new FakeAlertsInternalClient();
        var svc = new HighRiskActivityTriggerService(repo, spy, NullLogger<HighRiskActivityTriggerService>.Instance);

        // Non-high-risk container -> no-op
        await svc.NotifyIfHighRiskAsync(
            new HighRiskActivityEventNotification(clientId, siteId, "XXXX0000000", "GATE_IN", "Gated in", "op", DateTimeOffset.UtcNow),
            CancellationToken.None);
        Assert.Empty(spy.RaiseRequests);

        // Partial delivery
        spy.NextEmailOutcomes =
        [
            new HighRiskRecipientOutcomeDto("ok@cfs.test", HighRiskConstants.DeliverySent, DateTimeOffset.UtcNow, null),
            new HighRiskRecipientOutcomeDto("bad@cfs.test", HighRiskConstants.DeliveryFailed, null, "Mailbox full")
        ];
        await svc.NotifyIfHighRiskAsync(
            new HighRiskActivityEventNotification(clientId, siteId, "MSCU9999999", "GATE_IN", "Gated in at Lane 1", "gate-op", DateTimeOffset.UtcNow, "GATE-01"),
            CancellationToken.None);

        Assert.Single(spy.RaiseRequests);
        Assert.Equal("HIGH_RISK_CONTAINER_ACTIVITY", spy.RaiseRequests[0].Code);

        var partial = await repo.GetAlertDeliveriesAsync(siteId, "MSCU9999999", "PARTIAL", null, null, 1, 10, CancellationToken.None);
        var partialItem = Assert.Single(partial.Items);
        Assert.True(partialItem.MailSent);
        Assert.Equal(2, partialItem.Recipients.Count);

        // Full SENT
        spy.NextEmailOutcomes =
        [
            new HighRiskRecipientOutcomeDto("ok@cfs.test", HighRiskConstants.DeliverySent, DateTimeOffset.UtcNow, null),
            new HighRiskRecipientOutcomeDto("bad@cfs.test", HighRiskConstants.DeliverySent, DateTimeOffset.UtcNow, null)
        ];
        await svc.NotifyIfHighRiskAsync(
            new HighRiskActivityEventNotification(clientId, siteId, "MSCU9999999", "YARD_MOVE", "Moved to B-10-A-1", "stacker", DateTimeOffset.UtcNow, "B-10-A-1"),
            CancellationToken.None);

        var sent = await repo.GetAlertDeliveriesAsync(siteId, "MSCU9999999", "SENT", null, null, 1, 10, CancellationToken.None);
        Assert.Single(sent.Items);

        // Upstream failure -> non-blocking & FAILED recorded
        spy.ThrowOnSendEmails = true;
        await svc.NotifyIfHighRiskAsync(
            new HighRiskActivityEventNotification(clientId, siteId, "MSCU9999999", "HOLD_PLACED", "Customs Hold", "customs", DateTimeOffset.UtcNow),
            CancellationToken.None);

        var failed = await repo.GetAlertDeliveriesAsync(siteId, "MSCU9999999", "FAILED", null, null, 1, 10, CancellationToken.None);
        var failedItem = Assert.Single(failed.Items);
        Assert.False(failedItem.MailSent);
        Assert.Contains("SMTP timeout", failedItem.ErrorMessage ?? string.Empty);

        var logs = await repo.GetContainerLogsAsync(siteId, "MSCU9999999", 1, 20, CancellationToken.None);
        Assert.Contains(logs.Items, l => l.EventType == "GATE_IN" && l.MailSent == true);
        Assert.Contains(logs.Items, l => l.EventType == "HOLD_PLACED" && l.MailSent == false);
    }

    [Fact]
    public async Task InventoryHandlers_And_AlertsInternalClient_FireHighRiskEventsNonBlockingly()
    {
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var ctx = new FakeRequestContextAccessor(new RequestContext(Guid.NewGuid(), clientId, siteId));
        var invRepo = new StubInventoryRepo();
        var triggerSpy = new SpyTriggerService();
        var sp = new SimpleServiceProvider(triggerSpy);

        var moveHandler = new MoveContainerHandler(invRepo, ctx, sp);
        await moveHandler.Handle(new MoveContainerCommand("MSCU1234567", new MoveContainerRequestDto("B", "12", "A", "1", "Restack")), CancellationToken.None);

        var holdHandler = new CreateContainerHoldHandler(invRepo, ctx, sp);
        await holdHandler.Handle(new CreateContainerHoldCommand("MSCU1234567", new CreateHoldRequestDto("Customs Hold", "Inspection", null)), CancellationToken.None);

        var releaseHandler = new ReleaseContainerHoldHandler(invRepo, ctx, sp);
        await releaseHandler.Handle(new ReleaseContainerHoldCommand(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(["YARD_MOVE", "HOLD_PLACED", "HOLD_RELEASED"], triggerSpy.Notifications.Select(n => n.EventType).ToArray());

        // AlertsInternalClient never throws when HTTP transport fails
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Alerts:BaseUrl"] = "http://localhost:65501",
            ["Alerts:TimeoutSeconds"] = "1"
        }).Build();
        using var http = new HttpClient(new FailingHandler());
        var client = new AlertsInternalClient(http, cfg, NullLogger<AlertsInternalClient>.Instance);
        var raiseRes = await client.RaiseAlertAsync(new AlertsInternalRaiseRequest(clientId, siteId, "HIGH_RISK_CONTAINER_ACTIVITY", "T", "D", "HIGH", "MSCU1234567"), CancellationToken.None);
        Assert.False(raiseRes.Succeeded);
    }

    [Fact]
    public void InventoryRequestAndFilter_SupportHighRiskParameterAndFiltering()
    {
        var req1 = new GetContainersRequest { HighRisk = true };
        var req2 = new GetContainersRecordsRequest { HighRisk = false };
        Assert.True(req1.HighRisk);
        Assert.False(req2.HighRisk);

        var items = new[]
        {
            MakeDto("MSCU1234567", isHighRisk: true, category: "Expensive Material"),
            MakeDto("MAEU7654321", isHighRisk: false, category: null)
        };

        var invRepo = new InventoryRepository(
            new GateDbContext(new DbContextOptionsBuilder<GateDbContext>().Options),
            NullLogger<InventoryRepository>.Instance);

        var hrFiltered = invRepo.ApplyInMemorySearchFilters(items, new InventorySearchCriteria(HighRisk: true)).ToList();
        Assert.Single(hrFiltered);
        Assert.Equal("MSCU1234567", hrFiltered[0].ContainerNo);

        var nonHrFiltered = invRepo.ApplyInMemorySearchFilters(items, new InventorySearchCriteria(HighRisk: false)).ToList();
        Assert.Single(nonHrFiltered);
        Assert.Equal("MAEU7654321", nonHrFiltered[0].ContainerNo);
    }

    private static InventoryContainerDto MakeDto(string containerNo, bool isHighRisk, string? category) => new(
        Id: Guid.NewGuid().ToString(),
        ContainerNo: containerNo,
        SizeType: "40' HC",
        IsoCode: "45G1",
        Line: "MSC",
        FullEmpty: "Full",
        CargoType: "Import",
        Status: "In Yard",
        CurrentLocation: "B-10-A-1",
        YardSlot: new YardSlotDto("B", "10", "A", "1"),
        YardStatus: "In Yard",
        LastAction: "Stacked",
        GateInAt: DateTimeOffset.UtcNow.AddDays(-1),
        GateOutAt: null,
        DaysInYard: 1,
        ActiveHolds: 0,
        Condition: "Good",
        DamageFlag: false,
        ConditionNote: null,
        SealNo: "-",
        TareWeightKg: 3800,
        GrossWeightKg: 24000,
        CustomerName: "Acme",
        Cha: "-",
        BookingNo: "-",
        BoeNo: "-",
        CargoDescription: null,
        Hazardous: false,
        Reefer: false,
        HasBoe: false,
        IsStarred: false,
        LastUpdatedAt: DateTimeOffset.UtcNow,
        IsHighRisk: isHighRisk,
        HighRiskCategory: category);

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("Unreachable");
    }

    private sealed class SpyTriggerService : IHighRiskActivityTriggerService
    {
        public List<HighRiskActivityEventNotification> Notifications { get; } = [];
        public Task NotifyIfHighRiskAsync(HighRiskActivityEventNotification notification, CancellationToken ct = default)
        {
            Notifications.Add(notification);
            return Task.CompletedTask;
        }
    }

    private sealed class SimpleServiceProvider(IHighRiskActivityTriggerService trigger) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IHighRiskActivityTriggerService) ? trigger : null;
    }

    private sealed class FakeRequestContextAccessor(RequestContext ctx) : IRequestContextAccessor
    {
        public RequestContext GetRequiredContext(string permission) => ctx;
        public IReadOnlyList<RequestContext> GetRequiredTokenContexts(string permission) => [ctx];
        public string GetUserName() => "test-operator";
        public string? GetAuthorizationHeader() => "Bearer test-jwt";
    }

    private sealed class FakeAlertsInternalClient : IAlertsInternalClient
    {
        public List<AlertsInternalRaiseRequest> RaiseRequests { get; } = [];
        public List<HighRiskRecipientOutcomeDto> NextEmailOutcomes { get; set; } = [];
        public bool ThrowOnSendEmails { get; set; }

        public Task<AlertsInternalRaiseResult> RaiseAlertAsync(AlertsInternalRaiseRequest request, CancellationToken ct)
        {
            RaiseRequests.Add(request);
            return Task.FromResult(new AlertsInternalRaiseResult(true, Guid.NewGuid(), "ALT-09999"));
        }

        public Task<AlertsInternalEmailResult> SendEmailsAsync(AlertsInternalEmailRequest request, CancellationToken ct)
        {
            if (ThrowOnSendEmails)
            {
                throw new HttpRequestException("SMTP timeout");
            }
            return Task.FromResult(new AlertsInternalEmailResult(true, NextEmailOutcomes.ToList()));
        }
    }

    private sealed class InMemoryHighRiskRepository : IHighRiskContainerRepository
    {
        private readonly List<HighRiskContainer> _rows = [];
        private readonly List<HighRiskContainerLog> _logs = [];
        private readonly List<HighRiskAlertDelivery> _deliveries = [];

        public Task<HighRiskContainerDto> AddAsync(Guid clientId, Guid siteId, string containerNo, string category, string? subject, IReadOnlyList<string> emails, string? notes, string actor, CancellationToken ct)
        {
            var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
            var validEmails = HighRiskConstants.ValidateAndNormalizeEmails(emails);
            var validCat = HighRiskConstants.ValidateAndNormalizeCategory(category);
            var validSub = HighRiskConstants.ValidateAndNormalizeSubject(subject);
            var validNotes = HighRiskConstants.ValidateAndNormalizeNotes(notes);
            var now = DateTimeOffset.UtcNow;

            var existing = _rows.FirstOrDefault(x => x.SiteId == siteId && x.ContainerNo == normNo);
            if (existing is not null)
            {
                if (existing.IsActive) throw new ConflictException($"Container '{normNo}' is already flagged as High Risk.");
                existing.Reactivate(clientId, validCat, validSub, JsonSerializer.Serialize(validEmails), validNotes, actor, now);
            }
            else
            {
                existing = HighRiskContainer.Create(clientId, siteId, normNo, validCat, validSub, JsonSerializer.Serialize(validEmails), validNotes, actor, now);
                _rows.Add(existing);
            }

            _logs.Add(HighRiskContainerLog.Create(existing.Id, siteId, normNo, HighRiskConstants.ActionAdded, null, actor, validCat, null, now));
            return Task.FromResult(Map(existing));
        }

        public Task<HighRiskContainerDto> UpdateAsync(Guid clientId, Guid siteId, string containerNo, string category, string? subject, IReadOnlyList<string> emails, string? notes, string actor, CancellationToken ct)
        {
            var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
            var entity = _rows.FirstOrDefault(x => x.SiteId == siteId && x.ContainerNo == normNo && x.IsActive) ?? throw new NotFoundException("Not found");
            var validEmails = HighRiskConstants.ValidateAndNormalizeEmails(emails);
            var validCat = HighRiskConstants.ValidateAndNormalizeCategory(category);
            var validSub = HighRiskConstants.ValidateAndNormalizeSubject(subject);
            var validNotes = HighRiskConstants.ValidateAndNormalizeNotes(notes);
            var now = DateTimeOffset.UtcNow;
            var diff = $"Category: {entity.Category} -> {validCat}";
            entity.UpdateDetails(clientId, validCat, validSub, JsonSerializer.Serialize(validEmails), validNotes, now);
            _logs.Add(HighRiskContainerLog.Create(entity.Id, siteId, normNo, HighRiskConstants.ActionUpdated, null, actor, diff, null, now));
            return Task.FromResult(Map(entity));
        }

        public Task RemoveAsync(Guid siteId, string containerNo, string actor, CancellationToken ct)
        {
            var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
            var entity = _rows.FirstOrDefault(x => x.SiteId == siteId && x.ContainerNo == normNo && x.IsActive) ?? throw new NotFoundException("Not found");
            var now = DateTimeOffset.UtcNow;
            entity.SoftRemove(actor, now);
            _logs.Add(HighRiskContainerLog.Create(entity.Id, siteId, normNo, HighRiskConstants.ActionRemoved, null, actor, "Removed", null, now));
            return Task.CompletedTask;
        }

        public Task<HighRiskContainerDto?> GetByContainerNoAsync(Guid siteId, string containerNo, bool includeInactive, CancellationToken ct)
        {
            var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
            var entity = _rows.FirstOrDefault(x => x.SiteId == siteId && x.ContainerNo == normNo && (includeInactive || x.IsActive));
            return Task.FromResult(entity is null ? null : Map(entity));
        }

        public Task<HighRiskLookupResponseDto> GetLookupAsync(Guid siteId, CancellationToken ct)
            => Task.FromResult(new HighRiskLookupResponseDto(_rows.Where(x => x.SiteId == siteId && x.IsActive).Select(x => new HighRiskLookupItemDto(x.ContainerNo, x.Category)).ToList()));

        public Task<HighRiskListResponseDto> ListAsync(Guid siteId, string? query, string? category, DateTimeOffset? from, DateTimeOffset? to, bool includeInactive, int page, int pageSize, CancellationToken ct)
        {
            var active = _rows.Where(x => x.SiteId == siteId && x.IsActive).ToList();
            var counts = new HighRiskCountsDto(active.Count, active.Count(x => x.Category == "Expensive Material"), active.Count(x => x.Category == "Specific Customer"), active.SelectMany(x => JsonSerializer.Deserialize<List<string>>(x.EmailsJson, JsonOptions) ?? []).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            var filtered = _rows.Where(x => x.SiteId == siteId && (includeInactive || x.IsActive)).Select(Map).ToList();
            return Task.FromResult(new HighRiskListResponseDto(filtered, page, pageSize, filtered.Count, counts));
        }

        public Task<HighRiskLogsResponseDto> GetContainerLogsAsync(Guid siteId, string containerNo, int page, int pageSize, CancellationToken ct)
        {
            var normNo = HighRiskConstants.NormalizeContainerNo(containerNo);
            var items = _logs.Where(l => l.SiteId == siteId && l.ContainerNo == normNo).Select(l => new HighRiskLogItemDto(l.Id.ToString("D"), l.CreatedAt, l.Action, l.PerformedBy, l.EventType, l.Details, l.MailSent)).ToList();
            return Task.FromResult(new HighRiskLogsResponseDto(items, page, pageSize, items.Count));
        }

        public Task<HighRiskAlertDeliveriesResponseDto> GetAlertDeliveriesAsync(Guid siteId, string? containerNo, string? status, DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize, CancellationToken ct)
        {
            var rows = _deliveries.Where(d => d.SiteId == siteId && (string.IsNullOrWhiteSpace(containerNo) || d.ContainerNo == HighRiskConstants.NormalizeContainerNo(containerNo)) && (string.IsNullOrWhiteSpace(status) || d.Status == status)).ToList();
            var items = rows.Select(d => new HighRiskAlertDeliveryItemDto(d.Id.ToString("D"), d.ContainerNo, d.EventType, d.EventAt, d.Status, d.Status is "SENT" or "PARTIAL", JsonSerializer.Deserialize<List<HighRiskRecipientOutcomeDto>>(d.RecipientsJson, JsonOptions) ?? [], d.ErrorMessage)).ToList();
            return Task.FromResult(new HighRiskAlertDeliveriesResponseDto(items, page, pageSize, items.Count));
        }

        public Task<IReadOnlyDictionary<string, string>> GetActiveFlagsForContainersAsync(Guid siteId, IReadOnlyCollection<string> normalizedContainerNos, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<string, string>>(_rows.Where(x => x.SiteId == siteId && x.IsActive && normalizedContainerNos.Contains(x.ContainerNo)).ToDictionary(x => x.ContainerNo, x => x.Category));

        public Task<HighRiskContainer?> GetActiveEntityAsync(Guid siteId, string containerNo, CancellationToken ct)
            => Task.FromResult(_rows.FirstOrDefault(x => x.SiteId == siteId && x.ContainerNo == HighRiskConstants.NormalizeContainerNo(containerNo) && x.IsActive));

        public Task RecordTriggerOutcomeAsync(Guid highRiskId, Guid siteId, string containerNo, string eventType, DateTimeOffset eventAt, string deliveryStatus, IReadOnlyList<HighRiskRecipientOutcomeDto> recipients, string? errorMessage, string logDetails, bool mailSent, CancellationToken ct)
        {
            var now = DateTimeOffset.UtcNow;
            _deliveries.Add(HighRiskAlertDelivery.Create(highRiskId, siteId, containerNo, eventType, eventAt, deliveryStatus, JsonSerializer.Serialize(recipients), errorMessage, now));
            _logs.Add(HighRiskContainerLog.Create(highRiskId, siteId, containerNo, HighRiskConstants.ActionAlertTriggered, eventType, "System", logDetails, mailSent, now));
            return Task.CompletedTask;
        }

        private HighRiskContainerDto Map(HighRiskContainer e)
            => new(e.Id.ToString("D"), e.ContainerNo, e.Category, e.Subject, JsonSerializer.Deserialize<List<string>>(e.EmailsJson, JsonOptions) ?? [], e.Notes, e.IsActive, e.CreatedBy, e.CreatedAt, e.UpdatedAt, _logs.Where(l => l.HighRiskId == e.Id).OrderByDescending(l => l.CreatedAt).Select(l => new HighRiskLogItemDto(l.Id.ToString("D"), l.CreatedAt, l.Action, l.PerformedBy, l.EventType, l.Details, l.MailSent)).ToList());
    }

    private sealed class StubInventoryRepo : IInventoryRepository
    {
        public Task<ContainerMoveResultDto> MoveContainerAsync(Guid clientId, Guid siteId, string containerNo, MoveContainerRequestDto request, string actorName, CancellationToken ct)
            => Task.FromResult(new ContainerMoveResultDto("JOB-1", "A-1-A-1", $"{request.Block}-{request.Row}-{request.Bay}-{request.Tier}", DateTimeOffset.UtcNow));
        public Task<ContainerHoldDto> CreateHoldWithContextAsync(Guid clientId, Guid siteId, string containerNo, CreateHoldRequestDto request, string actorName, Guid actorUserId, bool strictValidation, CancellationToken ct)
            => Task.FromResult(new ContainerHoldDto(Guid.NewGuid().ToString(), "HLD-1", request.Type, request.Reason, request.Remarks, "ACTIVE", actorName, DateTimeOffset.UtcNow, null, null, containerNo));
        public Task<ContainerHoldDto> ReleaseHoldWithContextAsync(Guid clientId, Guid siteId, Guid holdId, string actorName, Guid actorUserId, CancellationToken ct)
            => Task.FromResult(new ContainerHoldDto(holdId.ToString(), "HLD-1", "Customs Hold", "Released", null, "RELEASED", actorName, DateTimeOffset.UtcNow, actorName, DateTimeOffset.UtcNow, "MSCU1234567"));

        public Task<PagedResult<InventoryContainerDto>> SearchContainersAsync(Guid clientId, Guid siteId, Guid currentUserId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDetailDto?> GetContainerDetailAsync(Guid clientId, Guid siteId, string containerNo, Guid currentUserId, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventorySummaryDto> GetSummaryAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryByLineSummaryDto> GetSummaryByLineAsync(Guid clientId, Guid siteId, string? location, int top, string? cargoType, string? hazardous, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryTypeCargoCountsResponse> GetTypeCargoCountsAsync(Guid clientId, Guid siteId, DateTimeOffset? from, DateTimeOffset? to, bool? inYardOnly, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryLookupsDto> GetLookupsAsync(Guid clientId, Guid siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerMovementStageDto>> GetMovementsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ContainerHoldDto>> GetHoldsAsync(Guid clientId, Guid siteId, string containerNo, CancellationToken ct) => throw new NotImplementedException();
        public Task<ContainerHoldDto> CreateHoldAsync(Guid clientId, Guid siteId, string containerNo, CreateHoldRequestDto request, string actorName, CancellationToken ct)
            => Task.FromResult(new ContainerHoldDto(Guid.NewGuid().ToString(), "HLD-1", request.Type, request.Reason, request.Remarks, "ACTIVE", actorName, DateTimeOffset.UtcNow, null, null, containerNo));
        public Task<ContainerHoldDto> ReleaseHoldAsync(Guid clientId, Guid siteId, Guid holdId, string actorName, CancellationToken ct)
            => Task.FromResult(new ContainerHoldDto(holdId.ToString(), "HLD-1", "Customs Hold", "Released", null, "RELEASED", actorName, DateTimeOffset.UtcNow, actorName, DateTimeOffset.UtcNow, "MSCU1234567"));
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
        public Task<BulkAddContainersResponseDto> BulkAddContainersAsync(Guid clientId, Guid siteId, BulkAddContainersRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<InventoryContainerDto> EditContainerAsync(Guid clientId, Guid siteId, string currentContainerNo, EditContainerRequestDto request, string actorName, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> SetContainerStarAsync(Guid clientId, Guid siteId, Guid userId, string containerNo, bool starred, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<SavedFilterDto>> GetSavedFiltersAsync(Guid clientId, Guid siteId, Guid userId, CancellationToken ct) => throw new NotImplementedException();
        public Task<SavedFilterDto> CreateSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, CreateSavedFilterRequestDto request, CancellationToken ct) => throw new NotImplementedException();
        public Task<bool> DeleteSavedFilterAsync(Guid clientId, Guid siteId, Guid userId, Guid filterId, CancellationToken ct) => throw new NotImplementedException();
        public Task<byte[]> ExportContainersCsvAsync(Guid clientId, Guid siteId, InventorySearchCriteria criteria, CancellationToken ct) => throw new NotImplementedException();
    }
}
