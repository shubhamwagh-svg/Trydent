using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Application.Common;
using Microsoft.Extensions.Options;

namespace CFS.YardOps.Infrastructure.Storage;

public sealed class AzureBlobImageStorage(
    BlobServiceClient client,
    IOptions<BlobStorageOptions> options) : IImageStorage
{
    public async Task<StoredImage> UploadAsync(ImageUpload r, CancellationToken ct)
    {
        var cfg = options.Value;
        var raw = r.Base64Image;
        var comma = raw.IndexOf(',');
        var contentType = "image/jpeg";

        if (raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma > 0)
        {
            var meta = raw[5..comma];
            contentType = meta.Split(';')[0];
            raw = raw[(comma + 1)..];
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(raw);
        }
        catch (FormatException)
        {
            throw new BadRequestException("Invalid base64 image.");
        }

        if (bytes.LongLength > cfg.MaxImageBytes)
        {
            throw new BadRequestException("Image exceeds configured size limit.");
        }

        var rawExt = contentType.Contains("webp", StringComparison.OrdinalIgnoreCase)
            ? "webp"
            : contentType.Contains("png", StringComparison.OrdinalIgnoreCase)
                ? "png"
                : "jpg";
        var compressed = ImageCompressionHelper.CompressIfEnabled(bytes, contentType, rawExt, cfg);
        var key = $"{cfg.Folder}/{r.ClientId:N}/{r.SiteId:N}/{Sanitize(r.VisitId)}/{r.EventId:N}/{Sanitize(r.ContainerNumber)}/{r.CapturedAt:yyyyMMddHHmmssfff}-{Sanitize(r.CameraId)}.{compressed.Extension}";

        var container = client.GetBlobContainerClient(cfg.ContainerName);
        var blob = await BlobContainerEnsureCache.UploadWithContainerCacheAsync(
            client,
            container,
            key,
            compressed.Bytes,
            compressed.ContentType,
            ct,
            cfg.BlobCacheControl);

        return new StoredImage(key, blob.Uri.ToString(), compressed.ContentType, compressed.Bytes.LongLength);
    }

    public async Task DeleteAsync(string key, CancellationToken ct)
    {
        await client
            .GetBlobContainerClient(options.Value.ContainerName)
            .GetBlobClient(key)
            .DeleteIfExistsAsync(cancellationToken: ct);
    }

    private static string Sanitize(string v)
    {
        return string.Concat(v.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));
    }
}
