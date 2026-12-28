using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Abstractions.Security;
using CFS.Gate.Application.Common.Behaviors;
using CFS.Gate.Functions.Security;
using CFS.Gate.Functions.Storage;
using CFS.Gate.Infrastructure;
using FluentValidation;
using MediatR;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices((context, services) =>
    {
        // Application Insights & Worker Logging
        services.AddApplicationInsightsTelemetryWorkerService();
        services.ConfigureFunctionsApplicationInsights();

        // MediatR - Background command and handler discovery
        services.AddMediatR(config =>
            config.RegisterServicesFromAssembly(typeof(ValidationBehavior<,>).Assembly));

        // FluentValidation & Validation Behavior
        services.AddValidatorsFromAssembly(typeof(ValidationBehavior<,>).Assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

        // PostgreSQL & Gate Persistence (DbContext, Repositories, UnitOfWork)
        if (!string.IsNullOrWhiteSpace(context.Configuration["AzureBlob:ConnectionString"]) ||
            !string.IsNullOrWhiteSpace(context.Configuration["AzureBlob:AccountName"]))
        {
            services.AddGateInfrastructure(context.Configuration);
        }
        else
        {
            services.AddGatePersistence(context.Configuration);
            services.AddSingleton<IImageStorage, NullImageStorage>();
        }

        // Dynamic message-scoped tenant context (no hardcoded IDs)
        services.AddScoped<MessageRequestContextAccessor>();
        services.AddScoped<IRequestContextAccessor>(sp => sp.GetRequiredService<MessageRequestContextAccessor>());
        services.AddScoped<IMessageContextScope>(sp => sp.GetRequiredService<MessageRequestContextAccessor>());
    })
    .Build();

await host.RunAsync();
