using Azure.Messaging.ServiceBus;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.YardOps.Infrastructure.Messaging;

public sealed class OutboxPublisherService(
    IServiceScopeFactory scopes,
    ServiceBusClient bus,
    IOptions<ServiceBusOptions> options,
    ILogger<OutboxPublisherService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!ServiceBusOptions.IsConfigured(options.Value.ConnectionString))
        {
            log.LogInformation("OutboxPublisherService idle because ServiceBus:ConnectionString is not configured.");
            return;
        }

        var sender = bus.CreateSender(options.Value.EntityName);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<YardOpsDbContext>();

                var rows = await db.OutboxMessages
                    .Where(x => x.ProcessedAt == null && x.AttemptCount < 20)
                    .OrderBy(x => x.OccurredAt)
                    .Take(50)
                    .ToListAsync(stoppingToken);

                foreach (var row in rows)
                {
                    try
                    {
                        var msg = new ServiceBusMessage(row.Payload)
                        {
                            MessageId = row.Id.ToString(),
                            Subject = row.Type,
                            ContentType = "application/json"
                        };

                        await sender.SendMessageAsync(msg, stoppingToken);
                        row.ProcessedAt = DateTimeOffset.UtcNow;
                        row.LastError = null;
                    }
                    catch (Exception ex)
                    {
                        row.AttemptCount++;
                        row.LastError = ex.Message[..Math.Min(ex.Message.Length, 2000)];
                        log.LogError(ex, "Failed to publish outbox {OutboxId}", row.Id);
                    }
                }

                if (rows.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);
                }
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Outbox publisher loop failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }
}
