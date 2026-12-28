using System.Collections.Concurrent;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace CFS.YardOps.Infrastructure.Storage;

/// <summary>
/// Caches container-existence checks across concurrent and sequential image uploads
/// so multi-image yard event requests avoid redundant CreateIfNotExists calls.
/// </summary>
internal static class BlobContainerEnsureCache
{
    private static readonly ConcurrentDictionary<string, byte> EnsuredContainers = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> ContainerLocks = new(StringComparer.OrdinalIgnoreCase);

    public static async Task<BlobClient> UploadWithContainerCacheAsync(
        BlobServiceClient serviceClient,
        BlobContainerClient container,
        string key,
        byte[] bytes,
        string contentType,
        CancellationToken ct,
        string? cacheControl = null)
    {
        var cacheKey = $"{serviceClient.Uri.AbsoluteUri}|{container.Name}";
        await EnsureContainerAsync(container, cacheKey, ct);

        var blob = container.GetBlobClient(key);
        var uploadOptions = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders
            {
                ContentType = contentType,
                CacheControl = string.IsNullOrWhiteSpace(cacheControl) ? "public, max-age=31536000, immutable" : cacheControl
            }
        };

        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            await blob.UploadAsync(ms, uploadOptions, ct);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            // Container was deleted out-of-band after being cached; invalidate, recreate, and retry once.
            EnsuredContainers.TryRemove(cacheKey, out _);
            await EnsureContainerAsync(container, cacheKey, ct);

            using var retryMs = new MemoryStream(bytes, writable: false);
            await blob.UploadAsync(retryMs, uploadOptions, ct);
        }

        return blob;
    }

    private static async Task EnsureContainerAsync(BlobContainerClient container, string cacheKey, CancellationToken ct)
    {
        if (EnsuredContainers.ContainsKey(cacheKey))
            return;

        var gate = ContainerLocks.GetOrAdd(cacheKey, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (EnsuredContainers.ContainsKey(cacheKey))
                return;

            await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);
            EnsuredContainers.TryAdd(cacheKey, 1);
        }
        finally
        {
            gate.Release();
        }
    }
}
