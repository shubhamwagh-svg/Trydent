namespace CFS.Integration.Application.Webhooks;

public static class WebhookRetryPolicy
{
    private static readonly TimeSpan[] Delays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(6),
        TimeSpan.FromHours(24)
    ];

    public static bool IsSuccess(int statusCode) => statusCode is 200 or 202 or 204;
    public static bool IsRetryable(int statusCode) => statusCode is 408 or 429 || statusCode >= 500;
    public static bool IsPermanentFailure(int statusCode) => statusCode is 400 or 401 or 403 or 404 || (statusCode >= 400 && statusCode < 500 && !IsRetryable(statusCode));

    public static TimeSpan? GetNextDelay(int completedAttemptCount)
    {
        var index = Math.Max(0, completedAttemptCount);
        return index < Delays.Length ? Delays[index] : null;
    }
}
