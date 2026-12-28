using CFS.Integration.Domain.Entities;
using CFS.Integration.Domain.Enums;

namespace CFS.Integration.Application.Abstractions.Persistence;

public interface IIntegrationRepository
{
    Task<IntegrationPartner?> GetPartnerByCodeAsync(string code, CancellationToken ct);
    Task<IntegrationPartner?> GetPartnerByIdAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<IntegrationPartner>> GetActivePartnersForEventAsync(string eventType, Guid? clientId, Guid? siteId, CancellationToken ct);

    Task<InboundMessage?> GetInboundByExternalIdAsync(Guid partnerId, string externalMessageId, CancellationToken ct);
    void AddInbound(InboundMessage message);

    Task<GatePassRecord?> GetGatePassAsync(Guid partnerId, string gatePassNumber, CancellationToken ct);
    Task<IReadOnlyDictionary<string, GatePassRecord>> GetGatePassesByNumbersAsync(Guid partnerId, IReadOnlyCollection<string> gatePassNumbers, CancellationToken ct);
    void AddGatePass(GatePassRecord gatePass);

    void AddOutbox(IntegrationOutboxMessage message);
    Task<IReadOnlyList<IntegrationOutboxMessage>> GetPendingOutboxAsync(DateTimeOffset now, int take, CancellationToken ct);

    Task<OutboundEvent?> GetOutboundEventByEventIdAsync(string eventId, CancellationToken ct);
    void AddOutboundEvent(OutboundEvent outboundEvent);
    void AddWebhookDelivery(WebhookDelivery delivery);
    Task<IReadOnlyList<WebhookDelivery>> GetDueWebhookDeliveriesAsync(DateTimeOffset now, int take, CancellationToken ct);
    Task<WebhookDelivery?> GetWebhookDeliveryAsync(Guid id, CancellationToken ct);
    void AddWebhookAttempt(WebhookAttempt attempt);

    void AddPartner(IntegrationPartner partner);
    void AddSubscription(PartnerSubscription subscription);
    Task<bool> PartnerCodeExistsAsync(string code, CancellationToken ct);
}
