using System.Security.Cryptography;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Application.Common.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CFS.Gate.Infrastructure.Storage;

public sealed class AzureBlobImageStorage(
    BlobServiceClient blobServiceClient,
    IOptions<AzureBlobStorageOptions> options,
    ILogger<AzureBlobImageStorage> logger) : IImageStorage
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> InitializedContainers = new();

    private static async Task EnsureContainerExistsAsync(
        BlobContainerClient containerClient,
        string containerName,
        CancellationToken cancellationToken)
    {
        if (InitializedContainers.ContainsKey(containerName))
            return;

        await containerClient.CreateIfNotExistsAsync(
            PublicAccessType.None,
            cancellationToken: cancellationToken);

        InitializedContainers.TryAdd(containerName, true);
    }

    public async Task<StoredImageUpload> UploadAsync(
        ImageUploadRequest request,
        CancellationToken cancellationToken)
    {
        var config = options.Value;

        if (string.IsNullOrWhiteSpace(request.Base64Image))
            throw new InvalidImageException("Image data cannot be empty.");

        var rawBase64 = StripDataUrlPrefix(request.Base64Image);
        if (rawBase64.Length > config.MaxInputBytes * 4L / 3L + 64L)
            throw new PayloadTooLargeException("Image input is too large.");

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(rawBase64);
        }
        catch (FormatException ex)
        {
            throw new InvalidImageException($"Invalid base64 image: {ex.Message}");
        }

        if (bytes.Length == 0)
            throw new InvalidImageException("Image data cannot be empty.");

        if (bytes.Length > config.MaxInputBytes)
            throw new PayloadTooLargeException("Image input is too large.");

        var imageInfo = ImageHeaderParser.Parse(bytes);

        if ((long)imageInfo.Width * imageInfo.Height > config.MaxPixels)
            throw new PayloadTooLargeException("Image dimensions are too large.");

        var compressed = ImageCompressionHelper.CompressIfEnabled(bytes, imageInfo, config);
        var uploadBytes = compressed.Bytes;
        var contentType = compressed.ContentType;
        var extension = compressed.Extension;
        var sha256 = SHA256.HashData(uploadBytes);
        var key = BuildStorageKey(request, extension, config.Folder);

        var containerClient = blobServiceClient.GetBlobContainerClient(config.ContainerName);
        var blobClient = containerClient.GetBlobClient(key);

        try
        {
            await EnsureContainerExistsAsync(containerClient, config.ContainerName, cancellationToken);

            await using var stream = new MemoryStream(uploadBytes, writable: false);
            var blobHttpHeaders = new BlobHttpHeaders
            {
                ContentType = contentType,
                CacheControl = string.IsNullOrWhiteSpace(config.BlobCacheControl) ? "public, max-age=86400" : config.BlobCacheControl
            };

            await blobClient.UploadAsync(
                stream,
                new BlobUploadOptions
                {
                    HttpHeaders = blobHttpHeaders
                },
                cancellationToken);
        }
        catch (RequestFailedException ex)
        {
            logger.LogError(
                ex,
                "Azure Blob upload failed for key {StorageKey} in container {ContainerName}.",
                key,
                config.ContainerName);

            throw new StorageUnavailableException(
                $"Azure Blob upload failed: {ex.Message} (Container: {config.ContainerName}, Status: {ex.Status})",
                ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            logger.LogError(
                ex,
                "Azure Blob storage client failed for key {StorageKey} in container {ContainerName}.",
                key,
                config.ContainerName);

            throw new StorageUnavailableException(
                $"Azure Blob storage client error: {ex.Message} (Check Azure ConnectionString/credentials or network access)",
                ex);
        }

        var imageUrl = BuildImageUrl(
            blobClient,
            key,
            config.PublicBaseUrl);

        logger.LogInformation(
            "Uploaded Gate image {StorageKey} to Azure Blob container {ContainerName}.",
            key,
            config.ContainerName);

        return new StoredImageUpload(
            key,
            imageUrl,
            contentType,
            uploadBytes.Length,
            compressed.Width,
            compressed.Height,
            sha256);
    }

    public async Task DeleteAsync(
        string storageKey,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return;

        try
        {
            var containerClient = blobServiceClient.GetBlobContainerClient(options.Value.ContainerName);
            var blobClient = containerClient.GetBlobClient(storageKey);
            await blobClient.DeleteIfExistsAsync(
                DeleteSnapshotsOption.IncludeSnapshots,
                cancellationToken: cancellationToken);
        }
        catch (RequestFailedException ex)
        {
            logger.LogWarning(
                ex,
                "Failed to remove orphaned Azure Blob object {StorageKey} from container {ContainerName}.",
                storageKey,
                options.Value.ContainerName);
        }
    }

    private static string StripDataUrlPrefix(string input)
    {
        var value = input.Trim();
        if (!value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return value;

        var comma = value.IndexOf(',');
        if (comma < 0 || comma == value.Length - 1)
            throw new InvalidImageException("Invalid image data URL.");

        return value[(comma + 1)..];
    }

    public static string BuildStorageKey(
        ImageUploadRequest request,
        string extension,
        string configuredFolder)
    {
        var folder = string.IsNullOrWhiteSpace(configuredFolder)
            ? "gate-images"
            : CleanPathSegment(configuredFolder.Trim().Trim('/'));

        var clientSegment = FormatClientSegment(request.ClientId);
        var siteSegment = FormatSiteSegment(request.SiteId);
        var visitId = CleanPathSegment(request.VisitId);
        var eventType = CleanPathSegment(request.EventType.ToUpperInvariant());
        var containerNumber = CleanPathSegment(request.ContainerNumber);
        var imageType = CleanPathSegment(request.ImageType.ToUpperInvariant());
        var cameraCleaned = CleanPathSegment(request.CameraId);
        var cameraSegment = string.IsNullOrWhiteSpace(cameraCleaned) || cameraCleaned == "UNKNOWN"
            ? string.Empty
            : $"_{cameraCleaned}";

        var tagCleaned = string.IsNullOrWhiteSpace(request.SourceTag)
            ? string.Empty
            : CleanPathSegment(request.SourceTag.Trim().ToUpperInvariant());
        var tagSegment = string.IsNullOrWhiteSpace(tagCleaned) || tagCleaned == "UNKNOWN"
            ? string.Empty
            : $"_{tagCleaned}";

        var fileName = $"{visitId}_{eventType}_{containerNumber}_{imageType}{cameraSegment}{tagSegment}{extension}";

        var isStacker = eventType.Contains("STACKER", StringComparison.OrdinalIgnoreCase);

        if (isStacker)
        {
            var dateSegment = request.CapturedAt.UtcDateTime.ToString("yyyy-MM-dd");
            return $"{folder}/{clientSegment}/{siteSegment}/stacker/{dateSegment}/{visitId}/{fileName}";
        }

        return $"{folder}/{clientSegment}/{siteSegment}/gate/{visitId}/{fileName}";
    }

    private static string FormatClientSegment(Guid clientId)
    {
        var raw = clientId.ToString("D");
        return raw.StartsWith("client-", StringComparison.OrdinalIgnoreCase)
            ? raw
            : $"client-{raw}";
    }

    private static string FormatSiteSegment(Guid siteId)
    {
        var raw = siteId.ToString("D");
        return raw.StartsWith("site-", StringComparison.OrdinalIgnoreCase)
            ? raw
            : $"site-{raw}";
    }

    private static string BuildImageUrl(
        BlobClient blobClient,
        string key,
        string? publicBaseUrl)
    {
        if (!string.IsNullOrWhiteSpace(publicBaseUrl))
        {
            var escapedKey = string.Join(
                '/',
                key.Split('/', StringSplitOptions.RemoveEmptyEntries)
                    .Select(Uri.EscapeDataString));

            return $"{publicBaseUrl.TrimEnd('/')}/{escapedKey}";
        }

        return blobClient.Uri.AbsoluteUri;
    }

    private static string CleanPathSegment(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return "UNKNOWN";

        var invalidChars = Path.GetInvalidFileNameChars();
        var cleaned = new string(
            input.Where(c =>
                !invalidChars.Contains(c)
                && c != '/'
                && c != '\\')
            .ToArray());

        return cleaned.Trim();
    }
}
