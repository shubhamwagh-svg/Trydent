using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace CFS.Gate.Infrastructure.Storage;

internal readonly record struct CompressedImageResult(
    byte[] Bytes,
    string ContentType,
    string Extension,
    int Width,
    int Height);

/// <summary>
/// Compresses and downscales oversized camera images into compact WebP payloads
/// so Azure Blob uploads finish quickly and UI image viewers load much faster.
/// </summary>
internal static class ImageCompressionHelper
{
    public static CompressedImageResult CompressIfEnabled(
        byte[] inputBytes,
        ImageMetadata parsedMetadata,
        AzureBlobStorageOptions config)
    {
        if (!config.EnableCompression)
        {
            return new CompressedImageResult(
                inputBytes,
                parsedMetadata.ContentType,
                parsedMetadata.Extension,
                parsedMetadata.Width,
                parsedMetadata.Height);
        }

        var maxDim = config.MaxCompressionDimension > 0 ? Math.Max(320, config.MaxCompressionDimension) : 0;
        var needsResize = maxDim > 0 && (parsedMetadata.Width > maxDim || parsedMetadata.Height > maxDim);
        var isAlreadyCompactWebp = string.Equals(parsedMetadata.ContentType, "image/webp", StringComparison.OrdinalIgnoreCase)
            && !needsResize
            && inputBytes.Length <= Math.Max(config.MinBytesToCompress, 350 * 1024);

        if (isAlreadyCompactWebp || (!needsResize && inputBytes.Length <= config.MinBytesToCompress))
        {
            return new CompressedImageResult(
                inputBytes,
                parsedMetadata.ContentType,
                parsedMetadata.Extension,
                parsedMetadata.Width,
                parsedMetadata.Height);
        }

        try
        {
            using var image = Image.Load(inputBytes);
            image.Mutate(ctx =>
            {
                ctx.AutoOrient();
                if (needsResize)
                {
                    ctx.Resize(new ResizeOptions
                    {
                        Mode = ResizeMode.Max,
                        Size = new Size(maxDim, maxDim),
                        Sampler = KnownResamplers.Bicubic
                    });
                }
            });

            // Strip camera EXIF/XMP/IPTC metadata to save bytes and avoid leaking device tags.
            image.Metadata.ExifProfile = null;
            image.Metadata.XmpProfile = null;
            image.Metadata.IptcProfile = null;

            using var outMs = new MemoryStream(Math.Min(inputBytes.Length, 256 * 1024));
            var quality = Math.Clamp(config.WebpQuality, 40, 95);
            image.SaveAsWebp(outMs, new WebpEncoder
            {
                FileFormat = WebpFileFormatType.Lossy,
                Quality = quality,
                Method = WebpEncodingMethod.Level4,
                NearLossless = false
            });

            var compressed = outMs.ToArray();
            if (!needsResize && compressed.Length >= inputBytes.Length)
            {
                return new CompressedImageResult(
                    inputBytes,
                    parsedMetadata.ContentType,
                    parsedMetadata.Extension,
                    parsedMetadata.Width,
                    parsedMetadata.Height);
            }

            return new CompressedImageResult(
                compressed,
                "image/webp",
                ".webp",
                image.Width,
                image.Height);
        }
        catch (Exception)
        {
            // Keep validated header bytes intact when callers supply minimal/non-raster payloads or encoding fails.
            return new CompressedImageResult(
                inputBytes,
                parsedMetadata.ContentType,
                parsedMetadata.Extension,
                parsedMetadata.Width,
                parsedMetadata.Height);
        }
    }
}
