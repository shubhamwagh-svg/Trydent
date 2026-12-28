using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Infrastructure.Data;
using CFS.YardOps.Infrastructure.Equipment;
using CFS.YardOps.Infrastructure.Gate;
using CFS.YardOps.Infrastructure.Messaging;
using CFS.YardOps.Infrastructure.Persistence;
using CFS.YardOps.Infrastructure.Storage;
using CFS.YardOps.Infrastructure.Tasks;
using CFS.YardOps.Infrastructure.YardEvents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CFS.YardOps.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration cfg)
    {
        var cs = cfg.GetConnectionString("YardOps")
            ?? throw new InvalidOperationException("ConnectionStrings:YardOps is required.");

        services.AddDbContextPool<YardOpsDbContext>(
            o => o.UseNpgsql(cs, n => n.UseNetTopologySuite()),
            poolSize: 128);
        services.AddScoped<IYardOpsDbContext>(s => s.GetRequiredService<YardOpsDbContext>());

        services.Configure<BlobStorageOptions>(cfg.GetSection(BlobStorageOptions.Section));
        var blob = cfg["BlobStorage:ConnectionString"]
            ?? throw new InvalidOperationException("BlobStorage:ConnectionString is required.");
        services.AddSingleton(new BlobServiceClient(blob, new BlobClientOptions
        {
            Retry =
            {
                NetworkTimeout = TimeSpan.FromSeconds(15),
                MaxRetries = 3,
                Delay = TimeSpan.FromMilliseconds(250)
            }
        }));
        services.AddScoped<IImageStorage, AzureBlobImageStorage>();
        services.AddSingleton<YardEventImageBackgroundService>();
        services.AddSingleton<IYardEventImageQueue>(sp => sp.GetRequiredService<YardEventImageBackgroundService>());
        services.AddHostedService(sp => sp.GetRequiredService<YardEventImageBackgroundService>());

        services.Configure<ServiceBusOptions>(cfg.GetSection(ServiceBusOptions.Section));
        var sb = cfg["ServiceBus:ConnectionString"];
        if (ServiceBusOptions.IsConfigured(sb))
        {
            services.AddSingleton(new ServiceBusClient(sb!));
            services.AddHostedService<OutboxPublisherService>();
        }

        services.Configure<TaskReviewSyncOptions>(cfg.GetSection(TaskReviewSyncOptions.Section));
        services.AddHostedService<ReviewTaskCompletionBackgroundService>();

        services.Configure<EquipmentHealthMonitorOptions>(cfg.GetSection(EquipmentHealthMonitorOptions.Section));
        services.AddHostedService<EquipmentHealthMonitorBackgroundService>();

        services.Configure<ParkingAiOptions>(cfg.GetSection(ParkingAiOptions.Section));
        services.AddSingleton<IParkingAiClient, ParkingAiClient>();

        services.Configure<GateOptions>(cfg.GetSection(GateOptions.Section));
        services.AddSingleton<IGateHighRiskClient, GateHighRiskClient>();

        services.AddSingleton<IGateContainerSizeReader, GateContainerSizeReader>();
        services.AddSingleton<IGateOutStatusReader, GateOutStatusReader>();
        services.AddSingleton<IGateArrivalReader, GateArrivalReader>();
        services.AddSingleton<IGateInventoryHoldReader, GateInventoryHoldReader>();
        services.AddSingleton<IOperatorAlertCountReader, AlertsDbOperatorAlertCountReader>();
        services.AddSingleton<IAdminUserAliasReader, AdminDbUserAliasReader>();

        services.AddHealthChecks().AddDbContextCheck<YardOpsDbContext>("database", tags: ["ready"]);

        return services;
    }
}
