using System.Buffers.Binary;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Infrastructure.Storage;
using Xunit;

namespace CFS.Gate.Test.Storage;

public sealed class ImageHeaderParserTests
{
    [Fact]
    public void Parse_ValidPng_ReturnsExpectedMetadata()
    {
        var pngBytes = CreateMinimalPng(1920, 1080);

        var meta = ImageHeaderParser.Parse(pngBytes);

        Assert.Equal("image/png", meta.ContentType);
        Assert.Equal(".png", meta.Extension);
        Assert.Equal(1920, meta.Width);
        Assert.Equal(1080, meta.Height);
    }

    [Theory]
    [InlineData(0xC0)] // SOF0 Baseline
    [InlineData(0xC2)] // SOF2 Progressive
    public void Parse_ValidJpeg_ReturnsExpectedMetadata(byte sofMarker)
    {
        var jpegBytes = CreateMinimalJpeg(1280, 720, sofMarker);

        var meta = ImageHeaderParser.Parse(jpegBytes);

        Assert.Equal("image/jpeg", meta.ContentType);
        Assert.Equal(".jpg", meta.Extension);
        Assert.Equal(1280, meta.Width);
        Assert.Equal(720, meta.Height);
    }

    [Fact]
    public void Parse_ValidWebpLossy_ReturnsExpectedMetadata()
    {
        var webpBytes = CreateMinimalWebpLossy(800, 600);

        var meta = ImageHeaderParser.Parse(webpBytes);

        Assert.Equal("image/webp", meta.ContentType);
        Assert.Equal(".webp", meta.Extension);
        Assert.Equal(800, meta.Width);
        Assert.Equal(600, meta.Height);
    }

    [Fact]
    public void Parse_ValidWebpLossless_ReturnsExpectedMetadata()
    {
        var webpBytes = CreateMinimalWebpLossless(1024, 768);

        var meta = ImageHeaderParser.Parse(webpBytes);

        Assert.Equal("image/webp", meta.ContentType);
        Assert.Equal(".webp", meta.Extension);
        Assert.Equal(1024, meta.Width);
        Assert.Equal(768, meta.Height);
    }

    [Fact]
    public void Parse_ValidWebpExtended_ReturnsExpectedMetadata()
    {
        var webpBytes = CreateMinimalWebpExtended(3840, 2160);

        var meta = ImageHeaderParser.Parse(webpBytes);

        Assert.Equal("image/webp", meta.ContentType);
        Assert.Equal(".webp", meta.Extension);
        Assert.Equal(3840, meta.Width);
        Assert.Equal(2160, meta.Height);
    }

    [Fact]
    public void Parse_UnsupportedGif_ThrowsInvalidImageException()
    {
        var gifBytes = "GIF89a\x01\x00\x01\x00\x80\x00\x00"u8.ToArray();

        var ex = Assert.Throws<InvalidImageException>(() => ImageHeaderParser.Parse(gifBytes));
        Assert.Equal("Unsupported or invalid image format.", ex.Message);
    }

    [Fact]
    public void Parse_EmptyOrTruncatedData_ThrowsInvalidImageException()
    {
        Assert.Throws<InvalidImageException>(() => ImageHeaderParser.Parse(ReadOnlySpan<byte>.Empty));
        Assert.Throws<InvalidImageException>(() => ImageHeaderParser.Parse(new byte[] { 0xFF, 0xD8 }));
        Assert.Throws<InvalidImageException>(() => ImageHeaderParser.Parse(new byte[] { 0x89, 0x50, 0x4E, 0x47 }));
    }

    [Fact]
    public void Parse_JpegWithoutSof_ThrowsInvalidImageException()
    {
        // JPEG SOI followed immediately by SOS
        var bytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00 };

        var ex = Assert.Throws<InvalidImageException>(() => ImageHeaderParser.Parse(bytes));
        Assert.Equal("Unsupported or invalid image format.", ex.Message);
    }

    private static byte[] CreateMinimalPng(int width, int height)
    {
        var bytes = new byte[33];
        bytes[0] = 0x89; bytes[1] = 0x50; bytes[2] = 0x4E; bytes[3] = 0x47;
        bytes[4] = 0x0D; bytes[5] = 0x0A; bytes[6] = 0x1A; bytes[7] = 0x0A;
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8, 4), 13);
        bytes[12] = (byte)'I'; bytes[13] = (byte)'H'; bytes[14] = (byte)'D'; bytes[15] = (byte)'R';
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        bytes[24] = 8; bytes[25] = 2; bytes[26] = 0; bytes[27] = 0; bytes[28] = 0;
        return bytes;
    }

    private static byte[] CreateMinimalJpeg(int width, int height, byte sofMarker = 0xC0)
    {
        using var ms = new MemoryStream();
        ms.WriteByte(0xFF); ms.WriteByte(0xD8);
        ms.WriteByte(0xFF); ms.WriteByte(0xE0);
        ms.WriteByte(0x00); ms.WriteByte(0x10);
        ms.Write(new byte[] { 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00 });
        ms.WriteByte(0xFF); ms.WriteByte(sofMarker);
        ms.WriteByte(0x00); ms.WriteByte(0x11);
        ms.WriteByte(0x08);
        var hSpan = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(hSpan, (ushort)height);
        ms.Write(hSpan);
        var wSpan = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(wSpan, (ushort)width);
        ms.Write(wSpan);
        ms.WriteByte(0x03);
        ms.Write(new byte[] { 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01 });
        ms.WriteByte(0xFF); ms.WriteByte(0xD9);
        return ms.ToArray();
    }

    private static byte[] CreateMinimalWebpLossy(int width, int height)
    {
        var bytes = new byte[30];
        bytes[0] = (byte)'R'; bytes[1] = (byte)'I'; bytes[2] = (byte)'F'; bytes[3] = (byte)'F';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4, 4), 22);
        bytes[8] = (byte)'W'; bytes[9] = (byte)'E'; bytes[10] = (byte)'B'; bytes[11] = (byte)'P';
        bytes[12] = (byte)'V'; bytes[13] = (byte)'P'; bytes[14] = (byte)'8'; bytes[15] = (byte)' ';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16, 4), 10);
        bytes[20] = 0x00; bytes[21] = 0x00; bytes[22] = 0x00;
        bytes[23] = 0x9D; bytes[24] = 0x01; bytes[25] = 0x2A;
        bytes[26] = (byte)(width & 0xFF);
        bytes[27] = (byte)((width >> 8) & 0x3F);
        bytes[28] = (byte)(height & 0xFF);
        bytes[29] = (byte)((height >> 8) & 0x3F);
        return bytes;
    }

    private static byte[] CreateMinimalWebpLossless(int width, int height)
    {
        var bytes = new byte[25];
        bytes[0] = (byte)'R'; bytes[1] = (byte)'I'; bytes[2] = (byte)'F'; bytes[3] = (byte)'F';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4, 4), 17);
        bytes[8] = (byte)'W'; bytes[9] = (byte)'E'; bytes[10] = (byte)'B'; bytes[11] = (byte)'P';
        bytes[12] = (byte)'V'; bytes[13] = (byte)'P'; bytes[14] = (byte)'8'; bytes[15] = (byte)'L';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16, 4), 5);
        bytes[20] = 0x2F;
        var packed = (uint)((width - 1) & 0x3FFF) | ((uint)((height - 1) & 0x3FFF) << 14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(21, 4), packed);
        return bytes;
    }

    private static byte[] CreateMinimalWebpExtended(int width, int height)
    {
        var bytes = new byte[30];
        bytes[0] = (byte)'R'; bytes[1] = (byte)'I'; bytes[2] = (byte)'F'; bytes[3] = (byte)'F';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4, 4), 22);
        bytes[8] = (byte)'W'; bytes[9] = (byte)'E'; bytes[10] = (byte)'B'; bytes[11] = (byte)'P';
        bytes[12] = (byte)'V'; bytes[13] = (byte)'P'; bytes[14] = (byte)'8'; bytes[15] = (byte)'X';
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16, 4), 10);
        bytes[20] = 0; bytes[21] = 0; bytes[22] = 0; bytes[23] = 0;
        var wMinus1 = width - 1;
        bytes[24] = (byte)(wMinus1 & 0xFF);
        bytes[25] = (byte)((wMinus1 >> 8) & 0xFF);
        bytes[26] = (byte)((wMinus1 >> 16) & 0xFF);
        var hMinus1 = height - 1;
        bytes[27] = (byte)(hMinus1 & 0xFF);
        bytes[28] = (byte)((hMinus1 >> 8) & 0xFF);
        bytes[29] = (byte)((hMinus1 >> 16) & 0xFF);
        return bytes;
    }
}
