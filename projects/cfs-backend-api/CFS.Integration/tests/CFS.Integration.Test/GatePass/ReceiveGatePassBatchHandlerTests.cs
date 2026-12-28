using CFS.Integration.Application.Abstractions.Persistence;
using CFS.Integration.Application.Abstractions.Security;
using CFS.Integration.Application.GatePass.Command;
using CFS.Integration.Application.GatePass.Dto;
using CFS.Integration.Domain.Entities;
using CFS.Integration.Domain.Enums;

namespace CFS.Integration.Test.GatePass;

public sealed class ReceiveGatePassBatchHandlerTests
{
    private readonly IntegrationPartner _partner;
    private readonly FakeIntegrationRepository _repo;
    private readonly FakeUnitOfWork _uow;
    private readonly ReceiveGatePassBatchHandler _handler;

    public ReceiveGatePassBatchHandlerTests()
    {
        _partner = IntegrationPartner.Create(
            "sarveshwar-cfs",
            "Sarveshwar CFS",
            "Sarveshwar-CFS",
            "Prosper-SYMS",
            "DUMMY_KEY_HASH",
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            WebhookAuthType.None,
            null,
            null,
            DateTimeOffset.UtcNow);

        _repo = new FakeIntegrationRepository();
        _uow = new FakeUnitOfWork();
        var partnerContext = new FakePartnerContext(_partner);
        var validator = new GatePassItemValidator();

        _handler = new ReceiveGatePassBatchHandler(_repo, _uow, partnerContext, validator);
    }

    [Fact]
    public async Task Put_WhenGatePassDoesNotExist_RejectsWithGatePassNotFound_AndDoesNotCreateRecord()
    {
        var item = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-NOTFOUND-01", "MSCU1234567",
            "20", "LOADED", "IMPORT", "GATE_IN", "GATEPASS_UPDATED");

        var command = new ReceiveGatePassBatchCommand(
            [item],
            IsUpdate: true,
            ExternalMessageId: "EXT-PUT-01",
            CorrelationId: "CORR-01");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Equal(1, result.Received);
        Assert.Equal(0, result.Accepted);
        Assert.Equal(1, result.Rejected);
        Assert.Equal(0, result.Duplicates);

        var itemResult = Assert.Single(result.Items);
        Assert.Equal("GP-NOTFOUND-01", itemResult.GatePassNumber);
        Assert.Equal("rejected", itemResult.Status);
        Assert.Equal("GATE_PASS_NOT_FOUND", itemResult.ErrorCode);
        Assert.Contains("does not exist for update", itemResult.Message);

        Assert.Empty(_repo.GatePasses);
        Assert.Empty(_repo.OutboxMessages);
        Assert.Single(_repo.InboundMessages);
        Assert.Equal(InboundMessageStatus.Rejected, _repo.InboundMessages[0].Status);
        Assert.Equal(1, _uow.SaveChangesCount);
    }

    [Fact]
    public async Task Put_WhenGatePassExists_UpdatesRecord_AndPublishesUpdateOutbox()
    {
        var existing = GatePassRecord.Create(
            _partner.Id, "GP-EXISTING-01", "MSCU1234567", "20",
            "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED", DateTimeOffset.UtcNow.AddHours(-1));
        _repo.GatePasses.Add(existing);

        var item = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-EXISTING-01", "MSCU9999999",
            "40", "EMPTY", "EXPORT", "GATE_OUT", "GATEPASS_UPDATED",
            "HC", "EXPORT", "REEFER");

        var command = new ReceiveGatePassBatchCommand(
            [item],
            IsUpdate: true,
            ExternalMessageId: "EXT-PUT-02",
            CorrelationId: "CORR-02");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Equal(1, result.Received);
        Assert.Equal(1, result.Accepted);
        Assert.Equal(0, result.Rejected);

        var itemResult = Assert.Single(result.Items);
        Assert.Equal("accepted", itemResult.Status);

        Assert.Equal("MSCU9999999", existing.ContainerNumber);
        Assert.Equal("40", existing.ContainerSize);
        Assert.Equal("EMPTY", existing.CargoStatus);
        Assert.Equal("GATEPASS_UPDATED", existing.GatePassStatus);
        Assert.Equal("HC", existing.ContainerType);
        Assert.Equal("EXPORT", existing.MovementCategory);
        Assert.Equal("REEFER", existing.SpecialHandling);

        var outbox = Assert.Single(_repo.OutboxMessages);
        Assert.Equal("gate-pass.updated.v1", outbox.Subject);
        Assert.Contains("\"Action\":\"UPDATE\"", outbox.PayloadJson);
        Assert.Contains("\"ContainerType\":\"HC\"", outbox.PayloadJson);
        Assert.Equal(InboundMessageStatus.Accepted, _repo.InboundMessages[0].Status);
    }

    [Fact]
    public async Task Post_WhenGatePassDoesNotExist_CreatesRecord_AndPublishesCreateOutbox()
    {
        var item = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-NEW-01", "MSCU1234567",
            "20", "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED",
            "DC", "IMPORT", "STANDARD");

        var command = new ReceiveGatePassBatchCommand(
            [item],
            IsUpdate: false,
            ExternalMessageId: "EXT-POST-01",
            CorrelationId: "CORR-03");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Equal(1, result.Received);
        Assert.Equal(1, result.Accepted);
        Assert.Equal(0, result.Rejected);

        var itemResult = Assert.Single(result.Items);
        Assert.Equal("accepted", itemResult.Status);

        var created = Assert.Single(_repo.GatePasses);
        Assert.Equal("GP-NEW-01", created.GatePassNumber);
        Assert.Equal("DC", created.ContainerType);
        Assert.Equal("IMPORT", created.MovementCategory);
        Assert.Equal("STANDARD", created.SpecialHandling);

        var outbox = Assert.Single(_repo.OutboxMessages);
        Assert.Equal("gate-pass.received.v1", outbox.Subject);
        Assert.Contains("\"Action\":\"CREATE\"", outbox.PayloadJson);
        Assert.Contains("\"ContainerType\":\"DC\"", outbox.PayloadJson);
        Assert.Equal(InboundMessageStatus.Accepted, _repo.InboundMessages[0].Status);
    }

    [Fact]
    public async Task Post_WhenGatePassExistsAndIdentical_MarksAsDuplicate()
    {
        var existing = GatePassRecord.Create(
            _partner.Id, "GP-EXISTING-02", "MSCU1234567", "20",
            "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED", DateTimeOffset.UtcNow.AddHours(-1));
        _repo.GatePasses.Add(existing);

        var item = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-EXISTING-02", "MSCU1234567",
            "20", "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED");

        var command = new ReceiveGatePassBatchCommand(
            [item],
            IsUpdate: false,
            ExternalMessageId: "EXT-POST-02",
            CorrelationId: "CORR-04");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Equal(1, result.Received);
        Assert.Equal(0, result.Accepted);
        Assert.Equal(0, result.Rejected);
        Assert.Equal(1, result.Duplicates);

        var itemResult = Assert.Single(result.Items);
        Assert.Equal("duplicate", itemResult.Status);
        Assert.Empty(_repo.OutboxMessages);
    }

    [Fact]
    public async Task Post_WhenGatePassExistsAndDifferent_RejectsWithAlreadyExists()
    {
        var existing = GatePassRecord.Create(
            _partner.Id, "GP-EXISTING-03", "MSCU1234567", "20",
            "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED", DateTimeOffset.UtcNow.AddHours(-1));
        _repo.GatePasses.Add(existing);

        var item = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-EXISTING-03", "MSCU1234567",
            "20", "LOADED", "IMPORT", "GATE_OUT", "GATEPASS_UPDATED");

        var command = new ReceiveGatePassBatchCommand(
            [item],
            IsUpdate: false,
            ExternalMessageId: "EXT-POST-03",
            CorrelationId: "CORR-05");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Equal(1, result.Received);
        Assert.Equal(0, result.Accepted);
        Assert.Equal(1, result.Rejected);
        Assert.Equal(0, result.Duplicates);

        var itemResult = Assert.Single(result.Items);
        Assert.Equal("rejected", itemResult.Status);
        Assert.Equal("GATE_PASS_ALREADY_EXISTS", itemResult.ErrorCode);
        Assert.Empty(_repo.OutboxMessages);
    }

    [Fact]
    public async Task Put_MixedBatch_AcceptsExistingAndRejectsMissing()
    {
        var existing = GatePassRecord.Create(
            _partner.Id, "GP-EXISTS", "MSCU1234567", "20",
            "LOADED", "IMPORT", "GATE_IN", "GATEPASS_CREATED", DateTimeOffset.UtcNow.AddHours(-1));
        _repo.GatePasses.Add(existing);

        var item1 = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-EXISTS", "MSCU1234567",
            "20", "LOADED", "IMPORT", "GATE_IN", "GATEPASS_UPDATED");
        var item2 = new GatePassItem(
            "Sarveshwar-CFS", "Prosper-SYMS", "GP-MISSING", "MSCU7654321",
            "40", "EMPTY", "EXPORT", "GATE_OUT", "GATEPASS_CANCELLED");

        var command = new ReceiveGatePassBatchCommand(
            [item1, item2],
            IsUpdate: true,
            ExternalMessageId: "EXT-PUT-MIXED",
            CorrelationId: "CORR-06");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Equal(2, result.Received);
        Assert.Equal(1, result.Accepted);
        Assert.Equal(1, result.Rejected);

        Assert.Equal("accepted", result.Items[0].Status);
        Assert.Equal("rejected", result.Items[1].Status);
        Assert.Equal("GATE_PASS_NOT_FOUND", result.Items[1].ErrorCode);

        var outbox = Assert.Single(_repo.OutboxMessages);
        Assert.Contains("GP-EXISTS", outbox.PayloadJson);
        Assert.Equal(InboundMessageStatus.Accepted, _repo.InboundMessages[0].Status);
    }

    private sealed class FakePartnerContext(IntegrationPartner partner) : IPartnerContextAccessor
    {
        public IntegrationPartner GetRequiredPartner() => partner;
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCount { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct)
        {
            SaveChangesCount++;
            return Task.FromResult(1);
        }
        public void ClearTracking() { }
    }

    private sealed class FakeIntegrationRepository : IIntegrationRepository
    {
        public List<InboundMessage> InboundMessages { get; } = [];
        public List<GatePassRecord> GatePasses { get; } = [];
        public List<IntegrationOutboxMessage> OutboxMessages { get; } = [];

        public Task<InboundMessage?> GetInboundByExternalIdAsync(Guid partnerId, string externalMessageId, CancellationToken ct) =>
            Task.FromResult(InboundMessages.FirstOrDefault(x => x.PartnerId == partnerId && x.ExternalMessageId == externalMessageId));

        public void AddInbound(InboundMessage message) => InboundMessages.Add(message);

        public Task<GatePassRecord?> GetGatePassAsync(Guid partnerId, string gatePassNumber, CancellationToken ct) =>
            Task.FromResult(GatePasses.FirstOrDefault(x => x.PartnerId == partnerId && x.GatePassNumber == gatePassNumber));

        public Task<IReadOnlyDictionary<string, GatePassRecord>> GetGatePassesByNumbersAsync(
            Guid partnerId, IReadOnlyCollection<string> gatePassNumbers, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, GatePassRecord>>(
                GatePasses.Where(x => x.PartnerId == partnerId && gatePassNumbers.Contains(x.GatePassNumber))
                          .ToDictionary(x => x.GatePassNumber, StringComparer.Ordinal));

        public void AddGatePass(GatePassRecord gatePass) => GatePasses.Add(gatePass);

        public void AddOutbox(IntegrationOutboxMessage message) => OutboxMessages.Add(message);

        public Task<IntegrationPartner?> GetPartnerByCodeAsync(string code, CancellationToken ct) => throw new NotImplementedException();
        public Task<IntegrationPartner?> GetPartnerByIdAsync(Guid id, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<IntegrationPartner>> GetActivePartnersForEventAsync(string eventType, Guid? clientId, Guid? siteId, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<IntegrationOutboxMessage>> GetPendingOutboxAsync(DateTimeOffset now, int take, CancellationToken ct) => throw new NotImplementedException();
        public Task<OutboundEvent?> GetOutboundEventByEventIdAsync(string eventId, CancellationToken ct) => throw new NotImplementedException();
        public void AddOutboundEvent(OutboundEvent outboundEvent) => throw new NotImplementedException();
        public void AddWebhookDelivery(WebhookDelivery delivery) => throw new NotImplementedException();
        public Task<IReadOnlyList<WebhookDelivery>> GetDueWebhookDeliveriesAsync(DateTimeOffset now, int take, CancellationToken ct) => throw new NotImplementedException();
        public Task<WebhookDelivery?> GetWebhookDeliveryAsync(Guid id, CancellationToken ct) => throw new NotImplementedException();
        public void AddWebhookAttempt(WebhookAttempt attempt) => throw new NotImplementedException();
        public void AddPartner(IntegrationPartner partner) => throw new NotImplementedException();
        public void AddSubscription(PartnerSubscription subscription) => throw new NotImplementedException();
        public Task<bool> PartnerCodeExistsAsync(string code, CancellationToken ct) => throw new NotImplementedException();
    }
}
