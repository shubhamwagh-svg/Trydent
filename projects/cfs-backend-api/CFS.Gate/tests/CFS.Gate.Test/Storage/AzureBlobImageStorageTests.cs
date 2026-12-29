using CFS.Gate.Application.Abstractions.Images;
using CFS.Gate.Infrastructure.Repositories;
using CFS.Gate.Infrastructure.Storage;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace CFS.Gate.Test.Storage;

public sealed class AzureBlobImageStorageTests
{
    [Fact]
    public void BuildStorageKey_ForGateEvent_FormatsExpectedHierarchyAndFileName()
    {
        var clientId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var siteId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var capturedAt = new DateTimeOffset(2026, 9, 23, 11, 40, 11, 844, TimeSpan.Zero);

        var request = new ImageUploadRequest(
            Base64Image: "dGVzdA==",
            ClientId: clientId,
            SiteId: siteId,
            VisitId: "VISIT-001",
            GateEventId: Guid.NewGuid(),
            GateEventContainerId: Guid.NewGuid(),
            ContainerNumber: "MSCU1234567",
            EventType: "GATE_IN",
            ImageType: "FRONT",
            CameraId: "CAM-01",
            CapturedAt: capturedAt);

        var key = AzureBlobImageStorage.BuildStorageKey(request, ".jpg", "gate-images");

        Assert.Equal(
            "gate-images/client-11111111-2222-3333-4444-555555555555/site-aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/gate/VISIT-001/VISIT-001_GATE_IN_MSCU1234567_FRONT_CAM-01.jpg",
            key);
    }

    [Fact]
    public void BuildStorageKey_ForStackerEvent_IncludesDateHierarchy()
    {
        var clientId = Guid.Parse("22222222-3333-4444-5555-666666666666");
        var siteId = Guid.Parse("bbbbbbbb-cccc-dddd-eeee-ffffffffffff");
        var capturedAt = new DateTimeOffset(2026, 9, 23, 14, 30, 0, TimeSpan.Zero);

        var request = new ImageUploadRequest(
            Base64Image: "dGVzdA==",
            ClientId: clientId,
            SiteId: siteId,
            VisitId: "VISIT-002",
            GateEventId: Guid.NewGuid(),
            GateEventContainerId: Guid.NewGuid(),
            ContainerNumber: "TEMU9876543",
            EventType: "STACKER_MOVE",
            ImageType: "CAMERA_01",
            CameraId: "STACK-01",
            CapturedAt: capturedAt);

        var key = AzureBlobImageStorage.BuildStorageKey(request, ".jpg", "gate-images");

        Assert.Equal(
            "gate-images/client-22222222-3333-4444-5555-666666666666/site-bbbbbbbb-cccc-dddd-eeee-ffffffffffff/stacker/2026-09-23/VISIT-002/VISIT-002_STACKER_MOVE_TEMU9876543_CAMERA_01_STACK-01.jpg",
            key);
    }

    [Fact]
    public void BuildStorageKey_WithDifferentCameras_ProducesDistinctKeys()
    {
        var clientId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var siteId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var capturedAt = new DateTimeOffset(2026, 9, 23, 11, 40, 11, 844, TimeSpan.Zero);

        var request1 = new ImageUploadRequest(
            Base64Image: "dGVzdA==",
            ClientId: clientId,
            SiteId: siteId,
            VisitId: "VISIT-001",
            GateEventId: Guid.NewGuid(),
            GateEventContainerId: Guid.NewGuid(),
            ContainerNumber: "MSCU1234567",
            EventType: "GATE_IN",
            ImageType: "FRONT",
            CameraId: "gate-out-cam-1",
            CapturedAt: capturedAt);

        var request2 = request1 with { CameraId = "gate-out-cam-3" };

        var key1 = AzureBlobImageStorage.BuildStorageKey(request1, ".jpg", "gate-images");
        var key2 = AzureBlobImageStorage.BuildStorageKey(request2, ".jpg", "gate-images");

        Assert.NotEqual(key1, key2);
        Assert.EndsWith("_FRONT_gate-out-cam-1.jpg", key1);
        Assert.EndsWith("_FRONT_gate-out-cam-3.jpg", key2);
    }

    [Fact]
    public void BuildStorageKey_WithEmptyCameraId_OmitsCameraSegment()
    {
        var clientId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var siteId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var capturedAt = new DateTimeOffset(2026, 9, 23, 11, 40, 11, 844, TimeSpan.Zero);

        var request = new ImageUploadRequest(
            Base64Image: "dGVzdA==",
            ClientId: clientId,
            SiteId: siteId,
            VisitId: "VISIT-001",
            GateEventId: Guid.NewGuid(),
            GateEventContainerId: Guid.NewGuid(),
            ContainerNumber: "MSCU1234567",
            EventType: "GATE_IN",
            ImageType: "FRONT",
            CameraId: "",
            CapturedAt: capturedAt);

        var key = AzureBlobImageStorage.BuildStorageKey(request, ".jpg", "gate-images");

        Assert.Equal(
            "gate-images/client-11111111-2222-3333-4444-555555555555/site-aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/gate/VISIT-001/VISIT-001_GATE_IN_MSCU1234567_FRONT.jpg",
            key);
    }

    [Fact]
    public void BuildStorageKey_WithPutSourceTag_AppendsPutSuffixToFileName()
    {
        var clientId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var siteId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var capturedAt = new DateTimeOffset(2026, 9, 23, 11, 40, 11, 844, TimeSpan.Zero);

        var request = new ImageUploadRequest(
            Base64Image: "dGVzdA==",
            ClientId: clientId,
            SiteId: siteId,
            VisitId: "VISIT-001",
            GateEventId: Guid.NewGuid(),
            GateEventContainerId: Guid.NewGuid(),
            ContainerNumber: "MSCU1234567",
            EventType: "GATE_IN",
            ImageType: "FRONT",
            CameraId: "CAM-01",
            CapturedAt: capturedAt,
            SourceTag: "PUT");

        var key = AzureBlobImageStorage.BuildStorageKey(request, ".jpg", "gate-images");

        Assert.Equal(
            "gate-images/client-11111111-2222-3333-4444-555555555555/site-aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/gate/VISIT-001/VISIT-001_GATE_IN_MSCU1234567_FRONT_CAM-01_PUT.jpg",
            key);
    }

    [Fact]
    public void BuildStorageKey_WithPutSourceTagAndEmptyCamera_AppendsPutSuffixDirectly()
    {
        var clientId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var siteId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var capturedAt = new DateTimeOffset(2026, 9, 23, 11, 40, 11, 844, TimeSpan.Zero);

        var request = new ImageUploadRequest(
            Base64Image: "dGVzdA==",
            ClientId: clientId,
            SiteId: siteId,
            VisitId: "VISIT-001",
            GateEventId: Guid.NewGuid(),
            GateEventContainerId: Guid.NewGuid(),
            ContainerNumber: "MSCU1234567",
            EventType: "GATE_IN",
            ImageType: "FRONT",
            CameraId: "",
            CapturedAt: capturedAt,
            SourceTag: "PUT");

        var key = AzureBlobImageStorage.BuildStorageKey(request, ".jpg", "gate-images");

        Assert.Equal(
            "gate-images/client-11111111-2222-3333-4444-555555555555/site-aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/gate/VISIT-001/VISIT-001_GATE_IN_MSCU1234567_FRONT_PUT.jpg",
            key);
    }

    [Fact]
    public void BuildStorageKey_WithWhitespaceSourceTag_OmitsTagSegment()
    {
        var clientId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var siteId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var capturedAt = new DateTimeOffset(2026, 9, 23, 11, 40, 11, 844, TimeSpan.Zero);

        var request = new ImageUploadRequest(
            Base64Image: "dGVzdA==",
            ClientId: clientId,
            SiteId: siteId,
            VisitId: "VISIT-001",
            GateEventId: Guid.NewGuid(),
            GateEventContainerId: Guid.NewGuid(),
            ContainerNumber: "MSCU1234567",
            EventType: "GATE_IN",
            ImageType: "FRONT",
            CameraId: "CAM-01",
            CapturedAt: capturedAt,
            SourceTag: "   ");

        var key = AzureBlobImageStorage.BuildStorageKey(request, ".jpg", "gate-images");

        Assert.Equal(
            "gate-images/client-11111111-2222-3333-4444-555555555555/site-aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/gate/VISIT-001/VISIT-001_GATE_IN_MSCU1234567_FRONT_CAM-01.jpg",
            key);
    }

    [Fact]
    public void CompressIfEnabled_WithOversizedPng_ResizesAndConvertsToCompactWebp()
    {
        var inputBytes = CreateTestPng(2000, 1200);
        var meta = ImageHeaderParser.Parse(inputBytes);
        var options = new AzureBlobStorageOptions
        {
            EnableCompression = true,
            MaxCompressionDimension = 1600,
            WebpQuality = 78,
            MinBytesToCompress = 1024
        };

        var result = ImageCompressionHelper.CompressIfEnabled(inputBytes, meta, options);

        Assert.Equal("image/webp", result.ContentType);
        Assert.Equal(".webp", result.Extension);
        Assert.True(result.Width <= 1600);
        Assert.True(result.Height <= 1600);
        Assert.True(result.Bytes.Length < inputBytes.Length);
    }

    [Fact]
    public void CompressIfEnabled_DefaultOptions_PreservesFullResolutionForZoomClarity()
    {
        var inputBytes = CreateTestPng(2560, 1440);
        var meta = ImageHeaderParser.Parse(inputBytes);
        var options = new AzureBlobStorageOptions();

        var result = ImageCompressionHelper.CompressIfEnabled(inputBytes, meta, options);

        // Default is EnableCompression=false: exact original bytes and dimensions are preserved.
        Assert.Same(inputBytes, result.Bytes);
        Assert.Equal("image/png", result.ContentType);
        Assert.Equal(".png", result.Extension);
        Assert.Equal(2560, result.Width);
        Assert.Equal(1440, result.Height);
    }

    [Fact]
    public void CompressIfEnabled_WhenDisabled_PreservesOriginalPayload()
    {
        var inputBytes = CreateTestPng(640, 480);
        var meta = ImageHeaderParser.Parse(inputBytes);
        var options = new AzureBlobStorageOptions { EnableCompression = false };

        var result = ImageCompressionHelper.CompressIfEnabled(inputBytes, meta, options);

        Assert.Same(inputBytes, result.Bytes);
        Assert.Equal("image/png", result.ContentType);
        Assert.Equal(".png", result.Extension);
    }

    [Fact]
    public void GateSiteSummaryCache_InvalidateSite_ClearsOnlyTargetSiteEntries()
    {
        var clientA = Guid.NewGuid();
        var site1 = Guid.NewGuid();
        var site2 = Guid.NewGuid();

        GateSiteSummaryCache.Set(clientA, site1, "yardSummary", "now", "v1", TimeSpan.FromMinutes(1));
        GateSiteSummaryCache.Set(clientA, site2, "yardSummary", "now", "v2", TimeSpan.FromMinutes(1));

        GateSiteSummaryCache.InvalidateSite(clientA, site1);

        Assert.False(GateSiteSummaryCache.TryGet<string>(clientA, site1, "yardSummary", "now", out _));
        Assert.True(GateSiteSummaryCache.TryGet<string>(clientA, site2, "yardSummary", "now", out var kept));
        Assert.Equal("v2", kept);
    }

    private static byte[] CreateTestPng(int width, int height)
    {
        using var img = new Image<Rgba32>(width, height);
        uint state = 0x87654321u;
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
