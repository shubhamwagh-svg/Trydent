namespace CFS.YardOps.Application.Common;

public static class ParkingLocationName
{
    public static string CreateBase(string bay, int physicalStackNumber, string rowCode)
        => $"{NormalizeCode(bay)}-{physicalStackNumber}-{NormalizeCode(rowCode)}";

    public static string Create(string bay, int logicalStackNumber, string rowCode, int tier)
        => $"{NormalizeCode(bay)}-{logicalStackNumber}-{NormalizeCode(rowCode)}-{ParkingTierRules.FormatTier(tier)}";

    public static bool TryParse(string? location, out string bay, out int stack, out string row, out int tier)
    {
        bay = string.Empty;
        stack = 0;
        row = string.Empty;
        tier = ParkingTierRules.GroundLevel;

        if (string.IsNullOrWhiteSpace(location))
        {
            return false;
        }

        var parts = location.Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
        {
            return false;
        }

        bay = parts[0].Trim().ToUpperInvariant();
        if (!int.TryParse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out stack))
        {
            return false;
        }
        row = parts[2].Trim().ToUpperInvariant();

        if (parts.Length >= 4)
        {
            tier = ParkingTierRules.ParseTier(parts[3]);
        }
        else
        {
            tier = ParkingTierRules.GroundLevel;
        }

        return true;
    }

    public static string NormalizeCode(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new BadRequestException("Bay and row values are required.");
        }

        var normalized = value.Trim().ToUpperInvariant();
        if (normalized.Contains('-'))
        {
            throw new BadRequestException("Bay and row values cannot contain '-'.");
        }

        return normalized;
    }
}
