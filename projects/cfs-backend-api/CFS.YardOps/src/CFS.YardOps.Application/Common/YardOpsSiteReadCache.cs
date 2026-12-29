using System.Collections.Concurrent;

namespace CFS.YardOps.Application.Common;

/// <summary>
/// Short-lived per-(clientId, siteId) read cache for expensive YardOps summary, map-slot, and recent live-drop queries.
/// Any mutation (yard event, task update/completion/cancel, placement update, spot import) invalidates the site immediately.
/// </summary>
public static class YardOpsSiteReadCache
{
    private readonly record struct CacheEntry(DateTimeOffset ExpiresAt, object Value);

    private static readonly ConcurrentDictionary<string, CacheEntry> Entries = new(StringComparer.Ordinal);

    public static bool TryGet<T>(Guid clientId, Guid siteId, string category, string subKey, out T? value)
    {
        if (clientId == Guid.Empty || siteId == Guid.Empty)
        {
            value = default;
            return false;
        }

        var key = BuildKey(clientId, siteId, category, subKey);
        if (Entries.TryGetValue(key, out var entry))
        {
            if (entry.ExpiresAt > DateTimeOffset.UtcNow && entry.Value is T typed)
            {
                value = typed;
                return true;
            }

            Entries.TryRemove(key, out _);
        }

        value = default;
        return false;
    }

    public static void Set<T>(Guid clientId, Guid siteId, string category, string subKey, T value, TimeSpan ttl)
    {
        if (value is null || ttl <= TimeSpan.Zero || clientId == Guid.Empty || siteId == Guid.Empty)
        {
            return;
        }

        if (Entries.Count > 2000)
        {
            PruneExpired();
        }

        var key = BuildKey(clientId, siteId, category, subKey);
        Entries[key] = new CacheEntry(DateTimeOffset.UtcNow.Add(ttl), value);
    }

    public static void InvalidateSite(Guid clientId, Guid siteId)
    {
        if (clientId == Guid.Empty || siteId == Guid.Empty)
        {
            return;
        }

        var prefix = $"{clientId:N}|{siteId:N}|";
        foreach (var key in Entries.Keys)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal))
            {
                Entries.TryRemove(key, out _);
            }
        }
    }

    private static string BuildKey(Guid clientId, Guid siteId, string category, string subKey) =>
        $"{clientId:N}|{siteId:N}|{category}|{subKey}";

    private static void PruneExpired()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var kvp in Entries)
        {
            if (kvp.Value.ExpiresAt <= now)
            {
                Entries.TryRemove(kvp.Key, out _);
            }
        }
    }
}
