using CFS.YardOps.Application.Equipment.Services;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.YardOps.Infrastructure.Equipment;

public sealed class EquipmentHealthMonitorOptions
{
    public const string Section = "EquipmentHealthMonitor";
    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 60;
}

/// <summary>
/// Periodically marks yard equipment and enabled sensors offline when their heartbeat exceeds timeout.
/// </summary>
public sealed class EquipmentHealthMonitorBackgroundService(
    IServiceScopeFactory scopes,
    IOptions<EquipmentHealthMonitorOptions> options,
    ILogger<EquipmentHealthMonitorBackgroundService> logger) : BackgroundService
{
    private const long AdvisoryLockKey = 74829104L;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("EquipmentHealthMonitorBackgroundService is disabled by configuration.");
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(15, options.Value.IntervalSeconds));
        logger.LogInformation(
            "EquipmentHealthMonitorBackgroundService started with {IntervalSeconds}s interval.",
            interval.TotalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await SweepOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Equipment health staleness sweep failed.");
            }
        }
    }

    public async Task<int> SweepOnceAsync(CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<YardOpsDbContext>();
        var sensorService = scope.ServiceProvider.GetRequiredService<IEquipmentSensorService>();

        if (db.Database.IsNpgsql())
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await using var cmd = db.Database.GetDbConnection().CreateCommand();
            cmd.Transaction = tx.GetDbTransaction();
            cmd.CommandText = "SELECT pg_try_advisory_xact_lock(@key)";
            var param = cmd.CreateParameter();
            param.ParameterName = "@key";
            param.Value = AdvisoryLockKey;
            cmd.Parameters.Add(param);

            var lockResult = await cmd.ExecuteScalarAsync(ct);
            if (lockResult is not bool acquired || !acquired)
            {
                await tx.RollbackAsync(ct);
                return 0;
            }

            var updated = await sensorService.MarkStaleEquipmentOfflineAsync(ct);
            await tx.CommitAsync(ct);
            return updated;
        }

        return await sensorService.MarkStaleEquipmentOfflineAsync(ct);
    }
}
