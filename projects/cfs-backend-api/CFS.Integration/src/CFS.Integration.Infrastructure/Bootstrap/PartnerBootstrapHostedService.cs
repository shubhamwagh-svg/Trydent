using System.Security.Cryptography;
using System.Text;
using CFS.Integration.Application.Abstractions.Persistence;
using CFS.Integration.Domain.Entities;
using CFS.Integration.Domain.Enums;
using CFS.Integration.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Integration.Infrastructure.Bootstrap;

public sealed class PartnerBootstrapHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<PartnerBootstrapOptions> options,
    ILogger<PartnerBootstrapHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (!o.Enabled)
            return;

        if (string.IsNullOrWhiteSpace(o.ApiKey))
        {
            logger.LogWarning("Partner bootstrap enabled but PartnerBootstrap:ApiKey is empty. Bootstrap skipped.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var repo = scope.ServiceProvider.GetRequiredService<IIntegrationRepository>();
                var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

                if (await repo.PartnerCodeExistsAsync(o.Code, stoppingToken))
                    return;

                if (!Enum.TryParse<WebhookAuthType>(o.WebhookAuthType, true, out var authType))
                    authType = WebhookAuthType.HmacSha256;

                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(o.ApiKey)));
                var partner = IntegrationPartner.Create(
                    o.Code, o.Name, o.ExpectedSender, o.ExpectedReceiver, hash,
                    o.ClientId, o.SiteId, o.CallbackUrl, authType,
                    o.WebhookSecretName, o.ApiKeyHeaderName, DateTimeOffset.UtcNow);

                repo.AddPartner(partner);
                foreach (var eventType in o.Events.Distinct(StringComparer.OrdinalIgnoreCase))
                    repo.AddSubscription(PartnerSubscription.Create(partner.Id, eventType, DateTimeOffset.UtcNow));

                await uow.SaveChangesAsync(stoppingToken);
                logger.LogInformation("Bootstrapped integration partner {PartnerCode}.", o.Code);
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not bootstrap partner {PartnerCode} due to database connectivity issue. Retrying in 10 seconds...", o.Code);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}
