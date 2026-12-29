using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using CFS.YardOps.Application.DisplaySettings;
using CFS.YardOps.Application.Equipment.Services;
using CFS.YardOps.Application.Tasks.Services;
using CFS.YardOps.Application.YardEvents;
using CFS.YardOps.Application.Zones;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CFS.YardOps.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly));
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

        services.TryAddSingleton<ITaskEventNotifier>(NullTaskEventNotifier.Instance);
        services.TryAddSingleton<ITaskRealtimeDispatcher>(NullTaskRealtimeDispatcher.Instance);
        services.TryAddSingleton<IGateContainerSizeReader>(NullGateContainerSizeReader.Instance);
        services.TryAddSingleton<IGateOutStatusReader>(NullGateOutStatusReader.Instance);
        services.TryAddSingleton<IGateArrivalReader>(NullGateArrivalReader.Instance);
        services.TryAddSingleton<IOperatorAlertCountReader>(NullOperatorAlertCountReader.Instance);
        services.TryAddSingleton<IAdminUserAliasReader>(NullAdminUserAliasReader.Instance);
        services.TryAddSingleton<IParkingAiClient>(NullParkingAiClient.Instance);
        services.TryAddSingleton<IGateHighRiskClient>(NullGateHighRiskClient.Instance);

        services.AddScoped<ITaskService, TaskService>();
        services.AddScoped<IEquipmentSensorService, EquipmentSensorService>();
        services.AddScoped<IOperatorOperationsService, OperatorOperationsService>();
        services.AddScoped<IRuleService, RuleService>();
        services.AddScoped<IDisplaySettingsService, DisplaySettingsService>();
        services.AddScoped<IZoneManagementService, ZoneManagementService>();
        services.AddScoped<ITaskYardEventSyncService, TaskYardEventSyncService>();
        services.AddScoped<IContainerSizeResolver, ContainerSizeResolver>();
        services.AddScoped<IYardEventImageAttachmentService, YardEventImageAttachmentService>();

        return services;
    }
}
