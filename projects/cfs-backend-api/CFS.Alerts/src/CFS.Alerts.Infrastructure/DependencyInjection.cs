using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Reports;
using CFS.Alerts.Infrastructure.Data;
using CFS.Alerts.Infrastructure.Notifications;
using CFS.Alerts.Infrastructure.Readers;
using CFS.Alerts.Infrastructure.Reports;
using CFS.Alerts.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CFS.Alerts.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration cfg)
    {
        var cs = cfg.GetConnectionString("Alerts")
            ?? cfg.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Alerts (or Postgres) is required.");

        services.AddDbContext<AlertsDbContext>(o => o.UseNpgsql(cs));
        services.AddScoped<IAlertsDbContext>(sp => sp.GetRequiredService<AlertsDbContext>());

        services.AddSingleton<IGateDataReader, GateDataReader>();
        services.AddSingleton<IYardOpsDataReader, YardOpsDataReader>();
        services.AddSingleton<IAdminDataReader, AdminDataReader>();

        services.Configure<NotificationOptions>(cfg.GetSection(NotificationOptions.Section));
        services.Configure<AlertsWorkerOptions>(cfg.GetSection(AlertsWorkerOptions.Section));
        services.Configure<ReportsWorkerOptions>(cfg.GetSection(ReportsWorkerOptions.Section));
        services.AddHttpClient("SmsProvider", c => c.Timeout = TimeSpan.FromSeconds(5));
        services.AddScoped<INotificationSender, NotificationSender>();

        services.AddSingleton<IReportQueryExecutor, NpgsqlReportQueryExecutor>();
        services.AddSingleton<IReportFileGenerator, ReportFileGenerator>();
        services.AddSingleton<IReportEmailSender, SmtpReportEmailSender>();
        services.AddScoped<ReportDispatchProcessor>();
        services.AddSingleton<ReportSchedulerBackgroundService>();
        services.AddSingleton<IReportDispatchQueue>(sp => sp.GetRequiredService<ReportSchedulerBackgroundService>());
        services.AddHostedService(sp => sp.GetRequiredService<ReportSchedulerBackgroundService>());

        services.AddHostedService<AlertEvaluationBackgroundService>();
        services.AddHostedService<AlertEscalationBackgroundService>();

        services.AddHealthChecks()
            .AddDbContextCheck<AlertsDbContext>("database", tags: ["ready"]);

        return services;
    }
}
