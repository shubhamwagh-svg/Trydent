using System.Text.Json;
using Azure.Messaging.ServiceBus;
using CFS.Integration.Application.Abstractions.Persistence;
using CFS.Integration.Application.Webhooks.Dto;
using CFS.Integration.Domain.Entities;
using CFS.Integration.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Integration.Infrastructure.Messaging;

public sealed class BusinessEventConsumerWorker : IHostedService, IAsyncDisposable
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ServiceBusProcessor _processor;
    private readonly ILogger<BusinessEventConsumerWorker> _logger;

    public BusinessEventConsumerWorker(
        IServiceScopeFactory scopeFactory,
        ServiceBusClient client,
        IOptions<ServiceBusOptions> options,
        ILogger<BusinessEventConsumerWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        var o = options.Value;
        _processor = client.CreateProcessor(o.BusinessEventsTopic, o.IntegrationSubscription, new ServiceBusProcessorOptions
        {
            AutoCompleteMessages = false,
            PrefetchCount = o.PrefetchCount,
            MaxConcurrentCalls = o.MaxConcurrentCalls,
            MaxAutoLockRenewalDuration = TimeSpan.FromMinutes(5)
        });
        _processor.ProcessMessageAsync += ProcessMessageAsync;
        _processor.ProcessErrorAsync += ProcessErrorAsync;
    }

    public Task StartAsync(CancellationToken ct) => _processor.StartProcessingAsync(ct);
    public Task StopAsync(CancellationToken ct) => _processor.StopProcessingAsync(ct);

    private async Task ProcessMessageAsync(ProcessMessageEventArgs args)
    {
        try
        {
            var json = args.Message.Body.ToString();
            var message = JsonSerializer.Deserialize<BusinessEventMessageV1>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (message is null || string.IsNullOrWhiteSpace(message.EventId) || string.IsNullOrWhiteSpace(message.EventType))
                throw new InvalidOperationException("Business event payload is invalid.");

            using var scope = _scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IIntegrationRepository>();
            var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            if (await repo.GetOutboundEventByEventIdAsync(message.EventId, args.CancellationToken) is not null)
            {
                await args.CompleteMessageAsync(args.Message, args.CancellationToken);
                return;
            }

            var outbound = OutboundEvent.Create(
                message.EventId,
                message.EventType,
                message.ClientId,
                message.SiteId,
                json,
                message.OccurredAt,
                DateTimeOffset.UtcNow);

            repo.AddOutboundEvent(outbound);

            var partners = await repo.GetActivePartnersForEventAsync(
                message.EventType, message.ClientId, message.SiteId, args.CancellationToken);

            foreach (var partner in partners)
            {
                var envelope = new WebhookEnvelopeV1(
                    "Prosper-SYMS",
                    partner.ExpectedSender,
                    message.EventId,
                    message.EventType,
                    message.OccurredAt,
                    message.SiteId,
                    message.ContainerNumber,
                    message.GatePassNumber,
                    message.VisitId,
                    message.Data);

                repo.AddWebhookDelivery(WebhookDelivery.Create(
                    outbound.Id,
                    partner.Id,
                    message.EventId,
                    message.EventType,
                    JsonSerializer.Serialize(envelope),
                    DateTimeOffset.UtcNow));
            }

            await uow.SaveChangesAsync(args.CancellationToken);
            await args.CompleteMessageAsync(args.Message, args.CancellationToken);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Malformed business event {MessageId}; dead-lettering.", args.Message.MessageId);
            await args.DeadLetterMessageAsync(args.Message, "InvalidJson", ex.Message, args.CancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Business event processing failed for {MessageId}.", args.Message.MessageId);
            await args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken);
        }
    }

    private Task ProcessErrorAsync(ProcessErrorEventArgs args)
    {
        _logger.LogError(args.Exception,
            "Service Bus processor error. Namespace {Namespace}; Entity {Entity}; Source {Source}",
            args.FullyQualifiedNamespace, args.EntityPath, args.ErrorSource);
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _processor.DisposeAsync();
}
