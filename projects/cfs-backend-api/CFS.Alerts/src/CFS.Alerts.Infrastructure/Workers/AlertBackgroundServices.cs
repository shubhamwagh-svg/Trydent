using CFS.Alerts.Application.Abstractions;
using CFS.Alerts.Application.Alerts;
using CFS.Alerts.Application.Evaluation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Alerts.Infrastructure.Workers;

public sealed class AlertsWorkerOptions
{
    public const string Section = "AlertsWorker";

    public bool Enabled { get; set; } = true;
    public int EvaluationIntervalSeconds { get; set; } = 30;
    public int EscalationIntervalSeconds { get; set; } = 30;
}

public sealed class AlertEvaluationBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<AlertsWorkerOptions> options,
    ILogger<AlertEvaluationBackgroundService> logger,
    IConfiguration? configuration = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("AlertEvaluationBackgroundService is disabled by configuration.");
            return;
        }

        // Brief startup delay to let DB schema init complete
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            if (AlertGenerationToggle.IsEnabled(configuration))
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var gateReader = scope.ServiceProvider.GetRequiredService<IGateDataReader>();
                    var db = scope.ServiceProvider.GetRequiredService<IAlertsDbContext>();
                    var engine = scope.ServiceProvider.GetRequiredService<IAlertEvaluationEngine>();

                    var gateTenants = await gateReader.GetActiveTenantsAsync(stoppingToken);
                    var localTenants = await db.SiteAlertSettings.AsNoTracking()
                        .Select(s => new { s.ClientId, s.SiteId })
                        .ToListAsync(stoppingToken);

                    var scopes = gateTenants
                        .Concat(localTenants.Select(x => new Application.DTOs.TenantSiteScope(x.ClientId, x.SiteId)))
                        .Distinct()
                        .ToList();

                    foreach (var tenant in scopes)
                    {
                        if (stoppingToken.IsCancellationRequested || !AlertGenerationToggle.IsEnabled(configuration)) break;
                        await engine.EvaluateSiteAsync(tenant.ClientId, tenant.SiteId, stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Error during scheduled cross-service alert evaluation cycle.");
                }
            }
            else
            {
                logger.LogDebug("Skipping scheduled alert evaluation cycle because Alerts:Enabled is false.");
            }

            var interval = TimeSpan.FromSeconds(Math.Clamp(options.Value.EvaluationIntervalSeconds, 10, 3600));
            await Task.Delay(interval, stoppingToken);
        }
    }
}

public sealed class AlertEscalationBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<AlertsWorkerOptions> options,
    ILogger<AlertEscalationBackgroundService> logger,
    IConfiguration? configuration = null) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("AlertEscalationBackgroundService is disabled by configuration.");
            return;
        }

        await Task.Delay(TimeSpan.FromSeconds(8), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            if (AlertGenerationToggle.IsEnabled(configuration))
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var processor = scope.ServiceProvider.GetRequiredService<IEscalationProcessor>();
                    var count = await processor.ProcessOverdueEscalationsAsync(null, stoppingToken);
                    if (count > 0)
                    {
                        logger.LogInformation("Auto-escalated {Count} overdue alert(s).", count);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Error during scheduled alert SLA escalation sweep.");
                }
            }
            else
            {
                logger.LogDebug("Skipping scheduled alert SLA escalation sweep because Alerts:Enabled is false.");
            }

            var interval = TimeSpan.FromSeconds(Math.Clamp(options.Value.EscalationIntervalSeconds, 10, 3600));
            await Task.Delay(interval, stoppingToken);
        }
    }
}
