using System.Text.Json;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Common.Models;
using CFS.Gate.Application.Features.GatePasses.Commands;
using CFS.Gate.Application.Features.GatePasses.Contracts;
using CFS.Gate.Application.Features.GatePasses.Queries.GetGatePasses;
using CFS.Gate.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CFS.Gate.Test.Features.GatePasses;

public sealed class ProcessGatePassTests
{
    private readonly ProcessGatePassCommandValidator _validator = new();

    [Fact]
    public void ValidCommand_PassesValidation()
    {
        var command = new ProcessGatePassCommand(
            MessageId: "sb-msg-001",
            CorrelationId: "corr-001",
            Subject: "GatePassCreated",
            Action: "CREATE",
            GatePassNumber: "GP-2026-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: Guid.NewGuid(),
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid(),
            PartnerCode: "PARTNER01",
            Sender: "ABC Shipping",
            Receiver: "XYZ Logistics");

        var result = _validator.Validate(command);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void MissingMessageId_FailsValidation()
    {
        var command = new ProcessGatePassCommand(
            MessageId: "",
            CorrelationId: null,
            Subject: null,
            Action: "CREATE",
            GatePassNumber: "GP-2026-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: null,
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid());

        var result = _validator.Validate(command);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(command.MessageId));
    }

    [Theory]
    [InlineData("CREATE")]
    [InlineData("UPDATE")]
    [InlineData("CANCEL")]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("cancel")]
    public void Action_AllowedActions_PassesValidation(string action)
    {
        var command = new ProcessGatePassCommand(
            MessageId: "msg-act-1",
            CorrelationId: null,
            Subject: null,
            Action: action,
            GatePassNumber: "GP-2026-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: null,
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid());

        var result = _validator.Validate(command);
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("INVALID")]
    [InlineData("ABC")]
    [InlineData("DELETE")]
    [InlineData("")]
    public void Action_InvalidAction_FailsValidation(string invalidAction)
    {
        var command = new ProcessGatePassCommand(
            MessageId: "msg-act-fail",
            CorrelationId: null,
            Subject: null,
            Action: invalidAction,
            GatePassNumber: "GP-2026-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: null,
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid());

        var result = _validator.Validate(command);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(command.Action));
    }

    [Fact]
    public void EmptyClientIdOrSiteId_FailsValidation()
    {
        var command = new ProcessGatePassCommand(
            MessageId: "msg-123",
            CorrelationId: null,
            Subject: null,
            Action: "CREATE",
            GatePassNumber: "GP-2026-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: null,
            ClientId: Guid.Empty,
            SiteId: Guid.Empty);

        var result = _validator.Validate(command);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(command.ClientId));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(command.SiteId));
    }

    [Fact]
    public async Task Handler_DuplicateMessageId_ReturnsSafelyWithoutProcessing()
    {
        var inbox = new FakeGateCommandInboxRepository();
        var passes = new FakeGatePassRepository();
        var uow = new FakeUnitOfWork();
        var handler = new ProcessGatePassCommandHandler(inbox, passes, uow, NullLogger<ProcessGatePassCommandHandler>.Instance);

        inbox.Add(GateCommandInbox.Create("existing-msg-id-123", "GatePass", DateTimeOffset.UtcNow));

        var command = new ProcessGatePassCommand(
            MessageId: "existing-msg-id-123",
            CorrelationId: "corr-123",
            Subject: "GatePass",
            Action: "CREATE",
            GatePassNumber: "GP-2026-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: null,
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid());

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal("ALREADY_PROCESSED", result.Status);
        Assert.Empty(passes.SavedPasses);
        Assert.False(uow.SaveChangesCalled);
    }

    [Fact]
    public async Task Handler_NewMessage_UsesTrustedTenantAndSaves()
    {
        var inbox = new FakeGateCommandInboxRepository();
        var passes = new FakeGatePassRepository();
        var uow = new FakeUnitOfWork();
        var handler = new ProcessGatePassCommandHandler(inbox, passes, uow, NullLogger<ProcessGatePassCommandHandler>.Instance);

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var partnerId = Guid.NewGuid();

        var command = new ProcessGatePassCommand(
            MessageId: "new-unique-msg-999",
            CorrelationId: "corr-999",
            Subject: "GatePassCreated",
            Action: "CREATE",
            GatePassNumber: "GP-2026-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: partnerId,
            ClientId: clientId,
            SiteId: siteId,
            PartnerCode: "PARTNER-CFS",
            Sender: "Test Sender",
            Receiver: "Test Receiver");

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal("CREATED", result.Status);
        Assert.Single(passes.SavedPasses);
        Assert.Equal(clientId, passes.SavedPasses[0].ClientId);
        Assert.Equal(siteId, passes.SavedPasses[0].SiteId);
        Assert.Equal(partnerId, passes.SavedPasses[0].PartnerId);
        Assert.Equal("PARTNER-CFS", passes.SavedPasses[0].PartnerCode);
        Assert.Single(inbox.Records);
        Assert.Equal("corr-999", inbox.Records[0].CorrelationId);
        Assert.True(uow.SaveChangesCalled);
    }

    [Fact]
    public async Task Handler_CancelAction_SetsStatusToGatepassCancelled()
    {
        var inbox = new FakeGateCommandInboxRepository();
        var passes = new FakeGatePassRepository();
        var uow = new FakeUnitOfWork();
        var handler = new ProcessGatePassCommandHandler(inbox, passes, uow, NullLogger<ProcessGatePassCommandHandler>.Instance);

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();

        var command = new ProcessGatePassCommand(
            MessageId: "cancel-msg-1",
            CorrelationId: "corr-cancel",
            Subject: "GatePassCancelled",
            Action: "CANCEL",
            GatePassNumber: "GP-2026-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CANCELLED",
            PartnerId: Guid.NewGuid(),
            ClientId: clientId,
            SiteId: siteId);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Equal("GATEPASS_CANCELLED", result.Status);
        Assert.Single(passes.SavedPasses);
        Assert.Equal("GATEPASS_CANCELLED", passes.SavedPasses[0].Status);
    }

    [Fact]
    public async Task Handler_UnsupportedAction_ThrowsInvalidOperationException()
    {
        var inbox = new FakeGateCommandInboxRepository();
        var passes = new FakeGatePassRepository();
        var uow = new FakeUnitOfWork();
        var handler = new ProcessGatePassCommandHandler(inbox, passes, uow, NullLogger<ProcessGatePassCommandHandler>.Instance);

        var command = new ProcessGatePassCommand(
            MessageId: "unknown-act-msg",
            CorrelationId: null,
            Subject: null,
            Action: "UNKNOWN_ACTION",
            GatePassNumber: "GP-2026-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: null,
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Contains("Unsupported gate pass action 'UNKNOWN_ACTION'", ex.Message);
    }

    [Fact]
    public void TransportDto_DeserializesAndMapsToCommand()
    {
        var messageId = Guid.NewGuid();
        var partnerId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var json = $$"""
        {
            "schemaVersion": 1,
            "messageId": "{{messageId}}",
            "partnerId": "{{partnerId}}",
            "clientId": "{{clientId}}",
            "siteId": "{{siteId}}",
            "action": "CREATE",
            "gatePassNumber": "GP-SAR-2026-00981",
            "containerNumber": "MSCU1234567",
            "containerSize": "20",
            "cargoStatus": "LOADED",
            "cycleType": "IMPORT",
            "gateType": "GATE_IN",
            "gatePassStatus": "GATEPASS_CREATED",
            "receivedAt": "2026-10-01T08:00:00Z",
            "correlationId": "trace-id"
        }
        """;

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var message = JsonSerializer.Deserialize<GatePassCommandMessageV1>(json, options);

        Assert.NotNull(message);
        Assert.Equal(messageId, message.MessageId);
        Assert.Equal(partnerId, message.PartnerId);
        Assert.Equal(clientId, message.ClientId);
        Assert.Equal(siteId, message.SiteId);
        Assert.Equal("GATEPASS_CREATED", message.GatePassStatus);

        var command = message.ToCommand("msg-header-id-777", "GatePassSubject", "servicebus-trace-id");

        Assert.Equal(clientId, command.ClientId);
        Assert.Equal(siteId, command.SiteId);
        Assert.Equal(partnerId, command.PartnerId);
        Assert.Equal("GATEPASS_CREATED", command.Status);
        Assert.Equal("servicebus-trace-id", command.CorrelationId);
    }

    [Theory]
    [InlineData("GATE_IN")]
    [InlineData("GATE_OUT")]
    [InlineData("gate_in")]
    [InlineData("gate_out")]
    [InlineData("IN")]
    [InlineData("OUT")]
    public void GateType_ValidVariations_PassesValidation(string gateType)
    {
        var command = new ProcessGatePassCommand(
            MessageId: "msg-gt-1",
            CorrelationId: null,
            Subject: null,
            Action: "CREATE",
            GatePassNumber: "GP-12345",
            ContainerNumber: "MSCU1234567",
            ContainerSize: null,
            CargoStatus: null,
            CycleType: null,
            GateType: gateType,
            Status: "GATEPASS_CREATED",
            PartnerId: null,
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid());

        var result = _validator.Validate(command);
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("FLY_IN")]
    [InlineData("UNKNOWN")]
    [InlineData("123")]
    public void GateType_InvalidGateType_FailsValidation(string invalidGateType)
    {
        var command = new ProcessGatePassCommand(
            MessageId: "msg-gt-fail",
            CorrelationId: null,
            Subject: null,
            Action: "CREATE",
            GatePassNumber: "GP-12345",
            ContainerNumber: "MSCU1234567",
            ContainerSize: null,
            CargoStatus: null,
            CycleType: null,
            GateType: invalidGateType,
            Status: "GATEPASS_CREATED",
            PartnerId: null,
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid());

        var result = _validator.Validate(command);
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(command.GateType));
    }

    [Fact]
    public void Command_WithoutTruckDriverGateId_PassesValidation()
    {
        var command = new ProcessGatePassCommand(
            MessageId: "msg-no-truck",
            CorrelationId: null,
            Subject: null,
            Action: "CREATE",
            GatePassNumber: "GP-ERP-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "40FT",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: Guid.NewGuid(),
            ClientId: Guid.NewGuid(),
            SiteId: Guid.NewGuid(),
            PartnerCode: "PARTNER-1",
            Sender: "Sender A",
            Receiver: "Receiver B",
            TruckNumber: null,
            DriverName: null,
            GateId: null);

        var result = _validator.Validate(command);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void GatePass_NormalizeGateType_NormalizesInAndOutToGateInAndGateOut()
    {
        var passIn = GatePass.Create(
            Guid.NewGuid(), Guid.NewGuid(), "GP-1", "MSCU1111111", null, null, null, "IN", "GATEPASS_CREATED", null, null, DateTimeOffset.UtcNow);
        var passOut = GatePass.Create(
            Guid.NewGuid(), Guid.NewGuid(), "GP-2", "MSCU2222222", null, null, null, "OUT", "GATEPASS_CREATED", null, null, DateTimeOffset.UtcNow);

        Assert.Equal("GATE_IN", passIn.GateType);
        Assert.Equal("GATE_OUT", passOut.GateType);
    }

    [Fact]
    public async Task Handler_WithExtendedAttributes_CreatesAndUpdatesGatePassWithAttributes()
    {
        var inbox = new FakeGateCommandInboxRepository();
        var passes = new FakeGatePassRepository();
        var uow = new FakeUnitOfWork();
        var handler = new ProcessGatePassCommandHandler(inbox, passes, uow, NullLogger<ProcessGatePassCommandHandler>.Instance);

        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();

        // 1. Create with attributes
        var createCommand = new ProcessGatePassCommand(
            MessageId: "msg-ext-01",
            CorrelationId: "corr-ext-01",
            Subject: "GatePassCreated",
            Action: "CREATE",
            GatePassNumber: "GP-EXT-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "20",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_CREATED",
            PartnerId: Guid.NewGuid(),
            ClientId: clientId,
            SiteId: siteId,
            ContainerType: "DC",
            MovementCategory: "IMPORT",
            SpecialHandling: "REEFER_TEMP_SENSITIVE");

        var createResult = await handler.Handle(createCommand, CancellationToken.None);

        Assert.Equal("CREATED", createResult.Status);
        var created = Assert.Single(passes.SavedPasses);
        Assert.Equal("DC", created.ContainerType);
        Assert.Equal("IMPORT", created.MovementCategory);
        Assert.Equal("REEFER_TEMP_SENSITIVE", created.SpecialHandling);

        // 2. Update with new attributes
        var updateCommand = new ProcessGatePassCommand(
            MessageId: "msg-ext-02",
            CorrelationId: "corr-ext-02",
            Subject: "GatePassUpdated",
            Action: "UPDATE",
            GatePassNumber: "GP-EXT-001",
            ContainerNumber: "MSCU1234567",
            ContainerSize: "20",
            CargoStatus: "LOADED",
            CycleType: "IMPORT",
            GateType: "GATE_IN",
            Status: "GATEPASS_UPDATED",
            PartnerId: Guid.NewGuid(),
            ClientId: clientId,
            SiteId: siteId,
            ContainerType: "HC",
            MovementCategory: "BUFFER",
            SpecialHandling: "OVER_DIMENSIONAL");

        var updateResult = await handler.Handle(updateCommand, CancellationToken.None);

        Assert.Equal("UPDATED", updateResult.Status);
        Assert.Equal("HC", created.ContainerType);
        Assert.Equal("BUFFER", created.MovementCategory);
        Assert.Equal("OVER_DIMENSIONAL", created.SpecialHandling);
    }

    private sealed class FakeGateCommandInboxRepository : IGateCommandInboxRepository
    {
        public List<GateCommandInbox> Records { get; } = [];

        public Task<bool> ExistsAsync(string messageId, CancellationToken cancellationToken) =>
            Task.FromResult(Records.Any(x => string.Equals(x.MessageId, messageId, StringComparison.OrdinalIgnoreCase)));

        public void Add(GateCommandInbox inboxRecord) => Records.Add(inboxRecord);
    }

    private sealed class FakeGatePassRepository : IGatePassRepository
    {
        public List<GatePass> SavedPasses { get; } = [];

        public Task<GatePass?> GetByGatePassNumberAsync(Guid clientId, Guid siteId, string gatePassNumber, CancellationToken ct) =>
            Task.FromResult(SavedPasses.FirstOrDefault(x =>
                x.ClientId == clientId && x.SiteId == siteId &&
                string.Equals(x.GatePassNumber, gatePassNumber, StringComparison.OrdinalIgnoreCase)));

        public Task<GatePass?> GetByGatePassNumberAsync(string gatePassNumber, CancellationToken ct) =>
            Task.FromResult(SavedPasses.FirstOrDefault(x =>
                string.Equals(x.GatePassNumber, gatePassNumber, StringComparison.OrdinalIgnoreCase)));

        public Task<GatePass?> FindActiveByContainerAsync(Guid clientId, Guid siteId, string containerNumber, string gateType, CancellationToken ct) =>
            Task.FromResult(SavedPasses.FirstOrDefault(x =>
                x.ClientId == clientId && x.SiteId == siteId &&
                string.Equals(x.ContainerNumber, containerNumber, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.GateType, gateType, StringComparison.OrdinalIgnoreCase) &&
                (x.IsDeleted == null || x.IsDeleted == false) &&
                x.Status != "GATEPASS_CANCELLED"));

        public Task<IReadOnlyList<GatePass>> GetActivePassesForSiteAsync(Guid clientId, Guid siteId, string gateType, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<GatePass>>(SavedPasses.Where(x =>
                x.ClientId == clientId && x.SiteId == siteId &&
                string.Equals(x.GateType, gateType, StringComparison.OrdinalIgnoreCase) &&
                (x.IsDeleted == null || x.IsDeleted == false) &&
                x.Status != "GATEPASS_CANCELLED").ToList());

        public Task<PagedResult<GatePassListItemDto>> SearchAsync(Guid clientId, Guid siteId, GatePassSearchCriteria criteria, CancellationToken ct) =>
            Task.FromResult(new PagedResult<GatePassListItemDto>([], 1, 10, 0));

        public void Add(GatePass gatePass) => SavedPasses.Add(gatePass);

        public void Remove(GatePass gatePass) => SavedPasses.Remove(gatePass);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public bool SaveChangesCalled { get; set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveChangesCalled = true;
            return Task.FromResult(1);
        }

        public void ClearTracking() { }
    }
}
