using Azure.Messaging.ServiceBus;
using CFS.Integration.Application.Abstractions.Messaging;

namespace CFS.Integration.Infrastructure.Messaging;

public sealed class ServiceBusMessagePublisher(ServiceBusClient client) : IIntegrationMessagePublisher, IAsyncDisposable
{
    private readonly Dictionary<string, ServiceBusSender> _senders = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task PublishAsync(
        string destination, string subject, string messageId,
        string correlationId, string payloadJson, CancellationToken ct)
    {
        var sender = await GetSenderAsync(destination);
        var message = new ServiceBusMessage(payloadJson)
        {
            ContentType = "application/json",
            Subject = subject,
            MessageId = messageId,
            CorrelationId = correlationId
        };
        message.ApplicationProperties["schemaVersion"] = 1;
        await sender.SendMessageAsync(message, ct);
    }

    private async Task<ServiceBusSender> GetSenderAsync(string destination)
    {
        if (_senders.TryGetValue(destination, out var cached))
            return cached;

        await _lock.WaitAsync();
        try
        {
            if (_senders.TryGetValue(destination, out cached))
                return cached;

            var sender = client.CreateSender(destination);
            _senders[destination] = sender;
            return sender;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var sender in _senders.Values)
            await sender.DisposeAsync();
        _lock.Dispose();
    }
}
