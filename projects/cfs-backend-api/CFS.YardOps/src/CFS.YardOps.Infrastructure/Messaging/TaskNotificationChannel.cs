using System.Text.Json;

namespace CFS.YardOps.Infrastructure.Messaging;

internal static class TaskNotificationChannel
{
    public const string ChannelName = "task_status_changed";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
}
