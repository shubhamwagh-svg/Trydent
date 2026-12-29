using System.Text.Json;
using Azure.Messaging.ServiceBus;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Features.GatePasses.Commands;
using CFS.Gate.Functions.Functions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CFS.Gate.Test.Features.GatePasses;

public sealed class GateCommandConsumerTests
{
    [Fact]
    public async Task EmptyMessageBody_ThrowsJsonException()
    {
        var mediator = new FakeMediator();
        var contextScope = new FakeMessageContextScope();
        var consumer = new GateCommandConsumer(mediator, contextScope, NullLogger<GateCommandConsumer>.Instance);
        var message = ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("   "),
            messageId: "msg-empty-1");

        var ex = await Assert.ThrowsAsync<JsonException>(() => consumer.Run(message, CancellationToken.None));
        Assert.Equal("Gate command message body is empty.", ex.Message);
        Assert.Null(mediator.SentCommand);
    }

    [Fact]
    public async Task MalformedJsonPayload_ThrowsJsonException()
    {
        var mediator = new FakeMediator();
        var contextScope = new FakeMessageContextScope();
        var consumer = new GateCommandConsumer(mediator, contextScope, NullLogger<GateCommandConsumer>.Instance);
        var message = ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("""{"randomField": 123}"""),
            messageId: "msg-malformed-1");

        var ex = await Assert.ThrowsAsync<JsonException>(() => consumer.Run(message, CancellationToken.None));
        Assert.Equal("Gate command payload could not be deserialized into GatePassCommandMessageV1.", ex.Message);
        Assert.Null(mediator.SentCommand);
    }

    [Fact]
    public async Task MissingTenantIds_NullJsonValues_ThrowsJsonException()
    {
        var mediator = new FakeMediator();
        var contextScope = new FakeMessageContextScope();
        var consumer = new GateCommandConsumer(mediator, contextScope, NullLogger<GateCommandConsumer>.Instance);
        var json = """
        {
            "schemaVersion": 1,
            "messageId": "00000000-0000-0000-0000-000000000001",
            "partnerId": "00000000-0000-0000-0000-000000000002",
            "clientId": null,
            "siteId": null,
            "action": "CREATE",
            "gatePassNumber": "GP-9999",
            "containerNumber": "MSCU1234567",
            "containerSize": "40FT",
            "cargoStatus": "LOADED",
            "cycleType": "IMPORT",
            "gateType": "GATE_IN",
            "gatePassStatus": "GATEPASS_CREATED",
            "receivedAt": "2026-10-01T08:00:00Z",
            "correlationId": "trace-id"
        }
        """;
        var message = ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString(json),
            messageId: "00000000-0000-0000-0000-000000000001");

        var ex = await Assert.ThrowsAsync<JsonException>(() => consumer.Run(message, CancellationToken.None));
        Assert.Equal("Gate command message must contain valid non-empty ClientId and SiteId.", ex.Message);
        Assert.Null(contextScope.ClientId);
    }

    [Fact]
    public async Task MismatchedMessageId_ThrowsJsonException()
    {
        var mediator = new FakeMediator();
        var contextScope = new FakeMessageContextScope();
        var consumer = new GateCommandConsumer(mediator, contextScope, NullLogger<GateCommandConsumer>.Instance);
        var json = $$"""
        {
            "schemaVersion": 1,
            "messageId": "00000000-0000-0000-0000-000000000001",
            "partnerId": "00000000-0000-0000-0000-000000000002",
            "clientId": "{{Guid.NewGuid()}}",
            "siteId": "{{Guid.NewGuid()}}",
            "action": "CREATE",
            "gatePassNumber": "GP-9999",
            "containerNumber": "MSCU1234567",
            "containerSize": "40FT",
            "cargoStatus": "LOADED",
            "cycleType": "IMPORT",
            "gateType": "GATE_IN",
            "gatePassStatus": "GATEPASS_CREATED",
            "receivedAt": "2026-10-01T08:00:00Z",
            "correlationId": "trace-id"
        }
        """;
        var message = ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString(json),
            messageId: "00000000-0000-0000-0000-000000000099"); // Different GUID

        var ex = await Assert.ThrowsAsync<JsonException>(() => consumer.Run(message, CancellationToken.None));
        Assert.Equal("Service Bus MessageId does not match payload MessageId.", ex.Message);
    }

    [Fact]
    public async Task ValidMessagePayload_EstablishesTenantScopeAndDispatches()
    {
        var mediator = new FakeMediator();
        var contextScope = new FakeMessageContextScope();
        var consumer = new GateCommandConsumer(mediator, contextScope, NullLogger<GateCommandConsumer>.Instance);
        var msgId = Guid.NewGuid();
        var partnerId = Guid.NewGuid();
        var clientId = Guid.NewGuid();
        var siteId = Guid.NewGuid();
        var json = $$"""
        {
            "schemaVersion": 1,
            "messageId": "{{msgId}}",
            "partnerId": "{{partnerId}}",
            "clientId": "{{clientId}}",
            "siteId": "{{siteId}}",
            "action": "CREATE",
            "gatePassNumber": "GP-9999",
            "containerNumber": "MSCU1234567",
            "containerSize": "40FT",
            "cargoStatus": "LOADED",
            "cycleType": "IMPORT",
            "gateType": "GATE_IN",
            "gatePassStatus": "GATEPASS_CREATED",
            "receivedAt": "2026-10-01T08:00:00Z",
            "correlationId": "trace-123"
        }
        """;
        var message = ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString(json),
            messageId: msgId.ToString("D"),
            subject: "GatePassCreated");

        await consumer.Run(message, CancellationToken.None);

        Assert.Equal(clientId, contextScope.ClientId);
        Assert.Equal(siteId, contextScope.SiteId);
        Assert.NotNull(mediator.SentCommand);
        Assert.Equal(clientId, mediator.SentCommand.ClientId);
        Assert.Equal(siteId, mediator.SentCommand.SiteId);
        Assert.Equal(partnerId, mediator.SentCommand.PartnerId);
        Assert.Equal(msgId.ToString("D"), mediator.SentCommand.MessageId);
        Assert.Equal("GatePassCreated", mediator.SentCommand.Subject);
        Assert.Equal("GP-9999", mediator.SentCommand.GatePassNumber);
        Assert.Equal("GATEPASS_CREATED", mediator.SentCommand.Status);
    }

    private sealed class FakeMessageContextScope : IMessageContextScope
    {
        public Guid? UserId { get; private set; }
        public Guid? ClientId { get; private set; }
        public Guid? SiteId { get; private set; }

        public void SetContext(Guid userId, Guid clientId, Guid siteId)
        {
            UserId = userId;
            ClientId = clientId;
            SiteId = siteId;
        }
    }

    private sealed class FakeMediator : IMediator
    {
        public ProcessGatePassCommand? SentCommand { get; private set; }

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is ProcessGatePassCommand command)
            {
                SentCommand = command;
                var result = new ProcessGatePassResult(command.GatePassNumber, "CREATED", DateTimeOffset.UtcNow);
                return Task.FromResult((TResponse)(object)result);
            }

            throw new NotSupportedException();
        }

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task Publish(object notification, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification =>
            Task.CompletedTask;
    }
}
