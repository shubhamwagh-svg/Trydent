using CFS.Alerts.Application.Common;
using CFS.Alerts.Application.Evaluation;
using CFS.Alerts.Application.Reports;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace CFS.Alerts.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(assembly));
        services.AddValidatorsFromAssembly(assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

        services.AddScoped<IAlertRuleResolver, AlertRuleResolver>();
        services.AddScoped<IAlertEvaluationEngine, AlertEvaluationEngine>();
        services.AddScoped<IEscalationProcessor, EscalationProcessor>();
        services.AddScoped<IReportManagementService, ReportManagementService>();

        return services;
    }
}
