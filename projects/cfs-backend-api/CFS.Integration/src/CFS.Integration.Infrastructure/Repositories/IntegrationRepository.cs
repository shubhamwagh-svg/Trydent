using CFS.Integration.Application.Abstractions.Persistence;
using CFS.Integration.Domain.Entities;
using CFS.Integration.Domain.Enums;
using CFS.Integration.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CFS.Integration.Infrastructure.Repositories;

public sealed class IntegrationRepository(IntegrationDbContext db) : IIntegrationRepository
{
    public Task<IntegrationPartner?> GetPartnerByCodeAsync(string code, CancellationToken ct) =>
        db.Partners.AsNoTracking().SingleOrDefaultAsync(x => x.Code == code && x.IsActive, ct);

    public Task<IntegrationPartner?> GetPartnerByIdAsync(Guid id, CancellationToken ct) =>
        db.Partners.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct);

    public async Task<IReadOnlyList<IntegrationPartner>> GetActivePartnersForEventAsync(
        string eventType, Guid? clientId, Guid? siteId, CancellationToken ct)
    {
        var normalized = eventType.Trim().ToLowerInvariant();
        return await (
            from p in db.Partners.AsNoTracking()
            join s in db.Subscriptions.AsNoTracking() on p.Id equals s.PartnerId
            where p.IsActive && s.Enabled && s.EventType == normalized
                  && (p.ClientId == null || p.ClientId == clientId)
                  && (p.SiteId == null || p.SiteId == siteId)
                  && p.CallbackUrl != null
            select p).Distinct().ToListAsync(ct);
    }

    public Task<InboundMessage?> GetInboundByExternalIdAsync(Guid partnerId, string externalMessageId, CancellationToken ct) =>
        db.InboundMessages.SingleOrDefaultAsync(x => x.PartnerId == partnerId && x.ExternalMessageId == externalMessageId, ct);

    public void AddInbound(InboundMessage message) => db.InboundMessages.Add(message);

    public Task<GatePassRecord?> GetGatePassAsync(Guid partnerId, string gatePassNumber, CancellationToken ct) =>
        db.GatePassRecords.SingleOrDefaultAsync(x => x.PartnerId == partnerId && x.GatePassNumber == gatePassNumber, ct);

    public async Task<IReadOnlyDictionary<string, GatePassRecord>> GetGatePassesByNumbersAsync(
        Guid partnerId, IReadOnlyCollection<string> gatePassNumbers, CancellationToken ct)
    {
        if (gatePassNumbers.Count == 0)
            return new Dictionary<string, GatePassRecord>(StringComparer.Ordinal);

        var distinct = gatePassNumbers.Distinct(StringComparer.Ordinal).ToArray();
        var records = await db.GatePassRecords
            .Where(x => x.PartnerId == partnerId && distinct.Contains(x.GatePassNumber))
            .ToListAsync(ct);

        return records.ToDictionary(x => x.GatePassNumber, StringComparer.Ordinal);
    }

    public void AddGatePass(GatePassRecord gatePass) => db.GatePassRecords.Add(gatePass);

    public void AddOutbox(IntegrationOutboxMessage message) => db.OutboxMessages.Add(message);

    public async Task<IReadOnlyList<IntegrationOutboxMessage>> GetPendingOutboxAsync(DateTimeOffset now, int take, CancellationToken ct) =>
        await db.OutboxMessages
            .Where(x => x.PublishedAt == null && (x.NextAttemptAt == null || x.NextAttemptAt <= now))
            .OrderBy(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(ct);

    public Task<OutboundEvent?> GetOutboundEventByEventIdAsync(string eventId, CancellationToken ct) =>
        db.OutboundEvents.SingleOrDefaultAsync(x => x.EventId == eventId, ct);

    public void AddOutboundEvent(OutboundEvent outboundEvent) => db.OutboundEvents.Add(outboundEvent);
    public void AddWebhookDelivery(WebhookDelivery delivery) => db.WebhookDeliveries.Add(delivery);

    public async Task<IReadOnlyList<WebhookDelivery>> GetDueWebhookDeliveriesAsync(DateTimeOffset now, int take, CancellationToken ct) =>
        await db.WebhookDeliveries
            .Where(x => (x.Status == WebhookDeliveryStatus.Pending || x.Status == WebhookDeliveryStatus.RetryScheduled)
                        && x.NextAttemptAt <= now)
            .OrderBy(x => x.NextAttemptAt)
            .Take(take)
            .ToListAsync(ct);

    public Task<WebhookDelivery?> GetWebhookDeliveryAsync(Guid id, CancellationToken ct) =>
        db.WebhookDeliveries.SingleOrDefaultAsync(x => x.Id == id, ct);

    public void AddWebhookAttempt(WebhookAttempt attempt) => db.WebhookAttempts.Add(attempt);
    public void AddPartner(IntegrationPartner partner) => db.Partners.Add(partner);
    public void AddSubscription(PartnerSubscription subscription) => db.Subscriptions.Add(subscription);
    public Task<bool> PartnerCodeExistsAsync(string code, CancellationToken ct) => db.Partners.AnyAsync(x => x.Code == code, ct);
}
