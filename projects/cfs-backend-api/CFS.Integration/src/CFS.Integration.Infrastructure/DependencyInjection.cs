using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Security.KeyVault.Secrets;
using CFS.Integration.Application.Abstractions.Messaging;
using CFS.Integration.Application.Abstractions.Persistence;
using CFS.Integration.Application.Abstractions.Secrets;
using CFS.Integration.Infrastructure.Bootstrap;
using CFS.Integration.Infrastructure.Configuration;
using CFS.Integration.Infrastructure.Data;
using CFS.Integration.Infrastructure.Health;
using CFS.Integration.Infrastructure.Messaging;
using CFS.Integration.Infrastructure.Repositories;
using CFS.Integration.Infrastructure.Secrets;
using CFS.Integration.Infrastructure.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CFS.Integration.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIntegrationInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Postgres");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("ConnectionStrings:Postgres is required.");

        services.AddDbContextPool<IntegrationDbContext>(o =>
            o.UseNpgsql(connectionString, npgsql =>
                npgsql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorCodesToAdd: null))
             .UseSnakeCaseNamingConvention(), poolSize: 128);
        services.AddScoped<IIntegrationRepository, IntegrationRepository>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<IntegrationDbContext>());

        services.Configure<ServiceBusOptions>(config.GetSection(ServiceBusOptions.Section));
        services.Configure<KeyVaultOptions>(config.GetSection(KeyVaultOptions.Section));
        services.Configure<IntegrationWorkerOptions>(config.GetSection(IntegrationWorkerOptions.Section));
        services.Configure<PartnerBootstrapOptions>(config.GetSection(PartnerBootstrapOptions.Section));

        var serviceBus = config.GetSection(ServiceBusOptions.Section).Get<ServiceBusOptions>() ?? new ServiceBusOptions();
        if (string.IsNullOrWhiteSpace(serviceBus.ConnectionString) && string.IsNullOrWhiteSpace(serviceBus.FullyQualifiedNamespace))
            throw new InvalidOperationException("Configure ServiceBus:ConnectionString or ServiceBus:FullyQualifiedNamespace.");

        services.AddSingleton(_ =>
            !string.IsNullOrWhiteSpace(serviceBus.ConnectionString)
                ? new ServiceBusClient(serviceBus.ConnectionString)
                : new ServiceBusClient(serviceBus.FullyQualifiedNamespace, new DefaultAzureCredential()));

        services.AddSingleton<IIntegrationMessagePublisher, ServiceBusMessagePublisher>();

        var keyVault = config.GetSection(KeyVaultOptions.Section).Get<KeyVaultOptions>() ?? new KeyVaultOptions();
        if (!string.IsNullOrWhiteSpace(keyVault.VaultUri))
        {
            services.AddSingleton(_ => new SecretClient(new Uri(keyVault.VaultUri), new DefaultAzureCredential()));
            services.AddSingleton<ISecretProvider, KeyVaultSecretProvider>();
        }
        else
        {
            services.AddSingleton<ISecretProvider, ConfigurationSecretProvider>();
        }

        services.AddHttpClient<PartnerWebhookClient>((sp, client) =>
        {
            var worker = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<IntegrationWorkerOptions>>().Value;
            client.Timeout = TimeSpan.FromSeconds(Math.Max(5, worker.WebhookTimeoutSeconds));
        });

        var workers = config.GetSection(IntegrationWorkerOptions.Section).Get<IntegrationWorkerOptions>()
            ?? new IntegrationWorkerOptions();

        if (workers.Enabled)
        {
            services.AddHostedService<PartnerBootstrapHostedService>();
            services.AddHostedService<OutboxPublisherWorker>();
            services.AddHostedService<BusinessEventConsumerWorker>();
            services.AddHostedService<WebhookDeliveryWorker>();
        }

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("postgres", tags: ["ready"]);

        return services;
    }
}
