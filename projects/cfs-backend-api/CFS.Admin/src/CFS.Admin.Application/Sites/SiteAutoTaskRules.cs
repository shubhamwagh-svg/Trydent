using System.Globalization;

namespace CFS.Admin.Application.Sites;

internal static class SiteAutoTaskRules
{
    public const string DefaultValue = "off";

    public static bool IsValidSetting(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        var trimmed = value.Trim();
        return string.Equals(trimmed, "on", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "off", StringComparison.OrdinalIgnoreCase);
    }

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (string.Equals(trimmed, "on", StringComparison.OrdinalIgnoreCase)) return "on";
        if (string.Equals(trimmed, "off", StringComparison.OrdinalIgnoreCase)) return "off";
        return trimmed.ToLowerInvariant();
    }

    public static bool IsValidTimestamp(string? value) =>
        string.IsNullOrWhiteSpace(value) || DateTimeOffset.TryParse(value.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _);

    public static DateTimeOffset? ParseTimestamp(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return DateTimeOffset.TryParse(value.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed
            : null;
    }
}
