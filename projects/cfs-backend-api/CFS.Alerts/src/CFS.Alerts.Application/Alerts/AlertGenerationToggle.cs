using Microsoft.Extensions.Configuration;

namespace CFS.Alerts.Application.Alerts;

/// <summary>
/// Master configuration toggles controlling whether CFS.Alerts generates and shares alerts
/// and whether evaluation skips historical events prior to service start (real-time only mode).
/// Configure via Alerts:Enabled / Alerts:RealTimeOnly in appsettings or Alerts__Enabled / Alerts__RealTimeOnly in Kubernetes.
/// </summary>
public static class AlertGenerationToggle
{
    public const string ConfigurationKey = "Alerts:Enabled";
    public const string RealTimeOnlyKey = "Alerts:RealTimeOnly";
    public const string RealTimeSinceUtcKey = "Alerts:RealTimeSinceUtc";

    public static readonly DateTimeOffset ServiceStartedAtUtc = DateTimeOffset.UtcNow;

    public static bool IsEnabled(IConfiguration? configuration) =>
        configuration?.GetValue<bool?>(ConfigurationKey) ?? true;

    public static bool IsRealTimeOnly(IConfiguration? configuration) =>
        configuration?.GetValue<bool?>(RealTimeOnlyKey) ?? false;

    public static DateTimeOffset? ResolveRealTimeCutoff(IConfiguration? configuration, DateTimeOffset now)
    {
        if (!IsRealTimeOnly(configuration))
        {
            return null;
        }

        var rawSince = configuration?[RealTimeSinceUtcKey];
        var baseline = !string.IsNullOrWhiteSpace(rawSince) && DateTimeOffset.TryParse(rawSince, out var parsed)
            ? parsed.ToUniversalTime()
            : ServiceStartedAtUtc;

        var lookbackFloor = now.AddHours(-24);
        return baseline > lookbackFloor ? baseline : lookbackFloor;
    }
}
