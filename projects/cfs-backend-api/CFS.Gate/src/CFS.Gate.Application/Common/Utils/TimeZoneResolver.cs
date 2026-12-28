using System.Globalization;
using CFS.Gate.Application.Common.Exceptions;

namespace CFS.Gate.Application.Common.Utils;

public static class TimeZoneResolver
{
    public const string DefaultTimeZoneId = "Asia/Kolkata";

    private static readonly TimeZoneInfo IstFallback = TimeZoneInfo.CreateCustomTimeZone(
        "Asia/Kolkata",
        TimeSpan.FromMinutes(330),
        "India Standard Time",
        "India Standard Time");

    public static TimeZoneInfo Resolve(string? tz)
    {
        var requested = string.IsNullOrWhiteSpace(tz) ? DefaultTimeZoneId : tz.Trim();

        if (TimeZoneInfo.TryFindSystemTimeZoneById(requested, out var resolved))
        {
            return resolved;
        }

        if (requested.Equals("Asia/Kolkata", StringComparison.OrdinalIgnoreCase)
            || requested.Equals("Asia/Calcutta", StringComparison.OrdinalIgnoreCase)
            || requested.Equals("IST", StringComparison.OrdinalIgnoreCase))
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById("India Standard Time", out var ist))
            {
                return ist;
            }

            return IstFallback;
        }

        if (requested.Equals("UTC", StringComparison.OrdinalIgnoreCase)
            || requested.Equals("Etc/UTC", StringComparison.OrdinalIgnoreCase)
            || requested.Equals("Z", StringComparison.OrdinalIgnoreCase))
        {
            return TimeZoneInfo.Utc;
        }

        throw new BadRequestException($"Invalid time zone '{requested}'.");
    }

    public static DateTimeOffset ToOffsetTime(DateTime localUnspecified, TimeZoneInfo tzInfo)
    {
        var unspecified = DateTime.SpecifyKind(localUnspecified, DateTimeKind.Unspecified);
        if (tzInfo.IsInvalidTime(unspecified))
        {
            unspecified = unspecified.AddHours(1);
        }

        var offset = tzInfo.GetUtcOffset(unspecified);
        return new DateTimeOffset(unspecified, offset);
    }

    public static string FormatIsoWithOffset(DateTimeOffset value, TimeZoneInfo tzInfo)
    {
        var converted = TimeZoneInfo.ConvertTime(value, tzInfo);
        return converted.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
    }
}
