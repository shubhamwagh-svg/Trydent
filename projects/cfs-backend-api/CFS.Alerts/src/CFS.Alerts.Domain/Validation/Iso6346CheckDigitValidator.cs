namespace CFS.Alerts.Domain.Validation;

/// <summary>
/// Implements ISO 6346 container check-digit calculation to verify container numbers
/// read by OCR/cameras before raising or suppressing YARD_CONTAINER_UNVERIFIED alerts.
/// </summary>
public static class Iso6346CheckDigitValidator
{
    private static readonly int[] LetterValues =
    [
        10, // A
        12, // B (11 skipped)
        13, // C
        14, // D
        15, // E
        16, // F
        17, // G
        18, // H
        19, // I
        20, // J
        21, // K
        23, // L (22 skipped)
        24, // M
        25, // N
        26, // O
        27, // P
        28, // Q
        29, // R
        30, // S
        31, // T
        32, // U
        34, // V (33 skipped)
        35, // W
        36, // X
        37, // Y
        38  // Z
    ];

    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        return new string(raw.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    }

    public static bool IsValid(string? containerNumber)
    {
        var normalized = Normalize(containerNumber);
        if (normalized.Length != 11)
        {
            return false;
        }

        for (var i = 0; i < 4; i++)
        {
            if (normalized[i] is < 'A' or > 'Z')
            {
                return false;
            }
        }

        for (var i = 4; i < 11; i++)
        {
            if (normalized[i] is < '0' or > '9')
            {
                return false;
            }
        }

        var expectedDigit = ComputeCheckDigit(normalized[..10]);
        return (normalized[10] - '0') == expectedDigit;
    }

    public static int ComputeCheckDigit(string firstTenChars)
    {
        if (string.IsNullOrWhiteSpace(firstTenChars) || firstTenChars.Length != 10)
        {
            throw new ArgumentException("ISO 6346 requires the first 10 characters (4 letters + 6 digits).", nameof(firstTenChars));
        }

        var upper = firstTenChars.ToUpperInvariant();
        var sum = 0;

        for (var i = 0; i < 10; i++)
        {
            var c = upper[i];
            int value;
            if (i < 4)
            {
                if (c is < 'A' or > 'Z')
                {
                    throw new ArgumentException("First 4 characters must be ASCII letters A-Z.", nameof(firstTenChars));
                }
                value = LetterValues[c - 'A'];
            }
            else
            {
                if (c is < '0' or > '9')
                {
                    throw new ArgumentException("Characters 5-10 must be ASCII digits 0-9.", nameof(firstTenChars));
                }
                value = c - '0';
            }

            sum += value * (1 << i);
        }

        var remainder = sum % 11;
        return remainder == 10 ? 0 : remainder;
    }
}
