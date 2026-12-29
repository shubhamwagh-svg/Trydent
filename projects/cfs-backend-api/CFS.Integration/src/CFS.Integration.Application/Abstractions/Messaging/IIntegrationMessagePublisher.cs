namespace CFS.Integration.Application.Abstractions.Messaging;

public interface IIntegrationMessagePublisher
{
    Task PublishAsync(string destination, string subject, string messageId, string correlationId, string payloadJson, CancellationToken ct);
}
