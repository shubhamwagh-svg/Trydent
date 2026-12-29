using CFS.YardOps.Application.Common;
using CFS.YardOps.Infrastructure.Storage;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace CFS.YardOps.Test;

public sealed class ImageCompressionAndCacheTests
{
    [Fact]
    public void CompressIfEnabled_WithOversizedPng_ResizesAndConvertsToWebp()
    {
        var raw = CreatePng(1920, 1080);
        var options = new BlobStorageOptions
        {
            EnableCompression = true,
            MaxCompressionDimension = 1600,
            WebpQuality = 78,
            MinBytesToCompress = 1024
        };

        var result = ImageCompressionHelper.CompressIfEnabled(raw, "image/png", "png", options);

        Assert.Equal("image/webp", result.ContentType);
        Assert.Equal("webp", result.Extension);
        using var outInfo = Image.Load(result.Bytes);
        Assert.True(outInfo.Width <= 1600);
        Assert.True(outInfo.Height <= 1600);
        Assert.True(result.Bytes.Length < raw.Length);
    }

    [Fact]
    public void CompressIfEnabled_DefaultOptions_PreservesFullResolutionForZoomClarity()
    {
        var raw = CreatePng(2560, 1440);
        var options = new BlobStorageOptions();

        var result = ImageCompressionHelper.CompressIfEnabled(raw, "image/png", "png", options);

        // Default is EnableCompression=false: exact original bytes and dimensions are preserved.
        Assert.Same(raw, result.Bytes);
        Assert.Equal("image/png", result.ContentType);
        Assert.Equal("png", result.Extension);
    }

    [Fact]
    public void CompressIfEnabled_WhenDisabled_PreservesOriginalBytes()
    {
        var raw = CreatePng(320, 240);
        var options = new BlobStorageOptions { EnableCompression = false };

        var result = ImageCompressionHelper.CompressIfEnabled(raw, "image/png", "png", options);

        Assert.Same(raw, result.Bytes);
        Assert.Equal("image/png", result.ContentType);
        Assert.Equal("png", result.Extension);
    }

    [Fact]
    public void YardOpsSiteReadCache_SetGetAndInvalidateSite_RespectsTenantIsolation()
    {
        var clientId = Guid.NewGuid();
        var siteA = Guid.NewGuid();
        var siteB = Guid.NewGuid();

        YardOpsSiteReadCache.Set(clientId, siteA, "summary", "_", "site-a-summary", TimeSpan.FromMinutes(1));
        YardOpsSiteReadCache.Set(clientId, siteB, "summary", "_", "site-b-summary", TimeSpan.FromMinutes(1));

        YardOpsSiteReadCache.InvalidateSite(clientId, siteA);

        Assert.False(YardOpsSiteReadCache.TryGet<string>(clientId, siteA, "summary", "_", out _));
        Assert.True(YardOpsSiteReadCache.TryGet<string>(clientId, siteB, "summary", "_", out var siteBValue));
        Assert.Equal("site-b-summary", siteBValue);
    }

    private static byte[] CreatePng(int width, int height)
    {
        using var img = new Image<Rgba32>(width, height);
        uint state = 0x12345678u;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                state = unchecked(state * 1664525u + 1013904223u);
                var noise = (byte)((state >> 24) & 31);
                var r = (byte)(((int)(Math.Sin(x * 0.03) * 80 + 120) + noise) & 255);
                var g = (byte)(((int)(Math.Cos(y * 0.025) * 80 + 120) + noise) & 255);
                var b = (byte)(((x / 4 + y / 4 + noise) * 3) & 255);
                img[x, y] = new Rgba32(r, g, b);
            }
        }

        using var ms = new MemoryStream();
        img.SaveAsPng(ms);
        return ms.ToArray();
    }
}
