using Azure.Storage;
using Azure.Storage.Blobs;
using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Abstractions.Services;
using CFS.Gate.Infrastructure.Health;
using CFS.Gate.Infrastructure.Data;
using CFS.Gate.Infrastructure.Repositories;
using CFS.Gate.Infrastructure.Services;
using CFS.Gate.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CFS.Gate.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddGatePersistence(
        this IServiceCollection services,
        IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Postgres")
            ?? config["ConnectionStrings:Postgres"]
            ?? config["ConnectionStrings__Postgres"];

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:Postgres is required. Configure it via appsettings.Development.json, User Secrets, environment variables, or your production secret store.");
        }

        services.AddDbContextPool<GateDbContext>(
            options => options.UseNpgsql(connectionString),
            poolSize: 128);

        services.AddScoped<IVisitRepository, VisitRepository>();
        services.AddScoped<IGateDeviceRepository, GateDeviceRepository>();
        services.AddScoped<IDeviceEventRepository, DeviceEventRepository>();
        services.AddScoped<IGatePassRepository, GatePassRepository>();
        services.AddScoped<IGateCommandInboxRepository, GateCommandInboxRepository>();
        services.AddScoped<IYardTaskLocationReader, YardTaskLocationReader>();
        services.AddScoped<ICrossServiceAlertReader, AlertsServiceAlertReader>();
        services.AddScoped<ISiteAutoTaskReader, SiteAutoTaskReader>();
        services.AddScoped<IYardOpsTaskCreator, YardOpsTaskCreator>();
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<IHighRiskContainerRepository, HighRiskContainerRepository>();
        services.AddSingleton<IAlertsInternalClient, AlertsInternalClient>();
        services.AddScoped<Application.Abstractions.Services.IHighRiskActivityTriggerService, Application.Inventory.HighRisk.HighRiskActivityTriggerService>();
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<GateDbContext>());

        return services;
    }

    public static IServiceCollection AddGateInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.AddGatePersistence(config);

        var blobOptions = config
            .GetSection(AzureBlobStorageOptions.Section)
            .Get<AzureBlobStorageOptions>()
            ?? throw new InvalidOperationException("AzureBlob configuration is missing.");

        if (string.IsNullOrWhiteSpace(blobOptions.ConnectionString) &&
            (string.IsNullOrWhiteSpace(blobOptions.AccountName) || string.IsNullOrWhiteSpace(blobOptions.AccountKey)))
        {
            throw new InvalidOperationException(
                "AzureBlob:ConnectionString or AzureBlob:AccountName + AzureBlob:AccountKey is required.");
        }

        if (string.IsNullOrWhiteSpace(blobOptions.ContainerName))
            throw new InvalidOperationException("AzureBlob:ContainerName is required.");

        services.Configure<AzureBlobStorageOptions>(
            config.GetSection(AzureBlobStorageOptions.Section));

        services.AddSingleton<BlobServiceClient>(_ =>
        {
            var clientOptions = new BlobClientOptions
            {
                Retry =
                {
                    NetworkTimeout = TimeSpan.FromSeconds(15),
                    MaxRetries = 3,
                    Delay = TimeSpan.FromMilliseconds(250)
                }
            };

            if (!string.IsNullOrWhiteSpace(blobOptions.ConnectionString))
            {
                return new BlobServiceClient(blobOptions.ConnectionString, clientOptions);
            }

            var serviceUri = new Uri($"https://{blobOptions.AccountName}.blob.core.windows.net");
            var credential = new StorageSharedKeyCredential(blobOptions.AccountName, blobOptions.AccountKey);
            return new BlobServiceClient(serviceUri, credential, clientOptions);
        });

        services.AddScoped<IImageStorage, AzureBlobImageStorage>();

        services
            .AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("postgres", tags: ["ready"]);

        return services;
    }
}
