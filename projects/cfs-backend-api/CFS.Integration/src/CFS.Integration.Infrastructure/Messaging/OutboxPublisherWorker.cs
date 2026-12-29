using CFS.Integration.Application.Abstractions.Messaging;
using CFS.Integration.Application.Abstractions.Persistence;
using CFS.Integration.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Integration.Infrastructure.Messaging;

public sealed class OutboxPublisherWorker(
    IServiceScopeFactory scopeFactory,
    IIntegrationMessagePublisher publisher,
    IOptions<IntegrationWorkerOptions> options,
    ILogger<OutboxPublisherWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var repo = scope.ServiceProvider.GetRequiredService<IIntegrationRepository>();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                var now = DateTimeOffset.UtcNow;
                var batch = await repo.GetPendingOutboxAsync(now, settings.BatchSize, stoppingToken);

                foreach (var item in batch)
                {
                    try
                    {
                        await publisher.PublishAsync(
                            item.Destination, item.Subject, item.MessageId,
                            item.CorrelationId, item.PayloadJson, stoppingToken);
                        item.MarkPublished(DateTimeOffset.UtcNow);
                    }
                    catch (Exception ex)
                    {
                        var delay = TimeSpan.FromSeconds(Math.Min(300, Math.Pow(2, Math.Min(item.AttemptCount + 1, 8)) * 5));
                        item.MarkFailed(ex.Message, DateTimeOffset.UtcNow.Add(delay));
                        logger.LogWarning(ex, "Outbox publish failed for {MessageId}", item.MessageId);
                    }
                }

                if (batch.Count > 0)
                    await uow.SaveChangesAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox publisher iteration failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(settings.PollIntervalSeconds), stoppingToken);
        }
    }
}
