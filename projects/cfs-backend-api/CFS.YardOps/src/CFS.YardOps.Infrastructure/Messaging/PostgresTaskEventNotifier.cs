using System.Text;
using System.Text.Json;
using CFS.YardOps.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CFS.YardOps.Infrastructure.Messaging;

public sealed class PostgresTaskEventNotifier : ITaskEventNotifier, IAsyncDisposable, IDisposable
{
    private const int MaxNotifyBytes = 7500;
    private readonly NpgsqlDataSource? _dataSource;
    private readonly ITaskRealtimeDispatcher _fallbackDispatcher;
    private readonly ILogger<PostgresTaskEventNotifier> _logger;

    public PostgresTaskEventNotifier(
        IConfiguration configuration,
        ITaskRealtimeDispatcher fallbackDispatcher,
        ILogger<PostgresTaskEventNotifier> logger)
    {
        _fallbackDispatcher = fallbackDispatcher;
        _logger = logger;

        var rawConnectionString = configuration.GetConnectionString("YardOps");
        if (!string.IsNullOrWhiteSpace(rawConnectionString))
        {
            var csb = new NpgsqlConnectionStringBuilder(rawConnectionString)
            {
                Timeout = 3,
                CommandTimeout = 3
            };
            _dataSource = NpgsqlDataSource.Create(csb.ConnectionString);
        }
    }

    public async Task NotifyTaskStatusChangedAsync(TaskStatusNotificationDto notification, CancellationToken ct = default)
    {
        if (_dataSource is null)
        {
            await _fallbackDispatcher.DispatchTaskStatusChangedAsync(notification, ct);
            return;
        }

        var payload = SerializeBounded(notification);

        try
        {
            await using var conn = await _dataSource.OpenConnectionAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT pg_notify(@channel, @payload)";
            cmd.CommandTimeout = 3;
            cmd.Parameters.AddWithValue("channel", TaskNotificationChannel.ChannelName);
            cmd.Parameters.AddWithValue("payload", payload);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "PostgreSQL pg_notify failed for Task {TaskId} ({Status}); falling back to local SignalR dispatch.",
                notification.TaskId, notification.Status);

            await _fallbackDispatcher.DispatchTaskStatusChangedAsync(notification, ct);
        }
    }

    private static string SerializeBounded(TaskStatusNotificationDto notification)
    {
        var json = JsonSerializer.Serialize(notification, TaskNotificationChannel.JsonOptions);
        if (Encoding.UTF8.GetByteCount(json) <= MaxNotifyBytes)
        {
            return json;
        }

        // Preserve payload within PostgreSQL's 8000-byte NOTIFY limit if a large cascade unlocked many tasks.
        var trimmed = notification with { UnlockedTaskIds = null };
        return JsonSerializer.Serialize(trimmed, TaskNotificationChannel.JsonOptions);
    }

    public ValueTask DisposeAsync()
    {
        return _dataSource is not null ? _dataSource.DisposeAsync() : ValueTask.CompletedTask;
    }

    public void Dispose()
    {
        _dataSource?.Dispose();
    }
}
