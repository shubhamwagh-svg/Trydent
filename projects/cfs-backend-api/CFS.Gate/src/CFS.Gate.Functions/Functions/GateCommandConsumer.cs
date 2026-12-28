using System.Text.Json;
using Azure.Messaging.ServiceBus;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Features.GatePasses.Contracts;
using MediatR;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace CFS.Gate.Functions.Functions;

public sealed class GateCommandConsumer
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IMediator _mediator;
    private readonly IMessageContextScope _messageContextScope;
    private readonly ILogger<GateCommandConsumer> _logger;

    public GateCommandConsumer(
        IMediator mediator,
        IMessageContextScope messageContextScope,
        ILogger<GateCommandConsumer> logger)
    {
        _mediator = mediator;
        _messageContextScope = messageContextScope;
        _logger = logger;
    }

    [Function(nameof(GateCommandConsumer))]
    public async Task Run(
        [ServiceBusTrigger(
            "%GateCommandsQueueName%",
            Connection = "ServiceBusConnection")]
        ServiceBusReceivedMessage message,
        CancellationToken cancellationToken)
    {
        var messageBody = message.Body?.ToString();
        var messageId = message.MessageId;
        var subject = message.Subject;
        var correlationId = message.CorrelationId;
        var deliveryCount = message.DeliveryCount;
        var enqueuedTime = message.EnqueuedTime;

        _logger.LogInformation(
            "Processing Service Bus message. MessageId: {MessageId}, CorrelationId: {CorrelationId}, Subject: {Subject}, DeliveryCount: {DeliveryCount}, EnqueuedTime: {EnqueuedTime}",
            messageId,
            correlationId,
            subject,
            deliveryCount,
            enqueuedTime);

        if (string.IsNullOrWhiteSpace(messageBody))
        {
            _logger.LogError("Gate command message body is empty. MessageId: {MessageId}", messageId);
            throw new JsonException("Gate command message body is empty.");
        }

        try
        {
            var dto = DeserializeGatePassMessage(messageBody);
            if (dto is null || string.IsNullOrWhiteSpace(dto.GatePassNumber))
            {
                _logger.LogError(
                    "Gate command payload could not be deserialized into GatePassCommandMessageV1. MessageId: {MessageId}, Body: {MessageBody}",
                    messageId,
                    messageBody);
                throw new JsonException("Gate command payload could not be deserialized into GatePassCommandMessageV1.");
            }

            if (!dto.ClientId.HasValue || dto.ClientId.Value == Guid.Empty ||
                !dto.SiteId.HasValue || dto.SiteId.Value == Guid.Empty)
            {
                _logger.LogError(
                    "Gate command message is missing required multi-tenant identifiers. ClientId: {ClientId}, SiteId: {SiteId}, MessageId: {MessageId}",
                    dto.ClientId,
                    dto.SiteId,
                    messageId);
                throw new JsonException("Gate command message must contain valid non-empty ClientId and SiteId.");
            }

            // Validate MessageId consistency if payload and Service Bus header both supply GUID
            if (dto.MessageId != Guid.Empty &&
                !string.IsNullOrWhiteSpace(messageId) &&
                Guid.TryParse(messageId, out var parsedSbId) &&
                parsedSbId != dto.MessageId)
            {
                _logger.LogError(
                    "Service Bus MessageId '{SbMessageId}' does not match payload MessageId '{PayloadMessageId}'.",
                    messageId,
                    dto.MessageId);
                throw new JsonException("Service Bus MessageId does not match payload MessageId.");
            }

            // Establish message-scoped context dynamically from trusted Integration payload
            _messageContextScope.SetContext(
                userId: Guid.Empty,
                clientId: dto.ClientId.Value,
                siteId: dto.SiteId.Value);

            var effectiveMessageId = !string.IsNullOrWhiteSpace(messageId)
                ? messageId
                : (dto.MessageId != Guid.Empty
                    ? dto.MessageId.ToString("D")
                    : $"AUTO-{dto.GatePassNumber}-{dto.Action}-{dto.ContainerNumber}");

            var command = dto.ToCommand(effectiveMessageId, subject, correlationId);

            _logger.LogInformation(
                "Dispatching ProcessGatePassCommand for GatePassNumber: {GatePassNumber}, ClientId: {ClientId}, SiteId: {SiteId}, MessageId: {MessageId}",
                command.GatePassNumber,
                command.ClientId,
                command.SiteId,
                command.MessageId);

            var result = await _mediator.Send(command, cancellationToken);

            _logger.LogInformation(
                "Gate pass command {GatePassNumber} completed with status: {Status}. Message: {Message}",
                result.GatePassNumber,
                result.Status,
                result.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to process Service Bus message. MessageId: {MessageId}, CorrelationId: {CorrelationId}, DeliveryCount: {DeliveryCount}",
                messageId,
                correlationId,
                deliveryCount);
            throw;
        }
    }

    private static GatePassCommandMessageV1? DeserializeGatePassMessage(string messageBody)
    {
        var direct = JsonSerializer.Deserialize<GatePassCommandMessageV1>(messageBody, SerializerOptions);
        if (direct is not null && !string.IsNullOrWhiteSpace(direct.GatePassNumber))
        {
            return direct;
        }

        using var doc = JsonDocument.Parse(messageBody);
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            if (doc.RootElement.TryGetProperty("payload", out var prop) ||
                doc.RootElement.TryGetProperty("Payload", out prop) ||
                doc.RootElement.TryGetProperty("data", out prop) ||
                doc.RootElement.TryGetProperty("Data", out prop) ||
                doc.RootElement.TryGetProperty("body", out prop) ||
                doc.RootElement.TryGetProperty("Body", out prop))
            {
                var innerJson = prop.GetRawText();
                return JsonSerializer.Deserialize<GatePassCommandMessageV1>(innerJson, SerializerOptions);
            }
        }

        return direct;
    }
}
