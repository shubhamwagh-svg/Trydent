using System.Threading.Channels;
using CFS.Alerts.Application.Reports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Alerts.Infrastructure.Reports;

/// <summary>
/// Background hosted worker that evaluates recurring report schedules and processes queued run-now/retry jobs.
/// </summary>
public sealed class ReportSchedulerBackgroundService : BackgroundService, IReportDispatchQueue
{
    private readonly Channel<ReportDispatchJob> _queue = Channel.CreateBounded<ReportDispatchJob>(new BoundedChannelOptions(500)
    {
        FullMode = BoundedChannelFullMode.Wait
    });

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<ReportsWorkerOptions> _options;
    private readonly ILogger<ReportSchedulerBackgroundService> _logger;
    private DateTimeOffset _lastRetentionPurgeUtc = DateTimeOffset.MinValue;

    public ReportSchedulerBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<ReportsWorkerOptions> options,
        ILogger<ReportSchedulerBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    public ValueTask EnqueueAsync(ReportDispatchJob job, CancellationToken ct = default)
        => _queue.Writer.WriteAsync(job, ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "ReportSchedulerBackgroundService started (Enabled={Enabled}, PollIntervalSeconds={PollIntervalSeconds}).",
            _options.Value.Enabled,
            Math.Clamp(_options.Value.PollIntervalSeconds, 10, 300));

        var queueTask = DrainManualQueueAsync(stoppingToken);
        var pollTask = PollDueSchedulesAsync(stoppingToken);
        await Task.WhenAll(queueTask, pollTask);
    }

    private async Task DrainManualQueueAsync(CancellationToken ct)
    {
        await foreach (var job in _queue.Reader.ReadAllAsync(ct))
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<ReportDispatchProcessor>();
                await processor.ExecuteDeliveryLogAsync(job.LogId, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process queued report job for log {LogId}.", job.LogId);
            }
        }
    }

    private async Task PollDueSchedulesAsync(CancellationToken ct)
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(_options.Value.PollIntervalSeconds, 10, 300));
        using var timer = new PeriodicTimer(interval);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_options.Value.Enabled)
                {
                    await using var scope = _scopeFactory.CreateAsyncScope();
                    var processor = scope.ServiceProvider.GetRequiredService<ReportDispatchProcessor>();
                    var now = DateTimeOffset.UtcNow;

                    var claimed = await processor.ClaimDueSchedulesAsync(now, ct);
                    if (claimed > 0)
                    {
                        _logger.LogInformation("ReportSchedulerBackgroundService claimed and dispatched {ClaimedCount} due schedule(s) at {UtcNow:O}.", claimed, now);
                    }

                    if (now - _lastRetentionPurgeUtc >= TimeSpan.FromHours(24))
                    {
                        await processor.PurgeExpiredLogsAsync(now, ct);
                        _lastRetentionPurgeUtc = now;
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Report scheduler poll loop encountered an error.");
            }

            try
            {
                await timer.WaitForNextTickAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
