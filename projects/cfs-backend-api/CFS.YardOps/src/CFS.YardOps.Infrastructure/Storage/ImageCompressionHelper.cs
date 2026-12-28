using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace CFS.YardOps.Infrastructure.Storage;

internal readonly record struct CompressedImagePayload(
    byte[] Bytes,
    string ContentType,
    string Extension);

/// <summary>
/// Compresses and resizes oversized stacker camera images into fast WebP payloads
/// so Azure Blob uploads finish quickly and Yard Events photo viewers open fast.
/// </summary>
internal static class ImageCompressionHelper
{
    public static CompressedImagePayload CompressIfEnabled(
        byte[] inputBytes,
        string originalContentType,
        string originalExtension,
        BlobStorageOptions config)
    {
        if (!config.EnableCompression)
        {
            return new CompressedImagePayload(inputBytes, originalContentType, originalExtension);
        }

        var maxDim = config.MaxCompressionDimension > 0 ? Math.Max(320, config.MaxCompressionDimension) : 0;
        try
        {
            var info = Image.Identify(inputBytes);
            var needsResize = maxDim > 0 && (info.Width > maxDim || info.Height > maxDim);
            var isWebp = string.Equals(originalContentType, "image/webp", StringComparison.OrdinalIgnoreCase);

            if ((isWebp && !needsResize && inputBytes.Length <= Math.Max(config.MinBytesToCompress, 350 * 1024))
                || (!needsResize && inputBytes.Length <= config.MinBytesToCompress))
            {
                return new CompressedImagePayload(inputBytes, originalContentType, originalExtension);
            }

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
                return new CompressedImagePayload(inputBytes, originalContentType, originalExtension);
            }

            return new CompressedImagePayload(compressed, "image/webp", "webp");
        }
        catch (Exception)
        {
            return new CompressedImagePayload(inputBytes, originalContentType, originalExtension);
        }
    }
}
