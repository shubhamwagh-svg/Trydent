using System.Data;
using System.Text.Json;
using System.Threading.Channels;
using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.YardOps.Infrastructure.Messaging;

/// <summary>
/// Maintains a dedicated PostgreSQL LISTEN connection per pod and forwards task status
/// notifications received on any pod to the local SignalR dispatcher.
/// </summary>
public sealed class PostgresTaskNotificationListener(
    IConfiguration configuration,
    ITaskRealtimeDispatcher dispatcher,
    ILogger<PostgresTaskNotificationListener> logger) : BackgroundService
{
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(45);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var rawConnectionString = configuration.GetConnectionString("YardOps");
        if (string.IsNullOrWhiteSpace(rawConnectionString))
        {
            logger.LogInformation("ConnectionStrings:YardOps is empty; PostgreSQL LISTEN/NOTIFY listener disabled.");
            return;
        }

        var csb = new NpgsqlConnectionStringBuilder(rawConnectionString)
        {
            Pooling = false,
            KeepAlive = 30,
            MaxAutoPrepare = 0,
            Timeout = 10
        };

        var queue = Channel.CreateBounded<string>(new BoundedChannelOptions(2048)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.DropOldest
        });

        var dispatchLoop = Task.Run(() => ProcessQueueAsync(queue.Reader, stoppingToken), stoppingToken);

        var backoffSeconds = 2;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await using var conn = new NpgsqlConnection(csb.ConnectionString);
                    conn.Notification += (_, args) =>
                    {
                        if (string.Equals(args.Channel, TaskNotificationChannel.ChannelName, StringComparison.Ordinal)
                            && !string.IsNullOrWhiteSpace(args.Payload))
                        {
                            queue.Writer.TryWrite(args.Payload);
                        }
                    };

                    await conn.OpenAsync(stoppingToken);
                    await using (var listenCmd = new NpgsqlCommand($"LISTEN {TaskNotificationChannel.ChannelName};", conn))
                    {
                        await listenCmd.ExecuteNonQueryAsync(stoppingToken);
                    }

                    logger.LogInformation("PostgreSQL LISTEN active on channel '{Channel}'.", TaskNotificationChannel.ChannelName);
                    backoffSeconds = 2;

                    while (conn.State == ConnectionState.Open && !stoppingToken.IsCancellationRequested)
                    {
                        using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                        waitCts.CancelAfter(HeartbeatInterval);

                        try
                        {
                            await conn.WaitAsync(waitCts.Token);
                        }
                        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                        {
                            // Periodic idle keepalive check to detect dead TCP connections early.
                            await using var pingCmd = new NpgsqlCommand("SELECT 1;", conn);
                            pingCmd.CommandTimeout = 5;
                            await pingCmd.ExecuteNonQueryAsync(stoppingToken);
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex,
                        "PostgreSQL LISTEN connection interrupted; reconnecting in {DelaySeconds}s.",
                        backoffSeconds);

                    await Task.Delay(TimeSpan.FromSeconds(backoffSeconds), stoppingToken);
                    backoffSeconds = Math.Min(backoffSeconds * 2, 30);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
        finally
        {
            queue.Writer.TryComplete();
            try
            {
                await dispatchLoop;
            }
            catch (OperationCanceledException)
            {
                // Shutdown cancellation.
            }
        }
    }

    private async Task ProcessQueueAsync(ChannelReader<string> reader, CancellationToken stoppingToken)
    {
        await foreach (var payload in reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                var notification = JsonSerializer.Deserialize<TaskStatusNotificationDto>(
                    payload,
                    TaskNotificationChannel.JsonOptions);

                if (notification is null)
                {
                    continue;
                }

                await dispatcher.DispatchTaskStatusChangedAsync(notification, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to dispatch PostgreSQL task notification payload to SignalR clients.");
            }
        }
    }
}
