using CFS.Integration.Application.Abstractions.Persistence;
using CFS.Integration.Application.Webhooks;
using CFS.Integration.Domain.Entities;
using CFS.Integration.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Integration.Infrastructure.Webhooks;

public sealed class WebhookDeliveryWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<IntegrationWorkerOptions> options,
    ILogger<WebhookDeliveryWorker> logger) : BackgroundService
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
                var client = scope.ServiceProvider.GetRequiredService<PartnerWebhookClient>();
                var now = DateTimeOffset.UtcNow;
                var deliveries = await repo.GetDueWebhookDeliveriesAsync(now, settings.BatchSize, stoppingToken);

                foreach (var delivery in deliveries)
                {
                    var partner = await repo.GetPartnerByIdAsync(delivery.PartnerId, stoppingToken);
                    if (partner is null)
                    {
                        delivery.MarkPermanentFailure(null, "Integration partner is missing or inactive.", DateTimeOffset.UtcNow);
                        continue;
                    }

                    delivery.MarkProcessing(DateTimeOffset.UtcNow);
                    await uow.SaveChangesAsync(stoppingToken);

                    var result = await client.SendAsync(partner, delivery, stoppingToken);
                    var completedAt = DateTimeOffset.UtcNow;
                    var attemptNumber = delivery.AttemptCount + 1;
                    var success = result.StatusCode.HasValue && WebhookRetryPolicy.IsSuccess(result.StatusCode.Value);

                    repo.AddWebhookAttempt(WebhookAttempt.Create(
                        delivery.Id, attemptNumber, completedAt, result.StatusCode,
                        result.DurationMs, success, result.Error));

                    if (success)
                    {
                        delivery.MarkDelivered(result.StatusCode!.Value, completedAt);
                    }
                    else if (result.StatusCode.HasValue && WebhookRetryPolicy.IsPermanentFailure(result.StatusCode.Value))
                    {
                        delivery.MarkPermanentFailure(result.StatusCode, result.Error ?? $"HTTP {result.StatusCode}", completedAt);
                    }
                    else
                    {
                        var delay = WebhookRetryPolicy.GetNextDelay(delivery.AttemptCount);
                        if (delay is null)
                            delivery.MarkPermanentFailure(result.StatusCode, result.Error ?? "Maximum retry attempts exceeded.", completedAt);
                        else
                            delivery.ScheduleRetry(result.StatusCode, result.Error ?? $"HTTP {result.StatusCode}", completedAt, completedAt.Add(delay.Value));
                    }

                    await uow.SaveChangesAsync(stoppingToken);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Webhook delivery worker iteration failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(settings.PollIntervalSeconds), stoppingToken);
        }
    }
}
