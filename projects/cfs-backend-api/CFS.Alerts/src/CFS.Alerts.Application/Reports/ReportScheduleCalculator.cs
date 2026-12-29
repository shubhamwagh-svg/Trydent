using System.Globalization;

namespace CFS.Alerts.Application.Reports;

/// <summary>
/// Cross-platform IANA/Windows timezone and schedule slot computation helper.
/// </summary>
public static class ReportScheduleCalculator
{
    public const string DefaultTimezone = "Asia/Kolkata";

    public static TimeZoneInfo ResolveTimeZone(string? timezone)
    {
        var candidate = string.IsNullOrWhiteSpace(timezone) ? DefaultTimezone : timezone.Trim();
        if (TimeZoneInfo.TryFindSystemTimeZoneById(candidate, out var tz))
        {
            return tz;
        }

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(candidate, out var winId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(winId, out tz))
        {
            return tz;
        }

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(candidate, out var ianaId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(ianaId, out tz))
        {
            return tz;
        }

        throw new Common.BadRequestException($"Unsupported timezone '{timezone}'.");
    }

    public static (int Hour, int Minute) ParseTimeHhMm(string? time)
    {
        if (string.IsNullOrWhiteSpace(time) ||
            !TimeOnly.TryParseExact(time.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            throw new Common.BadRequestException("time must be in 24-hour 'HH:mm' format.");
        }

        return (parsed.Hour, parsed.Minute);
    }

    public static DateTimeOffset ComputeNextRunUtc(
        string frequency,
        string timeHhMm,
        int day,
        string? timezone,
        DateTimeOffset fromUtc)
    {
        var tz = ResolveTimeZone(timezone);
        var (hour, minute) = ParseTimeHhMm(timeHhMm);
        var localNow = TimeZoneInfo.ConvertTime(fromUtc, tz).DateTime;

        DateTime nextLocal;
        switch (frequency.Trim().ToLowerInvariant())
        {
            case "hourly":
                nextLocal = new DateTime(localNow.Year, localNow.Month, localNow.Day, localNow.Hour, minute, 0, DateTimeKind.Unspecified);
                if (nextLocal <= localNow)
                {
                    nextLocal = nextLocal.AddHours(1);
                }
                break;

            case "daily":
                nextLocal = new DateTime(localNow.Year, localNow.Month, localNow.Day, hour, minute, 0, DateTimeKind.Unspecified);
                if (nextLocal <= localNow)
                {
                    nextLocal = nextLocal.AddDays(1);
                }
                break;

            case "weekly":
                var targetDow = (DayOfWeek)Math.Clamp(day, 0, 6);
                var daysAhead = ((int)targetDow - (int)localNow.DayOfWeek + 7) % 7;
                nextLocal = new DateTime(localNow.Year, localNow.Month, localNow.Day, hour, minute, 0, DateTimeKind.Unspecified).AddDays(daysAhead);
                if (nextLocal <= localNow)
                {
                    nextLocal = nextLocal.AddDays(7);
                }
                break;

            case "monthly":
                var clampedDay = Math.Clamp(day, 1, 28);
                nextLocal = new DateTime(localNow.Year, localNow.Month, clampedDay, hour, minute, 0, DateTimeKind.Unspecified);
                if (nextLocal <= localNow)
                {
                    nextLocal = nextLocal.AddMonths(1);
                }
                break;

            default:
                throw new Common.BadRequestException($"Unsupported schedule frequency '{frequency}'.");
        }

        if (tz.IsInvalidTime(nextLocal))
        {
            nextLocal = nextLocal.AddHours(1);
        }

        var utcDateTime = TimeZoneInfo.ConvertTimeToUtc(nextLocal, tz);
        return new DateTimeOffset(utcDateTime, TimeSpan.Zero);
    }

    public static (DateTimeOffset? FromUtc, DateTimeOffset? ToUtc) ResolvePeriodBoundsUtc(
        string? period,
        DateTimeOffset? explicitFrom,
        DateTimeOffset? explicitTo,
        string? timezone,
        DateTimeOffset nowUtc)
    {
        if (explicitFrom.HasValue || explicitTo.HasValue)
        {
            return (explicitFrom?.ToUniversalTime(), explicitTo?.ToUniversalTime());
        }

        var norm = (period ?? "all").Trim().ToLowerInvariant();
        if (norm is "" or "all")
        {
            return (null, null);
        }

        var tz = ResolveTimeZone(timezone);
        var localToday = TimeZoneInfo.ConvertTime(nowUtc, tz).Date;

        var startLocal = norm switch
        {
            "today" => localToday,
            "7d" => localToday.AddDays(-6),
            "30d" => localToday.AddDays(-29),
            _ => throw new Common.BadRequestException($"Unsupported period '{period}'. Valid values: all, today, 7d, 30d.")
        };

        var fromUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(startLocal, tz), TimeSpan.Zero);
        return (fromUtc, null);
    }
}
