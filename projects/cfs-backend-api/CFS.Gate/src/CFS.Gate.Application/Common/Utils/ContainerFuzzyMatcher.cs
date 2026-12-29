namespace CFS.Gate.Application.Common.Utils;

/// <summary>
/// High-performance string distance and similarity algorithms tailored for ISO 6346 container numbers.
/// Implements Damerau-Levenshtein distance (substitution, insertion, deletion, and adjacent transposition).
/// </summary>
public static class ContainerFuzzyMatcher
{
    public static int ComputeDistance(string? source, string? target)
    {
        if (string.IsNullOrEmpty(source)) return target?.Length ?? 0;
        if (string.IsNullOrEmpty(target)) return source.Length;

        var sLen = source.Length;
        var tLen = target.Length;
        var d = new int[sLen + 1, tLen + 1];

        for (var i = 0; i <= sLen; i++) d[i, 0] = i;
        for (var j = 0; j <= tLen; j++) d[0, j] = j;

        for (var i = 1; i <= sLen; i++)
        {
            for (var j = 1; j <= tLen; j++)
            {
                var cost = char.ToUpperInvariant(source[i - 1]) == char.ToUpperInvariant(target[j - 1]) ? 0 : 1;
                d[i, j] = Math.Min(
                    Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                    d[i - 1, j - 1] + cost);

                // Damerau adjacent transposition
                if (i > 1 && j > 1 &&
                    char.ToUpperInvariant(source[i - 1]) == char.ToUpperInvariant(target[j - 2]) &&
                    char.ToUpperInvariant(source[i - 2]) == char.ToUpperInvariant(target[j - 1]))
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + cost);
                }
            }
        }

        return d[sLen, tLen];
    }

    public static decimal ComputeSimilarity(string source, string target, int distance)
    {
        var maxLen = Math.Max(source.Length, target.Length);
        if (maxLen == 0) return 100m;
        var ratio = (1.0m - (decimal)distance / maxLen) * 100m;
        return Math.Round(Math.Max(0m, ratio), 2);
    }
}
