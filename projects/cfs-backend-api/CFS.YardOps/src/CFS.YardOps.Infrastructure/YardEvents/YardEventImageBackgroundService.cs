using System.Threading.Channels;
using CFS.YardOps.Application.YardEvents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CFS.YardOps.Infrastructure.YardEvents;

/// <summary>
/// Processes deferred yard event image uploads and DB attachment across partitioned channels
/// so single-POST requests commit event details immediately while retries on the same EventId stay serialized.
/// </summary>
public sealed class YardEventImageBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<YardEventImageBackgroundService> logger) : BackgroundService, IYardEventImageQueue
{
    private const int PartitionCount = 8;
    private const int MaxAttempts = 3;
    private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(25);

    private readonly Channel<YardEventImageUploadWorkItem>[] _partitions = Enumerable.Range(0, PartitionCount)
        .Select(_ => Channel.CreateBounded<YardEventImageUploadWorkItem>(new BoundedChannelOptions(256)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        }))
        .ToArray();

    public ValueTask EnqueueAsync(YardEventImageUploadWorkItem item, CancellationToken ct = default)
    {
        if (item.Images.Count == 0)
        {
            return ValueTask.CompletedTask;
        }

        var partitionIndex = (int)((uint)item.EventId.GetHashCode() % PartitionCount);
        return _partitions[partitionIndex].Writer.WriteAsync(item, ct);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workers = new Task[PartitionCount];
        for (var i = 0; i < PartitionCount; i++)
        {
            var reader = _partitions[i].Reader;
            workers[i] = ProcessPartitionAsync(i, reader, stoppingToken);
        }

        return Task.WhenAll(workers);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (var partition in _partitions)
        {
            partition.Writer.TryComplete();
        }

        using var drainCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        drainCts.CancelAfter(DrainTimeout);

        try
        {
            await base.StopAsync(drainCts.Token);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Timed out waiting for deferred yard event image uploads to drain during shutdown.");
        }
    }

    private async Task ProcessPartitionAsync(
        int partitionIndex,
        ChannelReader<YardEventImageUploadWorkItem> reader,
        CancellationToken stoppingToken)
    {
        // Continue draining already-queued items until writers complete on graceful shutdown.
        while (await reader.WaitToReadAsync(CancellationToken.None))
        {
            while (reader.TryRead(out var item))
            {
                await ProcessItemWithRetryAsync(partitionIndex, item, stoppingToken);
            }
        }
    }

    private async Task ProcessItemWithRetryAsync(
        int partitionIndex,
        YardEventImageUploadWorkItem item,
        CancellationToken stoppingToken)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var attachmentService = scope.ServiceProvider.GetRequiredService<IYardEventImageAttachmentService>();
                await attachmentService.AttachImagesAsync(item, CancellationToken.None);
                return;
            }
            catch (Exception ex) when (attempt < MaxAttempts && !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    ex,
                    "Deferred image attachment attempt {Attempt}/{MaxAttempts} failed for yard event {EventId} on partition {Partition}; retrying.",
                    attempt,
                    MaxAttempts,
                    item.EventId,
                    partitionIndex);

                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Deferred image attachment failed permanently for yard event {EventId} ({ImageCount} image(s)).",
                    item.EventId,
                    item.Images.Count);
                return;
            }
        }
    }
}
