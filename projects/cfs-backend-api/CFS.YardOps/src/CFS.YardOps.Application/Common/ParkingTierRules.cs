namespace CFS.YardOps.Application.Common;

/// <summary>
/// Provides central rules and mappings for vertical parking tiers:
/// Level 1: "G" (Ground level base tier)
/// Level 2: "1" (1st level above ground)
/// Level 3: "2" (2nd level above ground)
/// Level 4: "3" (3rd level above ground)
/// Total 4 tiers allowed per parking spot.
/// </summary>
public static class ParkingTierRules
{
    public const int GroundLevel = 1;
    public const int MaxSupportedTier = 4;

    public const string GroundCode = "G";

    /// <summary>
    /// Formats an internal tier level (1..4) into its canonical tier code: "G", "1", "2", "3".
    /// </summary>
    public static string FormatTier(int tierLevel) => tierLevel switch
    {
        1 => GroundCode,
        2 => "1",
        3 => "2",
        4 => "3",
        _ when tierLevel > 0 => (tierLevel - 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => GroundCode
    };

    /// <summary>
    /// Parses a tier code ("G", "1", "2", "3") into its internal tier level (1..4).
    /// Supports case-insensitivity and legacy numeric fallback.
    /// </summary>
    public static int ParseTier(string? rawTierCode)
    {
        if (string.IsNullOrWhiteSpace(rawTierCode))
        {
            return GroundLevel;
        }

        var normalized = rawTierCode.Trim().ToUpperInvariant();
        if (normalized is "G" or "GROUND")
        {
            return GroundLevel; // Level 1
        }

        if (int.TryParse(normalized, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
        {
            // In the new 4-tier scheme:
            // "1" = Level 2 (1st level above ground)
            // "2" = Level 3 (2nd level above ground)
            // "3" = Level 4 (3rd level above ground)
            if (parsed is 1 or 2 or 3)
            {
                return parsed + 1;
            }

            if (parsed == 0)
            {
                return GroundLevel;
            }

            if (parsed >= 4)
            {
                return parsed;
            }
        }

        return GroundLevel;
    }

    /// <summary>
    /// Checks if a string is a valid tier code ("G", "1", "2", "3").
    /// </summary>
    public static bool IsValidTierCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var s = code.Trim().ToUpperInvariant();
        return s is "G" or "1" or "2" or "3";
    }

    /// <summary>
    /// Attempts to parse a tier code ("G", "1", "2", "3") into its internal tier level (1..4).
    /// </summary>
    public static bool TryParseTier(string? rawTierCode, out int tierLevel)
    {
        tierLevel = GroundLevel;
        if (string.IsNullOrWhiteSpace(rawTierCode)) return false;

        var normalized = rawTierCode.Trim().ToUpperInvariant();
        if (normalized is "G" or "GROUND")
        {
            tierLevel = GroundLevel; // Level 1
            return true;
        }

        if (normalized == "1")
        {
            tierLevel = 2; // Level 2
            return true;
        }

        if (normalized == "2")
        {
            tierLevel = 3; // Level 3
            return true;
        }

        if (normalized == "3")
        {
            tierLevel = 4; // Level 4
            return true;
        }

        return false;
    }

    /// <summary>
    /// Formats an internal tier level (1..4) into a human-readable display label:
    /// Level 1 -> "Ground (G)"
    /// Level 2 -> "Tier 1"
    /// Level 3 -> "Tier 2"
    /// Level 4 -> "Tier 3"
    /// </summary>
    public static string FormatTierLabel(int tierLevel) => tierLevel switch
    {
        1 => "Ground (G)",
        2 => "Tier 1",
        3 => "Tier 2",
        4 => "Tier 3",
        _ => $"Tier {FormatTier(tierLevel)}"
    };

    /// <summary>
    /// Checks if a level integer is within the supported range (1..4).
    /// </summary>
    public static bool IsValidTierLevel(int level) => level >= 1 && level <= MaxSupportedTier;
}
